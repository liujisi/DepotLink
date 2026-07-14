using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Infrastructure;
using DepotLink.Resources;
using DepotLink.Transactions;

namespace DepotLink.Runtime
{
    internal sealed class DepotLinkRuntimeService : IDepotLinkService
    {
        private const double DiagnosticRepeatSeconds = 60.0;
        private const double ExchangeStateEpsilon = 1e-9;
        private const int DiagnosticCapacity = 64;
        private const int DiagnosticIndexCapacity = 128;
        private readonly IClock clock;
        private readonly IRuntimeStateProvider stateProvider;
        private readonly ITerminalDiscovery discovery;
        private readonly IResourceCacheInvalidator invalidator;
        private readonly ResourceCacheAdapterState adapterState;
        private readonly string adapterStatusCode;
        private readonly Queue<RuntimeDiagnosticSnapshot> diagnostics = new Queue<RuntimeDiagnosticSnapshot>();
        private readonly Dictionary<string, double> lastDiagnostic = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Queue<string> diagnosticIndexOrder = new Queue<string>();
        private readonly Dictionary<TerminalHandle, TerminalActivitySnapshot> terminalActivity = new Dictionary<TerminalHandle, TerminalActivitySnapshot>();
        private readonly Dictionary<TerminalHandle, double> lastSuccessfulActivityUt = new Dictionary<TerminalHandle, double>();
        // Fast-changing hysteresis state intentionally lives only for this runtime session.
        private readonly HashSet<string> activePolicies = new HashSet<string>(StringComparer.Ordinal);
        private readonly RuntimeSessionSafety sessionSafety;
        private readonly Action<string> infoLog;
        private readonly Action<string> warningLog;
        private readonly Action<string> errorLog;
        private readonly Func<double> wallClock;
        private readonly ExchangeLogAccumulator exchangeLog = new ExchangeLogAccumulator();
        private DeferredSettlementCoordinator deferredCoordinator;
        private IDeferredElectricChargeBackend deferredBackend;
        private readonly IDeferredElectricChargeBackend configuredDeferredBackend;
        private DepotLinkSnapshot snapshot;
        private bool flushing;

        internal DepotLinkRuntimeService(
            IClock clock,
            IRuntimeStateProvider stateProvider,
            ITerminalDiscovery discovery,
            IResourceCacheInvalidator invalidator,
            ResourceCacheAdapterState adapterState,
            string adapterStatusCode,
            Action<string> infoLog = null,
            Action<string> warningLog = null,
            Action<string> errorLog = null,
            Func<double> wallClock = null,
            RuntimeSessionSafety sessionSafety = null,
            IDeferredElectricChargeBackend deferredBackend = null)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.stateProvider = stateProvider ?? throw new ArgumentNullException(nameof(stateProvider));
            this.discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
            this.invalidator = invalidator ?? throw new ArgumentNullException(nameof(invalidator));
            this.adapterState = adapterState;
            this.adapterStatusCode = string.IsNullOrWhiteSpace(adapterStatusCode) ? "not-present" : adapterStatusCode;
            this.infoLog = infoLog ?? DepotLinkLog.Info;
            this.warningLog = warningLog ?? DepotLinkLog.Warning;
            this.errorLog = errorLog ?? DepotLinkLog.Error;
            this.wallClock = wallClock ?? (() => 0.0);
            this.sessionSafety = sessionSafety ?? new RuntimeSessionSafety();
            configuredDeferredBackend = deferredBackend;
            snapshot = EmptySnapshot(0.0, false, "scenario-unavailable");
        }

        public IReadOnlyList<RuntimeDiagnosticSnapshot> Diagnostics => new List<RuntimeDiagnosticSnapshot>(diagnostics).AsReadOnly();
        internal int DiagnosticIndexCount => lastDiagnostic.Count;
        public DepotLinkSnapshot GetSnapshot() => snapshot;

        internal void ResetForLoad(double now)
        {
            ResetDeferredBackend();
            ResetPresentation();
            snapshot = EmptySnapshot(
                IsFiniteNonNegative(now) ? now : 0.0,
                false,
                sessionSafety.Failed ? sessionSafety.FailureCode : "runtime-initializing");
        }

        public void FlushToNow()
        {
            TryFlushToNow();
        }

        internal void FlushLogs()
        {
            exchangeLog.Flush(wallClock(), infoLog);
        }

        private bool TryFlushToNow()
        {
            if (flushing) return false;
            double now = clock.UniversalTime;
            if (!IsFiniteNonNegative(now))
            {
                double safeNow = snapshot == null ? 0.0 : snapshot.UniversalTime;
                FailClosed(safeNow, "invalid-universal-time", "Universal time is invalid; resource mutations are paused for this session.");
                snapshot = EmptySnapshot(safeNow, false, sessionSafety.FailureCode);
                return false;
            }

            flushing = true;
            try
            {
                Flush(now);
                return !sessionSafety.Failed;
            }
            catch (Exception exception)
            {
                FailClosed(now, "runtime-error", "Runtime flush failed: " + exception.GetBaseException().Message);
                IRuntimeState state = stateProvider.Current;
                if (state != null && state.IsLoaded && state.MutationEnabled) state.LastProcessedUt = now;
                snapshot = EmptySnapshot(now, false, sessionSafety.FailureCode);
                return false;
            }
            finally { flushing = false; }
        }

        public ValidationResult SetResourcePolicy(TerminalHandle terminal, ResourcePolicyUpdate update)
        {
            if (!TryFlushToNow()) return ValidationResult.Fail(sessionSafety.FailureCode ?? "runtime-busy");
            if (update == null) return ValidationResult.Fail("invalid-resource-policy");

            ResourcePolicy ignored;
            string error;
            if (!ResourcePolicy.TryCreate(update.ResourceName, update.Role, update.TargetPercent, update.MarginPercent, out ignored, out error))
                return ValidationResult.Fail(error ?? "invalid-resource-policy");

            ValidationResult unavailable = CommandAvailability();
            if (unavailable != null) return unavailable;
            RuntimeTerminal target = FindTerminal(terminal);
            if (target == null) return ValidationResult.Fail("stale-terminal");
            RuntimeResourceView resource = target.Resources.FirstOrDefault(item => string.Equals(item.Name, update.ResourceName, StringComparison.Ordinal));
            if (resource == null) return ValidationResult.Fail("resource-not-on-terminal");
            if (!resource.Eligible) return ValidationResult.Fail("resource-not-transferable");
            ValidationResult result = target.SetResourcePolicy(update);
            if (result != null && result.Success) activePolicies.Remove(IntentKey(terminal, update.ResourceName));
            PublishCurrent(clock.UniversalTime, 0.0);
            return result;
        }

        public ValidationResult ClearResourcePolicy(TerminalHandle terminal, string resourceName)
        {
            if (!TryFlushToNow()) return ValidationResult.Fail(sessionSafety.FailureCode ?? "runtime-busy");
            if (string.IsNullOrWhiteSpace(resourceName)) return ValidationResult.Fail("resource-name-required");

            ValidationResult unavailable = CommandAvailability();
            if (unavailable != null) return unavailable;
            RuntimeTerminal target = FindTerminal(terminal);
            if (target == null) return ValidationResult.Fail("stale-terminal");
            RuntimeResourceView resource = target.Resources.FirstOrDefault(item => string.Equals(item.Name, resourceName, StringComparison.Ordinal));
            if (resource == null) return ValidationResult.Fail("resource-not-on-terminal");
            if (!resource.Eligible) return ValidationResult.Fail("resource-not-transferable");
            ValidationResult result = target.ClearResourcePolicy(resourceName);
            if (result != null && result.Success) activePolicies.Remove(IntentKey(terminal, resourceName));
            PublishCurrent(clock.UniversalTime, 0.0);
            return result;
        }

        internal void Flush(double now)
        {
            IRuntimeState state = stateProvider.Current;
            if (state == null || !state.IsLoaded)
            {
                activePolicies.Clear();
                snapshot = EmptySnapshot(now, false, "scenario-unavailable");
                return;
            }

            if (!discovery.IsReady)
            {
                snapshot = EmptySnapshot(now, state.LastProcessedUt, false, "discovery-unavailable");
                return;
            }

            IReadOnlyList<RuntimeTerminal> terminals = discovery.Discover();
            PruneActivePolicies(terminals);
            double previous = state.LastProcessedUt;
            if (!IsFiniteNonNegative(previous) || now < previous)
            {
                ResetPresentation();
                state.LastProcessedUt = now;
                RefreshSnapshot(now, 0.0, terminals, null, null);
                return;
            }

            double elapsed = now - previous;
            ExchangePlan plan = null;
            ExchangeTickResult result = null;
            if (sessionSafety.Failed)
            {
                if (state.MutationEnabled) state.LastProcessedUt = now;
                RefreshSnapshot(now, elapsed, terminals, null, null);
                return;
            }

            if (elapsed > 0.0 && MutationsEnabled(state))
            {
                IDeferredElectricChargeBackend backend = CurrentDeferredBackend();
                bool deferred = backend != null;
                var input = new ExchangeTickInput(true, elapsed, terminals.Select(item => item.Input), discovery.ResourceDefinitions, ActivePolicyMap(), deferred);
                plan = new ExchangePlanner().Plan(input);
                if (!plan.IsMutable)
                {
                    FailClosed(now, plan.ErrorCode ?? "exchange-plan-failed", "Exchange planning failed; resource mutations are paused for this session.");
                }
                else
                {
                    if (deferred)
                    {
                        if (!backend.Ready)
                        {
                            FailClosed(now, backend.StatusCode ?? "deferred-backend-not-ready", "Deferred ElectricCharge backend is not ready; resource mutations are paused.");
                        }
                        else
                        {
                            EnsureDeferredCoordinator(backend);
                            result = deferredCoordinator.Process(plan, terminals.Select(item => item.Input));
                        }
                    }
                    else result = new ExchangeCommitter().Commit(plan);
                    UpdateActivePolicies(plan);
                    InvalidateTouched(terminals, result);
                    if (result.Aborted)
                        FailClosed(now, "rollback-failed", "An exchange rollback failed; mutations are paused for this session.");
                    UpdateActivity(now, elapsed, result);
                    LogResult(now, result);
                }
            }
            else if (elapsed > 0.0 && CurrentDeferredBackend() != null && !CurrentDeferredBackend().Ready)
            {
                IDeferredElectricChargeBackend backend = CurrentDeferredBackend();
                FailClosed(now, backend.StatusCode ?? "deferred-backend-not-ready", "Deferred ElectricCharge backend is not ready; resource mutations are paused.");
            }
            else if (elapsed > 0.0 && adapterState == ResourceCacheAdapterState.BindingFailed)
            {
                Record(now, "resource-cache-binding-failed", "Kerbalism cache binding failed; resource mutations are paused.", false);
            }

            if (state.MutationEnabled) state.LastProcessedUt = now;
            if (!discovery.IsReady) throw new InvalidOperationException("Terminal discovery became unavailable after settlement.");
            IReadOnlyList<RuntimeTerminal> currentTerminals = discovery.Discover();
            PruneActivePolicies(currentTerminals);
            bool projectionDeferred = CurrentDeferredBackend() != null;
            ExchangePlan projection = new ExchangePlanner().Plan(new ExchangeTickInput(
                false,
                0.0,
                currentTerminals.Select(item => item.Input),
                discovery.ResourceDefinitions,
                ActivePolicyMap(),
                projectionDeferred));
            UpdateActivePolicies(projection);
            RefreshSnapshot(now, elapsed, currentTerminals, projection, result);
        }

        private bool MutationsEnabled(IRuntimeState state)
        {
            IDeferredElectricChargeBackend backend = CurrentDeferredBackend();
            return state != null && state.IsLoaded && state.MutationEnabled && discovery.IsReady
                && adapterState != ResourceCacheAdapterState.BindingFailed && !sessionSafety.Failed
                && !DeferredElectricChargeBackendRegistry.RegistrationFailed
                && (backend == null || backend.Ready);
        }

        private ValidationResult CommandAvailability()
        {
            if (sessionSafety.Failed) return ValidationResult.Fail(sessionSafety.FailureCode ?? "runtime-error");
            if (!discovery.IsReady) return ValidationResult.Fail("discovery-unavailable");
            IRuntimeState state = stateProvider.Current;
            if (state == null || !state.IsLoaded) return ValidationResult.Fail("scenario-unavailable");
            if (!state.MutationEnabled) return ValidationResult.Fail(state.StateErrorCode ?? "exchange-read-only");
            if (adapterState == ResourceCacheAdapterState.BindingFailed) return ValidationResult.Fail("resource-cache-binding-failed");
            IDeferredElectricChargeBackend backend = CurrentDeferredBackend();
            if (DeferredElectricChargeBackendRegistry.RegistrationFailed) return ValidationResult.Fail("deferred-backend-registration-failed");
            if (backend != null && !backend.Ready) return ValidationResult.Fail(backend.StatusCode ?? "deferred-backend-not-ready");
            return null;
        }

        private void PublishCurrent(double now, double elapsed)
        {
            if (!discovery.IsReady)
            {
                IRuntimeState state = stateProvider.Current;
                double lastProcessedUt = state != null && IsFiniteNonNegative(state.LastProcessedUt) ? state.LastProcessedUt : now;
                snapshot = EmptySnapshot(now, lastProcessedUt, false, "discovery-unavailable");
                return;
            }
            IReadOnlyList<RuntimeTerminal> terminals = discovery.Discover();
            RefreshSnapshot(now, elapsed, terminals, null, null);
        }

        private RuntimeTerminal FindTerminal(TerminalHandle handle)
        {
            IReadOnlyList<RuntimeTerminal> terminals = discovery.Discover();
            RuntimeTerminal found = null;
            for (int i = 0; i < terminals.Count; i++)
            {
                if (!terminals[i].Input.Handle.Equals(handle)) continue;
                if (found != null) return null;
                found = terminals[i];
            }
            return found;
        }

        private void InvalidateTouched(IReadOnlyList<RuntimeTerminal> terminals, ExchangeTickResult result)
        {
            if (result == null) return;
            var touched = new HashSet<TerminalHandle>();
            foreach (SettledExchange exchange in result.Exchanges)
            {
                if (exchange == null || exchange.FailureKind == ExchangeCommitFailureKind.AbortedAfterRollbackFailure) continue;
                if (exchange.ActualUnits > 0.0 || exchange.FailureKind != ExchangeCommitFailureKind.None)
                {
                    touched.Add(exchange.Plan.ExporterHandle);
                    touched.Add(exchange.Plan.ImporterHandle);
                }
            }

            var invalidated = new HashSet<object>();
            Exception purgeFailure = null;
            for (int i = 0; i < terminals.Count; i++)
            {
                RuntimeTerminal terminal = terminals[i];
                if (!touched.Contains(terminal.Input.Handle) || !invalidated.Add(terminal.InvalidationKey)) continue;
                try { terminal.Invalidate(invalidator); }
                catch (Exception exception) { purgeFailure = purgeFailure ?? exception; }
            }
            if (purgeFailure != null)
                FailClosed(clock.UniversalTime, "resource-cache-purge-failed", "Resource cache purge failed: " + purgeFailure.GetBaseException().Message);
            if (result.Exchanges.Any(item => item.FailureKind == ExchangeCommitFailureKind.ExporterRollbackFailed
                || item.FailureKind == ExchangeCommitFailureKind.ImporterRollbackFailed
                || item.FailureKind == ExchangeCommitFailureKind.BothRollbackFailed))
                FailClosed(clock.UniversalTime, "rollback-failed", "An exchange rollback failed; mutations are paused for this session.");
        }

        private void UpdateActivity(double now, double elapsed, ExchangeTickResult result)
        {
            if (result == null) return;
            foreach (ExchangeTerminalResult terminal in result.Terminals)
            {
                IReadOnlyList<SettledExchange> settled = result.Exchanges
                    .Where(item => item != null && (item.Plan.ExporterHandle.Equals(terminal.Plan.Terminal.Handle) || item.Plan.ImporterHandle.Equals(terminal.Plan.Terminal.Handle)))
                    .ToList().AsReadOnly();
                if (!settled.Any(item => item.ActualUnits > 0.0 || item.FailureKind != ExchangeCommitFailureKind.None || IsDeferredStatusReason(item.Reason))) continue;

                var resources = settled
                    .GroupBy(item => item.Plan.ResourceName, StringComparer.Ordinal)
                    .Select(group => new ResourceActivitySnapshot(
                        group.Key,
                        group.Where(item => item.Plan.ImporterHandle.Equals(terminal.Plan.Terminal.Handle)).Sum(item => item.ActualUnits),
                        group.Where(item => item.Plan.ImporterHandle.Equals(terminal.Plan.Terminal.Handle)).Sum(item => item.ActualTonnes),
                        group.Where(item => item.Plan.ExporterHandle.Equals(terminal.Plan.Terminal.Handle)).Sum(item => item.ActualUnits),
                        group.Where(item => item.Plan.ExporterHandle.Equals(terminal.Plan.Terminal.Handle)).Sum(item => item.ActualTonnes),
                        group.Select(item => item.FailureKind == ExchangeCommitFailureKind.None && !IsDeferredStatusReason(item.Reason) ? null : item.Reason).FirstOrDefault(item => !string.IsNullOrWhiteSpace(item))))
                    .OrderBy(item => item.ResourceName, StringComparer.Ordinal).ToList().AsReadOnly();
                string code = settled.Select(item => item.FailureKind == ExchangeCommitFailureKind.None && !IsDeferredStatusReason(item.Reason) ? null : item.Reason).FirstOrDefault(item => !string.IsNullOrWhiteSpace(item));
                bool successful = settled.Any(item => item.ActualUnits > 0.0 && item.FailureKind == ExchangeCommitFailureKind.None);
                double activityElapsed = elapsed;
                if (successful)
                {
                    double previousSuccessfulUt;
                    if (lastSuccessfulActivityUt.TryGetValue(terminal.Plan.Terminal.Handle, out previousSuccessfulUt))
                    {
                        double sincePrevious = now - previousSuccessfulUt;
                        if (IsFinitePositive(sincePrevious)) activityElapsed = sincePrevious;
                    }
                }
                terminalActivity[terminal.Plan.Terminal.Handle] = new TerminalActivitySnapshot(
                    now,
                    activityElapsed,
                    terminal.ImportedTons,
                    terminal.ExportedTons,
                    terminal.ElectricChargeUsed,
                    code,
                    resources);
                if (successful) lastSuccessfulActivityUt[terminal.Plan.Terminal.Handle] = now;
            }
        }

        private void RefreshSnapshot(double now, double elapsed, IReadOnlyList<RuntimeTerminal> terminals, ExchangePlan plan, ExchangeTickResult result)
        {
            IRuntimeState state = stateProvider.Current;
            if (state == null)
            {
                snapshot = EmptySnapshot(now, false, "scenario-unavailable");
                return;
            }

            bool deferred = CurrentDeferredBackend() != null;
            ExchangePlan rawPlan = new ExchangePlanner().Plan(new ExchangeTickInput(
                false,
                0.0,
                terminals.Select(item => item.Input),
                discovery.ResourceDefinitions,
                ActivePolicyMap(),
                deferred));
            if (plan == null) UpdateActivePolicies(rawPlan);
            ExchangePlan projectionPlan = plan ?? rawPlan;
            var intents = projectionPlan.Intents.ToDictionary(item => IntentKey(item.Handle, item.ResourceName), StringComparer.Ordinal);
            var actual = new Dictionary<string, double>(StringComparer.Ordinal);
            if (result != null)
            {
                foreach (SettledExchange exchange in result.Exchanges.Where(item => item != null && item.ActualUnits > 0.0))
                {
                    string key = exchange.Plan.BodyName + "\0" + exchange.Plan.ResourceName;
                    double value;
                    actual.TryGetValue(key, out value);
                    actual[key] = value + exchange.ActualUnits;
                }
            }

            var terminalSnapshots = terminals
                .OrderBy(item => item.Input.BodyName, StringComparer.Ordinal)
                .ThenBy(item => item.Input.VesselName, StringComparer.Ordinal)
                .ThenBy(item => item.Input.Handle.PartPersistentId)
                .Select(item => BuildTerminalSnapshot(item, intents, result, deferred))
                .ToList().AsReadOnly();

            var soiSnapshots = BuildSoiSnapshots(terminals, intents, actual);
            bool enabled = MutationsEnabled(state);
            string status = sessionSafety.Failed
                ? sessionSafety.FailureCode
                : !state.MutationEnabled
                    ? state.StateErrorCode ?? "exchange-read-only"
                    : CurrentDeferredBackend() == null ? adapterStatusCode : CurrentDeferredBackend().StatusCode;
            IDeferredElectricChargeBackend backendStatus = CurrentDeferredBackend();
            PruneActivity(terminals);
            snapshot = new DepotLinkSnapshot(
                now,
                new RuntimeStatusSnapshot(state.LastProcessedUt, elapsed, adapterState, status, enabled,
                    backendStatus == null ? SettlementBackendState.NotPresent : backendStatus.State,
                    backendStatus == null ? "not-present" : (backendStatus.StatusCode ?? "unknown")),
                soiSnapshots,
                terminalSnapshots,
                new List<RuntimeDiagnosticSnapshot>(diagnostics).AsReadOnly());
        }

        private TerminalSnapshot BuildTerminalSnapshot(
            RuntimeTerminal terminal,
            IReadOnlyDictionary<string, ExchangeIntentPlan> intents,
            ExchangeTickResult result,
            bool deferred)
        {
            EligibilityResult eligibility = EligibilityEvaluator.Evaluate(terminal.Input);
            bool insufficientElectricCharge = !deferred && HasInsufficientElectricCharge(terminal);
            var resources = terminal.Resources
                .OrderBy(item => item.Name, StringComparer.Ordinal)
                .Select(resource =>
                {
                    ExchangeIntentPlan intent;
                    intents.TryGetValue(IntentKey(terminal.Input.Handle, resource.Name), out intent);
                    // Persisted policy is presentation state even when eligibility prevents an intent.
                    ResourcePolicy policy = terminal.Input.Policies.FirstOrDefault(item => item != null
                        && string.Equals(item.ResourceName, resource.Name, StringComparison.Ordinal));
                    ResourceRole? role = policy == null ? (ResourceRole?)null : policy.Role;
                    double? target = policy == null ? (double?)null : policy.TargetPercent;
                    double? margin = policy == null ? (double?)null : policy.MarginPercent;
                    double offered = intent != null && intent.Role == ResourceRole.Export ? intent.RequestedUnits : 0.0;
                    double requested = intent != null && intent.Role == ResourceRole.Import ? intent.RequestedUnits : 0.0;
                    double matched = result == null ? 0.0 : result.Exchanges
                        .Where(item => item != null && item.ActualUnits > 0.0 && string.Equals(item.Plan.ResourceName, resource.Name, StringComparison.Ordinal)
                            && (item.Plan.ExporterHandle.Equals(terminal.Input.Handle) || item.Plan.ImporterHandle.Equals(terminal.Input.Handle)))
                        .Sum(item => item.ActualUnits);
                    matched = Math.Min(matched, Math.Max(offered, requested));
                    string failureReason = result == null ? null : result.Exchanges
                        .Where(item => item != null && (item.FailureKind != ExchangeCommitFailureKind.None
                            || string.Equals(item.Reason, "insufficient-electric-charge", StringComparison.Ordinal))
                            && string.Equals(item.Plan.ResourceName, resource.Name, StringComparison.Ordinal)
                            && (item.Plan.ExporterHandle.Equals(terminal.Input.Handle) || item.Plan.ImporterHandle.Equals(terminal.Input.Handle)))
                        .Select(item => item.Reason)
                        .FirstOrDefault(IsSupportedMutationFailureReason);
                    string stateCode;
                    if (!eligibility.Eligible) stateCode = "blocked";
                    else if (!resource.Eligible) stateCode = "ineligible-resource";
                    else if (intent == null) stateCode = "inactive";
                    else if (intent.RequestedUnits <= ExchangeStateEpsilon) stateCode = "fulfilled";
                    else if (!string.IsNullOrWhiteSpace(failureReason)) stateCode = failureReason;
                    else if (matched <= ExchangeStateEpsilon && insufficientElectricCharge) stateCode = "insufficient-electric-charge";
                    else if (matched <= ExchangeStateEpsilon) stateCode = intent.Role == ResourceRole.Export ? "unfulfilled-offer" : "unfulfilled-request";
                    else stateCode = intent.Role == ResourceRole.Export ? "offering" : "requesting";
                    return new TerminalResourceSnapshot(resource.Name, resource.AccessibleAmount, resource.AccessibleCapacity, resource.TotalAmount, resource.TotalCapacity, resource.DensityTonsPerUnit, resource.Eligible, resource.StatusCode, role, target, margin, offered, requested, matched, stateCode);
                })
                .ToList().AsReadOnly();

            TerminalActivitySnapshot activity;
            terminalActivity.TryGetValue(terminal.Input.Handle, out activity);
            return new TerminalSnapshot(
                terminal.Input.Handle,
                terminal.Input.BodyName,
                terminal.Input.VesselName,
                terminal.Input.TerminalEnabled,
                TransactionCode.Eligibility(eligibility.Code),
                terminal.Input.ThroughputTonsPerDay,
                terminal.Location,
                terminal.SituationCode,
                resources,
                activity);
        }

        private static bool HasInsufficientElectricCharge(RuntimeTerminal terminal)
        {
            if (terminal == null || !IsFinitePositive(terminal.Input.ElectricChargePerTon)) return false;
            ResourceInventory inventory = terminal.Input.ResourcePort == null
                ? null
                : terminal.Input.ResourcePort.GetInventory("ElectricCharge");
            return inventory != null && inventory.IsValid && inventory.Amount <= ExchangeStateEpsilon;
        }

        private static bool IsSupportedMutationFailureReason(string reason)
        {
            switch (reason)
            {
                case "checkpoint-capture-failed":
                case "exporter-resource-removal-failed":
                case "exporter-electric-charge-removal-failed":
                case "importer-resource-addition-failed":
                case "importer-electric-charge-removal-failed":
                case "insufficient-electric-charge":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsDeferredStatusReason(string reason)
        {
            return string.Equals(reason, "insufficient-electric-charge", StringComparison.Ordinal)
                || string.Equals(reason, "ambiguous-electric-charge-authorization", StringComparison.Ordinal)
                || string.Equals(reason, "ambiguous-vessel-collision", StringComparison.Ordinal)
                || string.Equals(reason, "stale-deferred-endpoint", StringComparison.Ordinal)
                || string.Equals(reason, "ambiguous-deferred-endpoint", StringComparison.Ordinal);
        }

        private IReadOnlyList<SoiExchangeSnapshot> BuildSoiSnapshots(
            IReadOnlyList<RuntimeTerminal> terminals,
            IReadOnlyDictionary<string, ExchangeIntentPlan> intents,
            IReadOnlyDictionary<string, double> actual)
        {
            var result = new List<SoiExchangeSnapshot>();
            foreach (IGrouping<string, RuntimeTerminal> bodyGroup in terminals.GroupBy(item => item.Input.BodyName, StringComparer.Ordinal).OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (RuntimeTerminal terminal in bodyGroup)
                    foreach (RuntimeResourceView resource in terminal.Resources) names.Add(resource.Name);
                foreach (ExchangeIntentPlan intent in intents.Values.Where(item => string.Equals(item.BodyName, bodyGroup.Key, StringComparison.Ordinal))) names.Add(intent.ResourceName);

                var resources = new List<ExchangeResourceSnapshot>();
                foreach (string resourceName in names.OrderBy(item => item, StringComparer.Ordinal))
                {
                    double offered = intents.Values.Where(item => string.Equals(item.BodyName, bodyGroup.Key, StringComparison.Ordinal) && string.Equals(item.ResourceName, resourceName, StringComparison.Ordinal) && item.Role == ResourceRole.Export).Sum(item => item.RequestedUnits);
                    double requested = intents.Values.Where(item => string.Equals(item.BodyName, bodyGroup.Key, StringComparison.Ordinal) && string.Equals(item.ResourceName, resourceName, StringComparison.Ordinal) && item.Role == ResourceRole.Import).Sum(item => item.RequestedUnits);
                    double matched;
                    actual.TryGetValue(bodyGroup.Key + "\0" + resourceName, out matched);
                    matched = Math.Min(matched, Math.Min(offered, requested));
                    resources.Add(new ExchangeResourceSnapshot(resourceName, offered, requested, matched));
                }
                result.Add(new SoiExchangeSnapshot(bodyGroup.Key, resources.AsReadOnly()));
            }
            return result.AsReadOnly();
        }

        private void LogResult(double now, ExchangeTickResult result)
        {
            if (result == null) return;
            exchangeLog.Add(result.Exchanges, wallClock(), infoLog);
            foreach (ExchangeTerminalResult terminal in result.Terminals)
            {
                if (terminal.Plan.Eligibility.Eligible || terminal.Plan.Eligibility.Code == EligibilityCode.TerminalDisabled) continue;
                TerminalHandle handle = terminal.Plan.Terminal.Handle;
                string key = "terminal:" + handle.VesselId.ToString("N") + ":" + handle.PartPersistentId + ":" + terminal.Plan.Eligibility.Code;
                Record(now, key, terminal.Plan.Terminal.VesselName + " paused: " + TransactionCode.Eligibility(terminal.Plan.Eligibility.Code) + ".", false);
            }
            foreach (SettledExchange exchange in result.Exchanges.Where(item => item.FailureKind != ExchangeCommitFailureKind.None))
            {
                string bodyName = DiagnosticName(exchange.Plan.BodyName);
                string resourceName = DiagnosticName(exchange.Plan.ResourceName);
                string exporterName = DiagnosticName(exchange.Plan.ExporterTerminal.VesselName);
                string importerName = DiagnosticName(exchange.Plan.ImporterTerminal.VesselName);
                string reason = DiagnosticName(exchange.Reason);
                string code = "exchange-failure:" + exchange.FailureKind + ":" + reason + ":" + bodyName + ":" + resourceName + ":" + exporterName + ":" + importerName;
                string message = "Exchange settlement failed: body=" + bodyName
                    + ", resource=" + resourceName
                    + ", exporter=" + exporterName
                    + ", importer=" + importerName
                    + ", reason=" + reason
                    + ", classification=" + exchange.FailureKind
                    + (string.IsNullOrWhiteSpace(exchange.FailureDetail) ? string.Empty : ", detail=" + exchange.FailureDetail)
                    + ".";
                Record(now, code, message, true);
            }
        }

        private static string DiagnosticName(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "<unnamed>" : value;
        }

        private void Record(double now, string code, string message, bool error)
        {
            double wallNow = wallClock();
            if (!IsFiniteNonNegative(wallNow)) wallNow = 0.0;
            double last;
            if (lastDiagnostic.TryGetValue(code, out last) && wallNow - last < DiagnosticRepeatSeconds) return;
            if (!lastDiagnostic.ContainsKey(code))
            {
                while (lastDiagnostic.Count >= DiagnosticIndexCapacity && diagnosticIndexOrder.Count > 0)
                    lastDiagnostic.Remove(diagnosticIndexOrder.Dequeue());
                diagnosticIndexOrder.Enqueue(code);
            }
            lastDiagnostic[code] = wallNow;
            diagnostics.Enqueue(new RuntimeDiagnosticSnapshot(now, code, message));
            while (diagnostics.Count > DiagnosticCapacity) diagnostics.Dequeue();
            if (error) errorLog(message); else warningLog(message);
        }

        private void FailClosed(double now, string code, string message)
        {
            sessionSafety.Fail(code);
            Record(now, code, message, true);
        }

        private void ResetPresentation()
        {
            activePolicies.Clear();
            terminalActivity.Clear();
            lastSuccessfulActivityUt.Clear();
            diagnostics.Clear();
            lastDiagnostic.Clear();
            diagnosticIndexOrder.Clear();
            exchangeLog.Clear();
        }

        private void PruneActivity(IReadOnlyList<RuntimeTerminal> terminals)
        {
            var current = new HashSet<TerminalHandle>(terminals.Select(item => item.Input.Handle));
            foreach (TerminalHandle handle in terminalActivity.Keys.Where(item => !current.Contains(item)).ToList()) terminalActivity.Remove(handle);
            foreach (TerminalHandle handle in lastSuccessfulActivityUt.Keys.Where(item => !current.Contains(item)).ToList()) lastSuccessfulActivityUt.Remove(handle);
        }

        private void PruneActivePolicies(IReadOnlyList<RuntimeTerminal> terminals)
        {
            var current = new HashSet<string>(StringComparer.Ordinal);
            if (terminals != null)
                foreach (RuntimeTerminal terminal in terminals)
                {
                    var resources = new HashSet<string>(terminal.Resources.Select(item => item.Name), StringComparer.Ordinal);
                    foreach (ResourcePolicy policy in terminal.Input.Policies)
                        if (policy != null && resources.Contains(policy.ResourceName))
                            current.Add(IntentKey(terminal.Input.Handle, policy.ResourceName));
                }
            foreach (string key in activePolicies.Where(item => !current.Contains(item)).ToList())
                activePolicies.Remove(key);
        }

        private IReadOnlyDictionary<string, bool> ActivePolicyMap()
        {
            var map = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (string key in activePolicies) map[key] = true;
            return map;
        }

        private void UpdateActivePolicies(ExchangePlan plan)
        {
            if (plan == null) return;
            foreach (ExchangeIntentPlan intent in plan.Intents)
            {
                if (intent == null) continue;
                string key = IntentKey(intent.Handle, intent.ResourceName);
                if (intent.IsActive) activePolicies.Add(key);
                else activePolicies.Remove(key);
            }
        }

        private DepotLinkSnapshot EmptySnapshot(double now, bool mutations, string status)
        {
            return EmptySnapshot(now, now, mutations, status);
        }

        private DepotLinkSnapshot EmptySnapshot(double now, double lastProcessedUt, bool mutations, string status)
        {
            IDeferredElectricChargeBackend backend = CurrentDeferredBackend();
            return new DepotLinkSnapshot(
                now,
                new RuntimeStatusSnapshot(lastProcessedUt, 0.0, adapterState, status, mutations,
                    backend == null ? SettlementBackendState.NotPresent : backend.State,
                    backend == null ? "not-present" : (backend.StatusCode ?? "unknown")),
                new List<SoiExchangeSnapshot>().AsReadOnly(),
                new List<TerminalSnapshot>().AsReadOnly(),
                new List<RuntimeDiagnosticSnapshot>(diagnostics).AsReadOnly());
        }

        private static string IntentKey(TerminalHandle handle, string resourceName)
        {
            return ExchangeTickInput.PolicyKey(handle, resourceName);
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFiniteNonNegative(value) && value > 0.0;
        }

        private IDeferredElectricChargeBackend CurrentDeferredBackend()
        {
            IDeferredElectricChargeBackend backend = configuredDeferredBackend ?? DeferredElectricChargeBackendRegistry.Current;
            if (!ReferenceEquals(backend, deferredBackend)) EnsureDeferredCoordinator(backend);
            return backend;
        }

        private void EnsureDeferredCoordinator(IDeferredElectricChargeBackend backend)
        {
            if (ReferenceEquals(backend, deferredBackend)) return;
            deferredBackend = backend;
            deferredCoordinator = backend == null ? null : new DeferredSettlementCoordinator(backend);
        }

        private void ResetDeferredBackend()
        {
            IDeferredElectricChargeBackend backend = CurrentDeferredBackend();
            if (backend == null) return;
            try
            {
                if (deferredCoordinator == null) EnsureDeferredCoordinator(backend);
                deferredCoordinator.Reset();
            }
            catch (Exception exception)
            {
                sessionSafety.Fail("deferred-backend-reset-failed");
                warningLog("Deferred backend reset failed: " + exception.GetBaseException().Message);
            }
        }
    }
}
