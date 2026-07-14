using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Resources;

namespace DepotLink.Transactions
{
    public enum ExchangeCommitFailureKind
    {
        None,
        MutationFailed,
        ExporterRollbackFailed,
        ImporterRollbackFailed,
        BothRollbackFailed,
        AbortedAfterRollbackFailure
    }

    public sealed class ExchangeTerminalTickInput
    {
        public ExchangeTerminalTickInput(
            TerminalHandle handle,
            string bodyName,
            string vesselName,
            bool terminalEnabled,
            NormalizedVesselType vesselType,
            NormalizedSituation situation,
            double periapsisAltitude,
            double minimumSafeOrbitAltitude,
            bool bodyEnabled,
            bool policiesValid,
            double throughputTonsPerDay,
            double electricChargePerTon,
            IVesselResourcePort resourcePort,
            IEnumerable<ResourcePolicy> policies)
        {
            Handle = handle;
            BodyName = bodyName;
            VesselName = vesselName;
            TerminalEnabled = terminalEnabled;
            VesselType = vesselType;
            Situation = situation;
            PeriapsisAltitude = periapsisAltitude;
            MinimumSafeOrbitAltitude = minimumSafeOrbitAltitude;
            BodyEnabled = bodyEnabled;
            PoliciesValid = policiesValid;
            ThroughputTonsPerDay = throughputTonsPerDay;
            ElectricChargePerTon = electricChargePerTon;
            ResourcePort = resourcePort;
            Policies = new List<ResourcePolicy>(policies ?? new ResourcePolicy[0]).AsReadOnly();
        }

        public TerminalHandle Handle { get; }
        public string BodyName { get; }
        public string VesselName { get; }
        public bool TerminalEnabled { get; }
        public NormalizedVesselType VesselType { get; }
        public NormalizedSituation Situation { get; }
        public double PeriapsisAltitude { get; }
        public double MinimumSafeOrbitAltitude { get; }
        public bool BodyEnabled { get; }
        public bool PoliciesValid { get; }
        public double ThroughputTonsPerDay { get; }
        public double ElectricChargePerTon { get; }
        public IVesselResourcePort ResourcePort { get; }
        public IReadOnlyList<ResourcePolicy> Policies { get; }
    }

    public sealed class ExchangeTickInput
    {
        public ExchangeTickInput(
            bool hasElapsedTime,
            double elapsedUniversalTime,
            IEnumerable<ExchangeTerminalTickInput> terminals,
            IEnumerable<ResourceDefinition> resourceDefinitions)
            : this(hasElapsedTime, elapsedUniversalTime, terminals, resourceDefinitions, null, false)
        {
        }

        public ExchangeTickInput(
            bool hasElapsedTime,
            double elapsedUniversalTime,
            IEnumerable<ExchangeTerminalTickInput> terminals,
            IEnumerable<ResourceDefinition> resourceDefinitions,
            IReadOnlyDictionary<string, bool> activePolicies)
            : this(hasElapsedTime, elapsedUniversalTime, terminals, resourceDefinitions, activePolicies, false)
        {
        }

        public ExchangeTickInput(
            bool hasElapsedTime,
            double elapsedUniversalTime,
            IEnumerable<ExchangeTerminalTickInput> terminals,
            IEnumerable<ResourceDefinition> resourceDefinitions,
            bool deferredElectricCharge)
            : this(hasElapsedTime, elapsedUniversalTime, terminals, resourceDefinitions, null, deferredElectricCharge)
        {
        }

        /// <summary>
        /// Backward-compatible input overload selecting deferred EC planning.
        /// Deferred mode bypasses only the physical EC inventory ceiling; all
        /// direct-mode checks remain unchanged.
        /// </summary>
        public ExchangeTickInput(
            bool hasElapsedTime,
            double elapsedUniversalTime,
            IEnumerable<ExchangeTerminalTickInput> terminals,
            IEnumerable<ResourceDefinition> resourceDefinitions,
            IReadOnlyDictionary<string, bool> activePolicies,
            bool deferredElectricCharge)
        {
            HasElapsedTime = hasElapsedTime;
            ElapsedUniversalTime = elapsedUniversalTime;
            Terminals = new List<ExchangeTerminalTickInput>(terminals ?? new ExchangeTerminalTickInput[0]).AsReadOnly();
            var definitions = new Dictionary<string, ResourceDefinition>(StringComparer.Ordinal);
            foreach (ResourceDefinition definition in resourceDefinitions ?? new ResourceDefinition[0])
            {
                if (definition == null || string.IsNullOrWhiteSpace(definition.Name)) continue;
                if (definitions.ContainsKey(definition.Name)) definitions[definition.Name] = null;
                else definitions.Add(definition.Name, definition);
            }
            ResourceDefinitions = new ReadOnlyDictionary<string, ResourceDefinition>(definitions);
            var active = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (activePolicies != null)
                foreach (KeyValuePair<string, bool> item in activePolicies)
                    if (!string.IsNullOrEmpty(item.Key) && item.Value) active[item.Key] = true;
            ActivePolicies = new ReadOnlyDictionary<string, bool>(active);
            DeferredElectricCharge = deferredElectricCharge;
        }

        public bool HasElapsedTime { get; }
        public double ElapsedUniversalTime { get; }
        public IReadOnlyList<ExchangeTerminalTickInput> Terminals { get; }
        public IReadOnlyDictionary<string, ResourceDefinition> ResourceDefinitions { get; }
        public IReadOnlyDictionary<string, bool> ActivePolicies { get; }
        public bool DeferredElectricCharge { get; }

        public bool IsPolicyActive(TerminalHandle handle, string resourceName)
        {
            bool active;
            return ActivePolicies.TryGetValue(PolicyKey(handle, resourceName), out active) && active;
        }

        public static string PolicyKey(TerminalHandle handle, string resourceName)
        {
            return handle.VesselId.ToString("N") + ":" + handle.PartPersistentId.ToString() + "\0" + (resourceName ?? string.Empty);
        }
    }

    public sealed class ExchangeIntentPlan
    {
        internal ExchangeIntentPlan(
            ExchangeTerminalTickInput terminal,
            string resourceName,
            ResourceRole role,
            double requestedUnits,
            double plannedUnits,
            double boundaryAmount,
            double density,
            string stateCode,
            bool isActive)
        {
            Terminal = terminal;
            ResourceName = resourceName;
            Role = role;
            RequestedUnits = requestedUnits;
            PlannedUnits = plannedUnits;
            BoundaryAmount = boundaryAmount;
            Density = density;
            StateCode = stateCode;
            IsActive = isActive;
        }

        public ExchangeTerminalTickInput Terminal { get; }
        public TerminalHandle Handle => Terminal.Handle;
        public string BodyName => Terminal.BodyName;
        public string VesselName => Terminal.VesselName;
        public string ResourceName { get; }
        public ResourceRole Role { get; }
        public double RequestedUnits { get; }
        public double OfferedUnits => Role == ResourceRole.Export ? RequestedUnits : 0.0;
        public double PlannedUnits { get; }
        public double BoundaryAmount { get; }
        public double Density { get; }
        public string StateCode { get; }
        public bool IsActive { get; }
        public double RequestedTonnes => RequestedUnits * Density;
        public double PlannedTonnes => PlannedUnits * Density;
        public bool IsFulfilled => RequestedUnits <= 0.0;
    }

    public sealed class PlannedExchange
    {
        internal PlannedExchange(ExchangeIntentPlan exporter, ExchangeIntentPlan importer, double plannedUnits)
        {
            if (exporter == null) throw new ArgumentNullException(nameof(exporter));
            if (importer == null) throw new ArgumentNullException(nameof(importer));
            Exporter = exporter;
            Importer = importer;
            PlannedUnits = plannedUnits;
            Density = exporter.Density;
        }

        public ExchangeIntentPlan Exporter { get; }
        public ExchangeIntentPlan Importer { get; }
        public ExchangeTerminalTickInput ExporterTerminal => Exporter.Terminal;
        public ExchangeTerminalTickInput ImporterTerminal => Importer.Terminal;
        public TerminalHandle ExporterHandle => Exporter.Handle;
        public TerminalHandle ImporterHandle => Importer.Handle;
        public string BodyName => Exporter.BodyName;
        public string ResourceName => Exporter.ResourceName;
        public double RequestedUnits => Math.Min(Exporter.RequestedUnits, Importer.RequestedUnits);
        public double PlannedUnits { get; }
        public double ExportBoundaryAmount => Exporter.BoundaryAmount;
        public double ImportBoundaryAmount => Importer.BoundaryAmount;
        public double Density { get; }
        public double PlannedTonnes => PlannedUnits * Density;
    }

    public sealed class ExchangeTerminalPlan
    {
        internal ExchangeTerminalPlan(
            ExchangeTerminalTickInput terminal,
            EligibilityResult eligibility,
            double budgetTons,
            IEnumerable<ExchangeIntentPlan> intents,
            IEnumerable<string> reasons)
        {
            Terminal = terminal;
            Eligibility = eligibility;
            BudgetTons = budgetTons;
            Intents = new List<ExchangeIntentPlan>(intents ?? new ExchangeIntentPlan[0]).AsReadOnly();
            Reasons = new List<string>(reasons ?? new string[0]).AsReadOnly();
        }

        public ExchangeTerminalTickInput Terminal { get; }
        public EligibilityResult Eligibility { get; }
        public double BudgetTons { get; }
        public IReadOnlyList<ExchangeIntentPlan> Intents { get; }
        public IReadOnlyList<string> Reasons { get; }
        public double RequestedExportTons => SumMass(ResourceRole.Export, false);
        public double RequestedImportTons => SumMass(ResourceRole.Import, false);
        public double PlannedExportTons => SumMass(ResourceRole.Export, true);
        public double PlannedImportTons => SumMass(ResourceRole.Import, true);
        public double PlannedBudgetRemainingTons => Math.Max(0.0, BudgetTons - PlannedExportTons - PlannedImportTons);

        private double SumMass(ResourceRole role, bool planned)
        {
            double total = 0.0;
            foreach (ExchangeIntentPlan intent in Intents)
                if (intent.Role == role) total += (planned ? intent.PlannedUnits : intent.RequestedUnits) * intent.Density;
            return total;
        }
    }

    public sealed class ExchangeMarketResult
    {
        internal ExchangeMarketResult(
            string bodyName,
            string resourceName,
            double offeredUnits,
            double requestedUnits,
            double matchedUnits)
        {
            BodyName = bodyName;
            ResourceName = resourceName;
            OfferedUnits = offeredUnits;
            RequestedUnits = requestedUnits;
            MatchedUnits = matchedUnits;
            UnfulfilledOfferUnits = Math.Max(0.0, offeredUnits - matchedUnits);
            UnfulfilledRequestUnits = Math.Max(0.0, requestedUnits - matchedUnits);
        }

        public string BodyName { get; }
        public string ResourceName { get; }
        public double OfferedUnits { get; }
        public double RequestedUnits { get; }
        public double MatchedUnits { get; }
        public double UnfulfilledOfferUnits { get; }
        public double UnfulfilledRequestUnits { get; }
    }

    public sealed class ExchangePlan
    {
        internal ExchangePlan(
            double elapsedUniversalTime,
            IEnumerable<PlannedExchange> exchanges,
            IEnumerable<ExchangeTerminalPlan> terminals,
            IEnumerable<ExchangeIntentPlan> intents,
            IEnumerable<ExchangeMarketResult> markets,
            bool isMutable,
            string errorCode)
        {
            ElapsedUniversalTime = elapsedUniversalTime;
            Exchanges = new List<PlannedExchange>(exchanges ?? new PlannedExchange[0]).AsReadOnly();
            Terminals = new List<ExchangeTerminalPlan>(terminals ?? new ExchangeTerminalPlan[0]).AsReadOnly();
            Intents = new List<ExchangeIntentPlan>(intents ?? new ExchangeIntentPlan[0]).AsReadOnly();
            Markets = new List<ExchangeMarketResult>(markets ?? new ExchangeMarketResult[0]).AsReadOnly();
            IsMutable = isMutable;
            ErrorCode = errorCode;
        }

        public double ElapsedUniversalTime { get; }
        public IReadOnlyList<PlannedExchange> Exchanges { get; }
        public IReadOnlyList<ExchangeTerminalPlan> Terminals { get; }
        public IReadOnlyList<ExchangeIntentPlan> Intents { get; }
        public IReadOnlyList<ExchangeMarketResult> Markets { get; }
        public bool IsMutable { get; }
        public string ErrorCode { get; }
    }

    public sealed class SettledExchange
    {
        internal SettledExchange(
            PlannedExchange plan,
            double actualUnits,
            double exporterElectricChargeUsed,
            double importerElectricChargeUsed,
            string reason,
            ExchangeCommitFailureKind failureKind,
            string failureDetail = null)
        {
            Plan = plan;
            ActualUnits = actualUnits;
            ExporterElectricChargeUsed = exporterElectricChargeUsed;
            ImporterElectricChargeUsed = importerElectricChargeUsed;
            Reason = reason;
            FailureKind = failureKind;
            FailureDetail = failureKind == ExchangeCommitFailureKind.None ? null : failureDetail;
        }

        public PlannedExchange Plan { get; }
        public double ActualUnits { get; }
        public double ActualTonnes => ActualUnits * Plan.Density;
        public double ExporterElectricChargeUsed { get; }
        public double ImporterElectricChargeUsed { get; }
        public double ElectricChargeUsed => ExporterElectricChargeUsed + ImporterElectricChargeUsed;
        public string Reason { get; }
        public ExchangeCommitFailureKind FailureKind { get; }
        internal string FailureDetail { get; }
    }

    public sealed class ExchangeTerminalResult
    {
        internal ExchangeTerminalResult(
            ExchangeTerminalPlan plan,
            double exportedTons,
            double importedTons,
            double exporterElectricChargeUsed,
            double importerElectricChargeUsed)
        {
            Plan = plan;
            ExportedTons = exportedTons;
            ImportedTons = importedTons;
            ExporterElectricChargeUsed = exporterElectricChargeUsed;
            ImporterElectricChargeUsed = importerElectricChargeUsed;
        }

        public ExchangeTerminalPlan Plan { get; }
        public double ExportedTons { get; }
        public double ImportedTons { get; }
        public double ExporterElectricChargeUsed { get; }
        public double ImporterElectricChargeUsed { get; }
        public double ElectricChargeUsed => ExporterElectricChargeUsed + ImporterElectricChargeUsed;
        public double BudgetUsedTons => ExportedTons + ImportedTons;
        public double BudgetRemainingTons => Math.Max(0.0, Plan.BudgetTons - BudgetUsedTons);
    }

    public sealed class ExchangeTickResult
    {
        internal ExchangeTickResult(
            IEnumerable<SettledExchange> exchanges,
            IEnumerable<ExchangeTerminalResult> terminals,
            IEnumerable<ExchangeMarketResult> markets,
            bool aborted)
        {
            Exchanges = new List<SettledExchange>(exchanges ?? new SettledExchange[0]).AsReadOnly();
            Terminals = new List<ExchangeTerminalResult>(terminals ?? new ExchangeTerminalResult[0]).AsReadOnly();
            Markets = new List<ExchangeMarketResult>(markets ?? new ExchangeMarketResult[0]).AsReadOnly();
            Aborted = aborted;
        }

        public IReadOnlyList<SettledExchange> Exchanges { get; }
        public IReadOnlyList<ExchangeTerminalResult> Terminals { get; }
        public IReadOnlyList<ExchangeMarketResult> Markets { get; }
        public bool Aborted { get; }
    }
}
