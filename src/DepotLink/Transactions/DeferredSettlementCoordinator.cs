using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Resources;

namespace DepotLink.Transactions
{
    /// <summary>
    /// Core-side deferred settlement.  It owns planned cargo and endpoint
    /// locks; the registered backend owns only transport-EC authorization.
    /// </summary>
    public sealed class DeferredSettlementCoordinator
    {
        private const double Epsilon = 1e-9;
        private const double MutationToleranceFraction = 1e-6;
        private readonly IDeferredElectricChargeBackend backend;
        private readonly Dictionary<string, PendingExchange> pending = new Dictionary<string, PendingExchange>(StringComparer.Ordinal);
        private readonly HashSet<EndpointLock> endpointLocks = new HashSet<EndpointLock>();
        private readonly Dictionary<ExchangeKey, double> accruedUnits = new Dictionary<ExchangeKey, double>();
        private long nextToken;
        private int roundRobinCursor;

        public DeferredSettlementCoordinator(IDeferredElectricChargeBackend backend)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        public int PendingCount { get { return pending.Count; } }
        public SettlementBackendState BackendState { get { return backend.State; } }
        public string BackendStatusCode { get { return backend.StatusCode; } }

        public void Reset()
        {
            pending.Clear();
            endpointLocks.Clear();
            accruedUnits.Clear();
            roundRobinCursor = 0;
            backend.Reset();
        }

        /// <summary>
        /// Drains prior authorizations, commits payload against the current
        /// terminal plans, then submits currently eligible non-overlapping
        /// exchanges.  Call once per runtime flush.
        /// </summary>
        public ExchangeTickResult Process(ExchangePlan currentPlan, IEnumerable<ExchangeTerminalTickInput> currentTerminals)
        {
            if (currentPlan == null) throw new ArgumentNullException(nameof(currentPlan));
            if (currentTerminals == null) throw new ArgumentNullException(nameof(currentTerminals));
            if (!backend.Ready) throw new InvalidOperationException("Deferred settlement backend is not ready.");

            var terminals = new List<ExchangeTerminalTickInput>(currentTerminals.Where(item => item != null));
            var settled = Drain(currentPlan, terminals);
            if (settled.Any(item => item != null && IsRollbackFailure(item.FailureKind)))
            {
                Reset();
                return BuildResult(currentPlan, settled);
            }
            Accrue(currentPlan);
            Queue(currentPlan);
            return BuildResult(currentPlan, settled);
        }

        private void Accrue(ExchangePlan plan)
        {
            var currentKeys = new HashSet<ExchangeKey>();
            foreach (PlannedExchange exchange in plan.Exchanges)
            {
                ExchangeKey key;
                if (!TryGetKey(exchange, out key) || !currentKeys.Add(key)) continue;

                double requested = exchange.RequestedUnits;
                if (!IsFiniteNonNegative(requested) || requested <= Epsilon)
                {
                    accruedUnits.Remove(key);
                    continue;
                }

                double current;
                if (!accruedUnits.TryGetValue(key, out current) || !IsFiniteNonNegative(current)) current = 0.0;
                double addition = IsFiniteNonNegative(exchange.PlannedUnits) ? exchange.PlannedUnits : 0.0;
                double total = current + addition;
                if (!IsFiniteNonNegative(total)) total = requested;
                accruedUnits[key] = Math.Min(requested, total);
            }

            foreach (ExchangeKey key in accruedUnits.Keys.Where(item => !currentKeys.Contains(item)).ToList())
                accruedUnits.Remove(key);
        }

        private List<SettledExchange> Drain(ExchangePlan currentPlan, IReadOnlyList<ExchangeTerminalTickInput> terminals)
        {
            IReadOnlyList<DeferredElectricChargeAuthorization> authorizations = backend.DrainAuthorizations()
                ?? new List<DeferredElectricChargeAuthorization>().AsReadOnly();
            var settled = new List<SettledExchange>();
            foreach (DeferredElectricChargeAuthorization authorization in authorizations)
            {
                if (authorization == null) continue;
                PendingExchange item;
                if (!pending.TryGetValue(authorization.Token, out item)) continue;
                pending.Remove(authorization.Token);
                endpointLocks.Remove(new EndpointLock(item.Request.Exporter.PartPersistentId));
                endpointLocks.Remove(new EndpointLock(item.Request.Importer.PartPersistentId));

                if (authorization.Status != DeferredAuthorizationStatus.Fulfilled)
                {
                    settled.Add(new SettledExchange(item.Plan, 0.0,
                        authorization.ExporterFulfilledElectricCharge,
                        authorization.ImporterFulfilledElectricCharge,
                        authorization.Status == DeferredAuthorizationStatus.Ambiguous
                            ? (string.IsNullOrWhiteSpace(authorization.StatusCode) ? "ambiguous-electric-charge-authorization" : authorization.StatusCode)
                            : (string.IsNullOrWhiteSpace(authorization.StatusCode) ? "deferred-electric-charge-failed" : authorization.StatusCode),
                        ExchangeCommitFailureKind.None));
                    continue;
                }

                ExchangeIntentPlan exporter;
                ExchangeIntentPlan importer;
                string staleReason;
                if (!TryResolve(currentPlan, terminals, item.Request.Exporter, item.Request.BodyName, item.Request.ResourceName, ResourceRole.Export, out exporter, out staleReason)
                    || !TryResolve(currentPlan, terminals, item.Request.Importer, item.Request.BodyName, item.Request.ResourceName, ResourceRole.Import, out importer, out staleReason)
                    || exporter.Handle.Equals(importer.Handle))
                {
                    settled.Add(new SettledExchange(item.Plan, 0.0,
                        authorization.ExporterFulfilledElectricCharge,
                        authorization.ImporterFulfilledElectricCharge,
                        string.IsNullOrWhiteSpace(staleReason) ? "stale-deferred-endpoint" : staleReason,
                        ExchangeCommitFailureKind.None));
                    continue;
                }

                PlannedExchange current = new PlannedExchange(exporter, importer, item.Plan.PlannedUnits);
                double units = AuthorizedUnits(current, authorization);
                if (units <= Epsilon)
                {
                    settled.Add(new SettledExchange(current, 0.0,
                        authorization.ExporterFulfilledElectricCharge,
                        authorization.ImporterFulfilledElectricCharge,
                        ExchangeStateCodes.InsufficientElectricCharge,
                        ExchangeCommitFailureKind.None));
                    continue;
                }

                double revalidated;
                string reason;
                if (!TryRevalidate(current, units, out revalidated, out reason))
                {
                    settled.Add(new SettledExchange(current, 0.0,
                        authorization.ExporterFulfilledElectricCharge,
                        authorization.ImporterFulfilledElectricCharge,
                        reason,
                        ExchangeCommitFailureKind.None));
                    continue;
                }

                SettledExchange result = SettlePayload(current, revalidated,
                    authorization.ExporterFulfilledElectricCharge,
                    authorization.ImporterFulfilledElectricCharge);
                settled.Add(result);
                if (IsRollbackFailure(result.FailureKind)) break;
            }
            return settled;
        }

        private void Queue(ExchangePlan plan)
        {
            var candidates = plan.Exchanges
                .Where(item => item != null && item.PlannedUnits > Epsilon)
                .OrderBy(item => item.BodyName, StringComparer.Ordinal)
                .ThenBy(item => item.ResourceName, StringComparer.Ordinal)
                .ThenBy(item => item.ExporterHandle.PartPersistentId)
                .ThenBy(item => item.ImporterHandle.PartPersistentId)
                .ToList();
            if (candidates.Count == 0) return;
            int start = roundRobinCursor % candidates.Count;
            roundRobinCursor = (roundRobinCursor + 1) % candidates.Count;
            for (int offset = 0; offset < candidates.Count; offset++)
            {
                PlannedExchange exchange = candidates[(start + offset) % candidates.Count];
                EndpointLock exporterLock = new EndpointLock(exchange.ExporterHandle.PartPersistentId);
                EndpointLock importerLock = new EndpointLock(exchange.ImporterHandle.PartPersistentId);
                if (endpointLocks.Contains(exporterLock) || endpointLocks.Contains(importerLock)) continue;

                ExchangeKey key;
                double accrued;
                if (!TryGetKey(exchange, out key) || !accruedUnits.TryGetValue(key, out accrued)
                    || !IsFinitePositive(accrued)) continue;
                double requested = exchange.RequestedUnits;
                if (!IsFinitePositive(requested)) continue;
                double requestedUnits = Math.Min(accrued, requested);
                if (!IsFinitePositive(requestedUnits)) continue;
                PlannedExchange candidate = new PlannedExchange(exchange.Exporter, exchange.Importer, requestedUnits);
                double transferable;
                if (!TryCurrentTransferableUnits(candidate, requestedUnits, out transferable)) continue;
                PlannedExchange submitted = transferable < requestedUnits
                    ? new PlannedExchange(exchange.Exporter, exchange.Importer, transferable)
                    : candidate;

                string token = "DLX-" + (++nextToken).ToString("D12", CultureInfo.InvariantCulture);
                DeferredElectricChargeRequest request;
                try
                {
                    request = new DeferredElectricChargeRequest(token,
                        exchange.ExporterHandle,
                        exchange.ImporterHandle,
                        exchange.BodyName,
                        exchange.ResourceName,
                        submitted.PlannedTonnes,
                        exchange.ExporterTerminal.ElectricChargePerTon,
                        exchange.ImporterTerminal.ElectricChargePerTon);
                }
                catch
                {
                    continue;
                }
                bool accepted;
                try { accepted = backend.Submit(request); }
                catch { accepted = false; }
                if (!accepted) continue;
                pending.Add(token, new PendingExchange(request, submitted));
                endpointLocks.Add(exporterLock);
                endpointLocks.Add(importerLock);
                double remaining = accrued - transferable;
                if (!IsFinitePositive(remaining)) accruedUnits.Remove(key);
                else accruedUnits[key] = Math.Min(requested, remaining);
            }
        }

        private static bool TryResolve(
            ExchangePlan currentPlan,
            IReadOnlyList<ExchangeTerminalTickInput> terminals,
            TerminalHandle original,
            string bodyName,
            string resourceName,
            ResourceRole role,
            out ExchangeIntentPlan resolved,
            out string reason)
        {
            resolved = null;
            reason = null;
            var candidates = currentPlan.Intents
                .Where(item => item != null
                    && item.Handle.PartPersistentId == original.PartPersistentId
                    && string.Equals(item.BodyName, bodyName, StringComparison.Ordinal)
                    && string.Equals(item.ResourceName, resourceName, StringComparison.Ordinal)
                    && item.Role == role)
                .ToList();
            // The plan is authoritative for policy/boundary.  Require the
            // physical terminal identity to be present exactly once too.
            int terminalCount = terminals.Count(item => item.Handle.PartPersistentId == original.PartPersistentId
                && string.Equals(item.BodyName, bodyName, StringComparison.Ordinal));
            if (terminalCount != 1 || candidates.Count != 1)
            {
                reason = terminalCount > 1 || candidates.Count > 1
                    ? "ambiguous-deferred-endpoint"
                    : "stale-deferred-endpoint";
                return false;
            }
            resolved = candidates[0];
            return true;
        }

        private static double AuthorizedUnits(PlannedExchange exchange, DeferredElectricChargeAuthorization authorization)
        {
            double tonnes = exchange.PlannedTonnes;
            tonnes = Math.Min(tonnes, SupportedTonnes(authorization.ExporterFulfilledElectricCharge, exchange.ExporterTerminal.ElectricChargePerTon));
            tonnes = Math.Min(tonnes, SupportedTonnes(authorization.ImporterFulfilledElectricCharge, exchange.ImporterTerminal.ElectricChargePerTon));
            return tonnes <= Epsilon ? 0.0 : tonnes / exchange.Density;
        }

        private static double SupportedTonnes(double fulfilled, double electricChargePerTon)
        {
            if (electricChargePerTon <= 0.0) return double.PositiveInfinity;
            if (double.IsNaN(fulfilled) || double.IsInfinity(fulfilled) || fulfilled <= 0.0) return 0.0;
            return fulfilled / electricChargePerTon;
        }

        private static bool TryRevalidate(PlannedExchange exchange, double requestedUnits, out double units, out string reason)
        {
            units = 0.0;
            reason = "stale-deferred-boundary";
            if (exchange == null || exchange.ExporterHandle.Equals(exchange.ImporterHandle)
                || !string.Equals(exchange.Exporter.BodyName, exchange.Importer.BodyName, StringComparison.Ordinal)
                || !string.Equals(exchange.BodyName, exchange.Exporter.BodyName, StringComparison.Ordinal)
                || !string.Equals(exchange.ResourceName, exchange.Exporter.ResourceName, StringComparison.Ordinal)
                || !string.Equals(exchange.ResourceName, exchange.Importer.ResourceName, StringComparison.Ordinal)
                || double.IsNaN(exchange.Density) || double.IsInfinity(exchange.Density) || exchange.Density <= 0.0)
            {
                reason = "stale-deferred-endpoint";
                return false;
            }
            if (!TryCurrentTransferableUnits(exchange, requestedUnits, out units)) return false;
            reason = null;
            return units > Epsilon;
        }

        private static bool TryCurrentTransferableUnits(PlannedExchange exchange, double requestedUnits, out double units)
        {
            units = 0.0;
            if (exchange == null || !IsFinitePositive(requestedUnits)
                || exchange.ExporterTerminal == null || exchange.ImporterTerminal == null
                || exchange.ExporterTerminal.ResourcePort == null || exchange.ImporterTerminal.ResourcePort == null)
                return false;

            ResourceInventory exporter = exchange.ExporterTerminal.ResourcePort.GetInventory(exchange.ResourceName);
            ResourceInventory importer = exchange.ImporterTerminal.ResourcePort.GetInventory(exchange.ResourceName);
            if (exporter == null || importer == null || !exporter.IsValid || !importer.IsValid) return false;

            double available = Math.Max(0.0, exporter.Amount - exchange.ExportBoundaryAmount);
            double room = Math.Min(Math.Max(0.0, importer.Capacity - importer.Amount),
                Math.Max(0.0, exchange.ImportBoundaryAmount - importer.Amount));
            double transferable = Math.Min(requestedUnits, Math.Min(available, room));
            if (!IsFinitePositive(transferable)) return false;
            units = transferable;
            return true;
        }

        private static SettledExchange SettlePayload(PlannedExchange exchange, double units, double exporterEc, double importerEc)
        {
            IResourcePortCheckpoint exporterCheckpoint = null;
            IResourcePortCheckpoint importerCheckpoint = null;
            string failureReason = ExchangeStateCodes.CheckpointCaptureFailed;
            try
            {
                // The checkpoint intentionally contains only the payload. EC
                // was charged by the backend and must never be mutated here.
                exporterCheckpoint = exchange.ExporterTerminal.ResourcePort.Capture(new[] { exchange.ResourceName });
                importerCheckpoint = exchange.ImporterTerminal.ResourcePort.Capture(new[] { exchange.ResourceName });
                if (exporterCheckpoint == null || importerCheckpoint == null) throw new InvalidOperationException("Payload checkpoint missing.");
                failureReason = ExchangeStateCodes.ExporterResourceRemovalFailed;
                RequireClose(units, exchange.ExporterTerminal.ResourcePort.Remove(exchange.ResourceName, units));
                failureReason = ExchangeStateCodes.ImporterResourceAdditionFailed;
                RequireClose(units, exchange.ImporterTerminal.ResourcePort.Add(exchange.ResourceName, units));
                return new SettledExchange(exchange, units, exporterEc, importerEc, "none", ExchangeCommitFailureKind.None);
            }
            catch (Exception exception)
            {
                bool exporterRollbackFailed = !TryRollback(exporterCheckpoint);
                bool importerRollbackFailed = !TryRollback(importerCheckpoint);
                ExchangeCommitFailureKind kind = exporterRollbackFailed && importerRollbackFailed
                    ? ExchangeCommitFailureKind.BothRollbackFailed
                    : exporterRollbackFailed ? ExchangeCommitFailureKind.ExporterRollbackFailed
                    : importerRollbackFailed ? ExchangeCommitFailureKind.ImporterRollbackFailed
                    : ExchangeCommitFailureKind.MutationFailed;
                return new SettledExchange(exchange, 0.0, exporterEc, importerEc, failureReason, kind, Detail(exception));
            }
        }

        private ExchangeTickResult BuildResult(ExchangePlan plan, IReadOnlyList<SettledExchange> settled)
        {
            var imported = new Dictionary<TerminalHandle, double>();
            var exported = new Dictionary<TerminalHandle, double>();
            var exporterEc = new Dictionary<TerminalHandle, double>();
            var importerEc = new Dictionary<TerminalHandle, double>();
            foreach (SettledExchange item in settled)
            {
                if (item == null) continue;
                TerminalHandle exporter = item.Plan.ExporterHandle;
                TerminalHandle importer = item.Plan.ImporterHandle;
                Add(exported, exporter, item.ActualTonnes);
                Add(imported, importer, item.ActualTonnes);
                Add(exporterEc, exporter, item.ExporterElectricChargeUsed);
                Add(importerEc, importer, item.ImporterElectricChargeUsed);
            }
            var terminalResults = plan.Terminals.Select(item => new ExchangeTerminalResult(
                item,
                Get(exported, item.Terminal.Handle),
                Get(imported, item.Terminal.Handle),
                Get(exporterEc, item.Terminal.Handle),
                Get(importerEc, item.Terminal.Handle))).ToList();
            var actualByMarket = settled.Where(item => item != null && item.ActualUnits > Epsilon)
                .GroupBy(item => Key(item.Plan.BodyName, item.Plan.ResourceName), StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Sum(item => item.ActualUnits), StringComparer.Ordinal);
            var markets = plan.Markets.Select(item =>
            {
                double actual;
                actualByMarket.TryGetValue(Key(item.BodyName, item.ResourceName), out actual);
                return new ExchangeMarketResult(item.BodyName, item.ResourceName, item.OfferedUnits, item.RequestedUnits, actual);
            }).ToList();
            bool aborted = settled.Any(item => item != null && (item.FailureKind == ExchangeCommitFailureKind.ExporterRollbackFailed
                || item.FailureKind == ExchangeCommitFailureKind.ImporterRollbackFailed
                || item.FailureKind == ExchangeCommitFailureKind.BothRollbackFailed));
            return new ExchangeTickResult(settled, terminalResults, markets, aborted);
        }

        private static void Add(IDictionary<TerminalHandle, double> values, TerminalHandle key, double amount)
        {
            double current;
            values.TryGetValue(key, out current);
            values[key] = current + Math.Max(0.0, amount);
        }

        private static double Get(IReadOnlyDictionary<TerminalHandle, double> values, TerminalHandle key)
        {
            double result;
            return values.TryGetValue(key, out result) ? result : 0.0;
        }

        private static void RequireClose(double expected, double actual)
        {
            double tolerance = Math.Abs(expected) * MutationToleranceFraction;
            if (double.IsNaN(actual) || double.IsInfinity(actual) || Math.Abs(expected - actual) > tolerance)
                throw new InvalidOperationException("Payload mutation did not match the authorized amount.");
        }

        private static bool TryRollback(IResourcePortCheckpoint checkpoint)
        {
            if (checkpoint == null) return true;
            try { checkpoint.Rollback(); return true; } catch { return false; }
        }

        private static bool IsRollbackFailure(ExchangeCommitFailureKind kind)
        {
            return kind == ExchangeCommitFailureKind.ExporterRollbackFailed
                || kind == ExchangeCommitFailureKind.ImporterRollbackFailed
                || kind == ExchangeCommitFailureKind.BothRollbackFailed;
        }

        private static string Detail(Exception exception)
        {
            if (exception == null) return null;
            string text = exception.GetBaseException().GetType().Name + ": " + exception.GetBaseException().Message;
            text = text.Replace("\r", " ").Replace("\n", " ");
            return text.Length > 256 ? text.Substring(0, 253) + "..." : text;
        }

        private static string Key(string body, string resource) { return (body ?? string.Empty) + "\0" + (resource ?? string.Empty); }

        private static bool TryGetKey(PlannedExchange exchange, out ExchangeKey key)
        {
            if (exchange == null)
            {
                key = default(ExchangeKey);
                return false;
            }
            key = new ExchangeKey(exchange.BodyName, exchange.ResourceName,
                exchange.ExporterHandle.PartPersistentId, exchange.ImporterHandle.PartPersistentId);
            return true;
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFiniteNonNegative(value) && value > Epsilon;
        }

        private sealed class PendingExchange
        {
            internal PendingExchange(DeferredElectricChargeRequest request, PlannedExchange plan) { Request = request; Plan = plan; }
            internal DeferredElectricChargeRequest Request { get; }
            internal PlannedExchange Plan { get; }
        }

        private struct ExchangeKey : IEquatable<ExchangeKey>
        {
            internal ExchangeKey(string bodyName, string resourceName, uint exporterPartId, uint importerPartId)
            {
                BodyName = bodyName;
                ResourceName = resourceName;
                ExporterPartId = exporterPartId;
                ImporterPartId = importerPartId;
            }

            internal string BodyName { get; }
            internal string ResourceName { get; }
            internal uint ExporterPartId { get; }
            internal uint ImporterPartId { get; }

            public bool Equals(ExchangeKey other)
            {
                return ExporterPartId == other.ExporterPartId
                    && ImporterPartId == other.ImporterPartId
                    && string.Equals(BodyName, other.BodyName, StringComparison.Ordinal)
                    && string.Equals(ResourceName, other.ResourceName, StringComparison.Ordinal);
            }

            public override bool Equals(object obj) { return obj is ExchangeKey && Equals((ExchangeKey)obj); }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = 17;
                    hash = hash * 31 + StringComparer.Ordinal.GetHashCode(BodyName ?? string.Empty);
                    hash = hash * 31 + StringComparer.Ordinal.GetHashCode(ResourceName ?? string.Empty);
                    hash = hash * 31 + ExporterPartId.GetHashCode();
                    hash = hash * 31 + ImporterPartId.GetHashCode();
                    return hash;
                }
            }
        }

        private struct EndpointLock : IEquatable<EndpointLock>
        {
            internal EndpointLock(uint partPersistentId) { PartPersistentId = partPersistentId; }
            internal uint PartPersistentId { get; }
            public bool Equals(EndpointLock other) { return PartPersistentId == other.PartPersistentId; }
            public override bool Equals(object obj) { return obj is EndpointLock && Equals((EndpointLock)obj); }
            public override int GetHashCode() { return (int)PartPersistentId; }
        }
    }
}
