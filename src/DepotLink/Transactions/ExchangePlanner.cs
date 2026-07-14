using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Resources;

namespace DepotLink.Transactions
{
    public sealed class ExchangePlanner
    {
        private const double KerbinDaySeconds = 21600.0;
        private const double Epsilon = 1e-12;

        public ExchangePlan Plan(ExchangeTickInput input, bool deferredElectricCharge)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.DeferredElectricCharge == deferredElectricCharge) return Plan(input);
            return Plan(new ExchangeTickInput(
                input.HasElapsedTime,
                input.ElapsedUniversalTime,
                input.Terminals,
                input.ResourceDefinitions.Values,
                input.ActivePolicies,
                deferredElectricCharge));
        }

        public ExchangePlan Plan(ExchangeTickInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            bool validElapsed = input.HasElapsedTime
                && IsFinite(input.ElapsedUniversalTime)
                && input.ElapsedUniversalTime > 0.0;
            List<ExchangeTerminalTickInput> orderedInputs = input.Terminals
                .Where(terminal => terminal != null)
                .OrderBy(terminal => terminal, TerminalComparer.Instance)
                .ToList();
            var duplicateHandles = new HashSet<TerminalHandle>(orderedInputs
                .GroupBy(terminal => terminal.Handle)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key));

            var terminalStates = new List<TerminalState>();
            var intentStates = new List<IntentState>();
            foreach (ExchangeTerminalTickInput terminal in orderedInputs)
            {
                EligibilityResult eligibility = duplicateHandles.Contains(terminal.Handle)
                    ? EligibilityResult.Blocked(EligibilityCode.DuplicateTerminalHandle)
                    : EligibilityEvaluator.Evaluate(terminal);
                double throughputBudget = validElapsed && eligibility.Eligible
                    ? terminal.ThroughputTonsPerDay * input.ElapsedUniversalTime / KerbinDaySeconds
                    : 0.0;
                var state = new TerminalState(terminal, eligibility, throughputBudget);
                terminalStates.Add(state);

                if (!eligibility.Eligible)
                {
                    state.Reasons.Add("ineligibility");
                    continue;
                }

                if (!IsFinite(terminal.ElectricChargePerTon) || terminal.ElectricChargePerTon < 0.0)
                {
                    state.Reasons.Add("invalid-electric-charge-policy");
                    continue;
                }

                ResourceInventory electricCharge = input.DeferredElectricCharge
                    ? null
                    : terminal.ResourcePort.GetInventory("ElectricCharge");
                if (!input.DeferredElectricCharge && (electricCharge == null || !electricCharge.IsValid))
                {
                    state.Reasons.Add("invalid-electric-charge");
                    continue;
                }

                if (!IsFinite(throughputBudget) || throughputBudget < 0.0)
                {
                    state.Reasons.Add("invalid-throughput");
                    state.AllocationBudget = 0.0;
                    continue;
                }

                state.AllocationBudget = throughputBudget;
                if (!input.DeferredElectricCharge && terminal.ElectricChargePerTon > 0.0)
                {
                    double electricChargeBudget = electricCharge.Amount / terminal.ElectricChargePerTon;
                    if (!IsFinite(electricChargeBudget) || electricChargeBudget < 0.0)
                    {
                        state.Reasons.Add("invalid-electric-charge");
                        state.AllocationBudget = 0.0;
                        continue;
                    }
                    state.AllocationBudget = Math.Min(state.AllocationBudget, electricChargeBudget);
                }

                BuildIntents(state, input.ResourceDefinitions, input, intentStates);
            }

            bool allocatorSucceeded = true;
            string errorCode = null;
            if (validElapsed)
            {
                allocatorSucceeded = Allocate(intentStates);
                if (!allocatorSucceeded)
                {
                    errorCode = "exchange-allocation-failed";
                    foreach (IntentState intent in intentStates) intent.AllocatedMass = 0.0;
                }
            }

            var intentPlans = new List<ExchangeIntentPlan>();
            var plansByState = new Dictionary<IntentState, ExchangeIntentPlan>();
            foreach (IntentState intent in intentStates)
            {
                ExchangeIntentPlan plan = intent.ToPlan();
                intentPlans.Add(plan);
                plansByState.Add(intent, plan);
            }

            List<PlannedExchange> exchanges = allocatorSucceeded
                ? Pair(intentStates, plansByState, out errorCode)
                : new List<PlannedExchange>();
            if (exchanges == null)
            {
                exchanges = new List<PlannedExchange>();
                allocatorSucceeded = false;
                errorCode = errorCode ?? "exchange-conservation-failed";
                foreach (IntentState intent in intentStates) intent.AllocatedMass = 0.0;
                intentPlans.Clear();
                plansByState.Clear();
                foreach (IntentState intent in intentStates)
                {
                    ExchangeIntentPlan plan = intent.ToPlan();
                    intentPlans.Add(plan);
                    plansByState.Add(intent, plan);
                }
            }

            var markets = BuildMarkets(intentStates, exchanges);
            var terminalPlans = terminalStates.Select(state => state.ToPlan()).ToList();
            return new ExchangePlan(
                input.ElapsedUniversalTime,
                exchanges,
                terminalPlans,
                intentPlans,
                markets,
                allocatorSucceeded,
                errorCode);
        }

        private static void BuildIntents(
            TerminalState terminal,
            IReadOnlyDictionary<string, ResourceDefinition> definitions,
            ExchangeTickInput input,
            ICollection<IntentState> destination)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ResourcePolicy policy in terminal.Input.Policies)
            {
                if (policy == null || string.IsNullOrWhiteSpace(policy.ResourceName) || !seen.Add(policy.ResourceName))
                {
                    terminal.Reasons.Add("invalid-policy");
                    return;
                }
            }

            foreach (ResourcePolicy policy in terminal.Input.Policies.OrderBy(item => item.ResourceName, StringComparer.Ordinal))
            {
                ResourceDefinition definition;
                ResourceInventory inventory = terminal.Input.ResourcePort.GetInventory(policy.ResourceName);
                if (!definitions.TryGetValue(policy.ResourceName, out definition)
                    || !EligibilityEvaluator.IsResourceEligible(definition, inventory))
                {
                    terminal.Reasons.Add("invalid-resource");
                    continue;
                }

                ResourcePolicyEvaluation evaluated = ResourcePolicyEvaluator.Evaluate(
                    policy,
                    inventory,
                    input != null && input.IsPolicyActive(terminal.Input.Handle, policy.ResourceName));
                if (!evaluated.Valid)
                {
                    terminal.Reasons.Add(evaluated.ErrorCode ?? "invalid-policy");
                    continue;
                }

                double requestedMass = evaluated.RequestedUnits * definition.Density;
                if (!IsFinite(requestedMass) || requestedMass < 0.0)
                {
                    terminal.Reasons.Add("invalid-resource");
                    continue;
                }

                var intent = new IntentState(
                    terminal,
                    policy.ResourceName,
                    policy.Role,
                    evaluated.RequestedUnits,
                    evaluated.BoundaryAmount,
                    definition.Density,
                    evaluated.StateCode,
                    evaluated.IsActive);
                destination.Add(intent);
                terminal.Intents.Add(intent);
            }
        }

        private static bool Allocate(IReadOnlyList<IntentState> intents)
        {
            if (intents.Count == 0) return true;

            int guard = Math.Max(32, intents.Count * intents.Count * 8);
            for (int iteration = 0; iteration < guard; iteration++)
            {
                var markets = intents
                    .Where(intent => intent.RemainingMass > Epsilon)
                    .GroupBy(intent => Key(intent.Terminal.Input.BodyName, intent.ResourceName), StringComparer.Ordinal)
                    .Where(group => group.Any(intent => intent.Role == ResourceRole.Export)
                        && group.Any(intent => intent.Role == ResourceRole.Import))
                    .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
                if (markets.Count == 0) return true;

                var provisional = new Dictionary<IntentState, double>();
                foreach (IGrouping<TerminalState, IntentState> group in intents
                    .Where(intent => intent.RemainingMass > Epsilon
                        && markets.ContainsKey(Key(intent.Terminal.Input.BodyName, intent.ResourceName)))
                    .GroupBy(intent => intent.Terminal))
                {
                    double available = Math.Max(0.0, group.Key.AllocationBudget - group.Key.UsedMass);
                    double totalResidual = group.Sum(intent => intent.RemainingMass);
                    if (totalResidual <= Epsilon || available <= Epsilon) continue;

                    foreach (IntentState intent in group)
                    {
                        double amount = available >= totalResidual
                            ? intent.RemainingMass
                            : available * intent.RemainingMass / totalResidual;
                        if (amount > Epsilon) provisional[intent] = amount;
                    }
                }

                var accepted = new Dictionary<IntentState, double>();
                double progress = 0.0;
                bool hasPotentialMatch = false;
                foreach (KeyValuePair<string, List<IntentState>> market in markets.OrderBy(item => item.Key, StringComparer.Ordinal))
                {
                    double offered = market.Value.Where(intent => intent.Role == ResourceRole.Export)
                        .Sum(intent => provisional.ContainsKey(intent) ? provisional[intent] : 0.0);
                    double requested = market.Value.Where(intent => intent.Role == ResourceRole.Import)
                        .Sum(intent => provisional.ContainsKey(intent) ? provisional[intent] : 0.0);
                    double matched = Math.Min(offered, requested);
                    if (offered > Epsilon && requested > Epsilon) hasPotentialMatch = true;
                    if (matched <= Epsilon) continue;

                    AddScaled(market.Value.Where(intent => intent.Role == ResourceRole.Export), provisional, accepted, matched, offered);
                    AddScaled(market.Value.Where(intent => intent.Role == ResourceRole.Import), provisional, accepted, matched, requested);
                    progress += matched * 2.0;
                }

                if (progress <= Epsilon)
                {
                    // Residual offers/requests may remain legitimately when all
                    // participating terminal budgets on one side are exhausted.
                    // If both sides still have provisional capacity, this is a
                    // genuine convergence failure rather than an unfulfilled
                    // market.
                    return !hasPotentialMatch;
                }

                foreach (KeyValuePair<IntentState, double> item in accepted)
                {
                    double amount = Math.Min(item.Key.RemainingMass, item.Value);
                    item.Key.RemainingMass -= amount;
                    item.Key.AllocatedMass += amount;
                    item.Key.Terminal.UsedMass += amount;
                }
            }

            return !intents.Any(intent => intent.RemainingMass > Epsilon
                && HasCounterpart(intent, intents));
        }

        private static void AddScaled(
            IEnumerable<IntentState> intents,
            IReadOnlyDictionary<IntentState, double> provisional,
            IDictionary<IntentState, double> accepted,
            double matched,
            double sideTotal)
        {
            if (sideTotal <= Epsilon) return;
            foreach (IntentState intent in intents)
            {
                double amount;
                if (!provisional.TryGetValue(intent, out amount)) continue;
                accepted[intent] = (accepted.ContainsKey(intent) ? accepted[intent] : 0.0) + amount * matched / sideTotal;
            }
        }

        private static bool HasCounterpart(IntentState intent, IEnumerable<IntentState> all)
        {
            return all.Any(other => other.RemainingMass > Epsilon
                && other.Role != intent.Role
                && string.Equals(other.Terminal.Input.BodyName, intent.Terminal.Input.BodyName, StringComparison.Ordinal)
                && string.Equals(other.ResourceName, intent.ResourceName, StringComparison.Ordinal));
        }

        private static List<PlannedExchange> Pair(
            IReadOnlyList<IntentState> intents,
            IReadOnlyDictionary<IntentState, ExchangeIntentPlan> plans,
            out string errorCode)
        {
            errorCode = null;
            var result = new List<PlannedExchange>();
            foreach (IGrouping<string, IntentState> group in intents
                .Where(intent => intent.AllocatedMass > Epsilon)
                .GroupBy(intent => Key(intent.Terminal.Input.BodyName, intent.ResourceName), StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                List<IntentState> exporters = group.Where(intent => intent.Role == ResourceRole.Export)
                    .OrderBy(intent => intent, IntentComparer.Instance).ToList();
                List<IntentState> importers = group.Where(intent => intent.Role == ResourceRole.Import)
                    .OrderBy(intent => intent, IntentComparer.Instance).ToList();
                double totalExported = exporters.Sum(intent => intent.AllocatedMass);
                double totalImported = importers.Sum(intent => intent.AllocatedMass);
                if (!NearlyEqual(totalExported, totalImported))
                {
                    errorCode = "exchange-market-imbalance";
                    return null;
                }

                int exporterIndex = 0;
                int importerIndex = 0;
                double exporterRemaining = exporterIndex < exporters.Count ? exporters[0].AllocatedMass : 0.0;
                double importerRemaining = importerIndex < importers.Count ? importers[0].AllocatedMass : 0.0;
                while (exporterIndex < exporters.Count && importerIndex < importers.Count)
                {
                    IntentState exporter = exporters[exporterIndex];
                    IntentState importer = importers[importerIndex];
                    if (exporter.Terminal.Input.Handle.Equals(importer.Terminal.Input.Handle))
                    {
                        errorCode = "exchange-self-match";
                        return null;
                    }

                    double matchedMass = Math.Min(exporterRemaining, importerRemaining);
                    if (matchedMass > Epsilon)
                    {
                        double units = matchedMass / exporter.Density;
                        result.Add(new PlannedExchange(plans[exporter], plans[importer], units));
                    }

                    exporterRemaining -= matchedMass;
                    importerRemaining -= matchedMass;
                    if (exporterRemaining <= Epsilon)
                    {
                        exporterIndex++;
                        exporterRemaining = exporterIndex < exporters.Count ? exporters[exporterIndex].AllocatedMass : 0.0;
                    }
                    if (importerRemaining <= Epsilon)
                    {
                        importerIndex++;
                        importerRemaining = importerIndex < importers.Count ? importers[importerIndex].AllocatedMass : 0.0;
                    }
                }
            }

            return result;
        }

        private static List<ExchangeMarketResult> BuildMarkets(
            IReadOnlyList<IntentState> intents,
            IReadOnlyList<PlannedExchange> exchanges)
        {
            var result = new List<ExchangeMarketResult>();
            var byKey = exchanges.GroupBy(exchange => Key(exchange.BodyName, exchange.ResourceName), StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Sum(exchange => exchange.PlannedUnits), StringComparer.Ordinal);
            foreach (IGrouping<string, IntentState> group in intents
                .Where(intent => intent.RequestedUnits > Epsilon)
                .GroupBy(intent => Key(intent.Terminal.Input.BodyName, intent.ResourceName), StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                IntentState first = group.First();
                double offered = group.Where(intent => intent.Role == ResourceRole.Export).Sum(intent => intent.RequestedUnits);
                double requested = group.Where(intent => intent.Role == ResourceRole.Import).Sum(intent => intent.RequestedUnits);
                double matched;
                byKey.TryGetValue(group.Key, out matched);
                result.Add(new ExchangeMarketResult(first.Terminal.Input.BodyName, first.ResourceName, offered, requested, matched));
            }
            return result;
        }

        private static string Key(string bodyName, string resourceName)
        {
            return (bodyName ?? string.Empty) + "\0" + (resourceName ?? string.Empty);
        }

        private static bool NearlyEqual(double left, double right)
        {
            double scale = Math.Max(1.0, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) <= 1e-9 * scale;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private sealed class TerminalState
        {
            internal TerminalState(ExchangeTerminalTickInput input, EligibilityResult eligibility, double budget)
            {
                Input = input;
                Eligibility = eligibility;
                Budget = budget;
                Intents = new List<IntentState>();
                Reasons = new List<string>();
            }

            internal ExchangeTerminalTickInput Input { get; }
            internal EligibilityResult Eligibility { get; }
            internal double Budget { get; }
            internal double AllocationBudget { get; set; }
            internal double UsedMass { get; set; }
            internal List<IntentState> Intents { get; }
            internal List<string> Reasons { get; }

            internal ExchangeTerminalPlan ToPlan()
            {
                return new ExchangeTerminalPlan(Input, Eligibility, Budget, Intents.Select(intent => intent.ToPlan()), Reasons.OrderBy(item => item, StringComparer.Ordinal));
            }
        }

        private sealed class IntentState
        {
            internal IntentState(
                TerminalState terminal,
                string resourceName,
                ResourceRole role,
                double requestedUnits,
                double boundaryAmount,
                double density,
                string stateCode,
                bool isActive)
            {
                Terminal = terminal;
                ResourceName = resourceName;
                Role = role;
                RequestedUnits = requestedUnits;
                BoundaryAmount = boundaryAmount;
                Density = density;
                StateCode = stateCode;
                IsActive = isActive;
                RemainingMass = requestedUnits * density;
            }

            internal TerminalState Terminal { get; }
            internal string ResourceName { get; }
            internal ResourceRole Role { get; }
            internal double RequestedUnits { get; }
            internal double BoundaryAmount { get; }
            internal double Density { get; }
            internal string StateCode { get; }
            internal bool IsActive { get; }
            internal double RemainingMass { get; set; }
            internal double AllocatedMass { get; set; }

            internal ExchangeIntentPlan ToPlan()
            {
                return new ExchangeIntentPlan(
                    Terminal.Input,
                    ResourceName,
                    Role,
                    RequestedUnits,
                    AllocatedMass / Density,
                    BoundaryAmount,
                    Density,
                    StateCode,
                    IsActive);
            }
        }

        private sealed class TerminalComparer : IComparer<ExchangeTerminalTickInput>
        {
            internal static readonly TerminalComparer Instance = new TerminalComparer();
            public int Compare(ExchangeTerminalTickInput left, ExchangeTerminalTickInput right)
            {
                int result = string.CompareOrdinal(left.BodyName, right.BodyName);
                if (result != 0) return result;
                result = left.Handle.VesselId.CompareTo(right.Handle.VesselId);
                if (result != 0) return result;
                result = left.Handle.PartPersistentId.CompareTo(right.Handle.PartPersistentId);
                return result != 0 ? result : string.CompareOrdinal(left.VesselName, right.VesselName);
            }
        }

        private sealed class IntentComparer : IComparer<IntentState>
        {
            internal static readonly IntentComparer Instance = new IntentComparer();
            public int Compare(IntentState left, IntentState right)
            {
                int result = string.CompareOrdinal(left.Terminal.Input.BodyName, right.Terminal.Input.BodyName);
                if (result != 0) return result;
                result = string.CompareOrdinal(left.ResourceName, right.ResourceName);
                if (result != 0) return result;
                result = left.Terminal.Input.Handle.VesselId.CompareTo(right.Terminal.Input.Handle.VesselId);
                if (result != 0) return result;
                result = left.Terminal.Input.Handle.PartPersistentId.CompareTo(right.Terminal.Input.Handle.PartPersistentId);
                return result != 0 ? result : string.CompareOrdinal(left.Terminal.Input.VesselName, right.Terminal.Input.VesselName);
            }
        }
    }
}
