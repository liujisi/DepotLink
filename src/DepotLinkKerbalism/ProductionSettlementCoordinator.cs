using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using HarmonyLib;
using KBroker = KERBALISM.ResourceBroker;
using KRecipe = KERBALISM.ResourceRecipe;
using KResources = KERBALISM.VesselResources;
using UnityEngine;

namespace DepotLinkKerbalism
{
    /// <summary>Kerbalism adapter: EC authorization only, never payload mutation.</summary>
    internal sealed class ProductionSettlementBackend : IDeferredElectricChargeBackend
    {
        internal const string ReceiptResource = "_DepotLinkReceipt";
        internal const string ElectricCharge = "ElectricCharge";
        internal const double TimeoutSeconds = 300.0;

        private readonly Dictionary<string, RequestState> requests = new Dictionary<string, RequestState>(StringComparer.Ordinal);
        private readonly Queue<DeferredElectricChargeAuthorization> completed = new Queue<DeferredElectricChargeAuthorization>();
        private readonly HashSet<Guid> syncInFlight = new HashSet<Guid>();
        private readonly ProductionTelemetrySampler successTelemetry = new ProductionTelemetrySampler();
        private KBroker broker;
        private long generation;
        private bool ready;
        private SettlementBackendState state = SettlementBackendState.NotReady;
        private string statusCode = "compatibility-not-checked";

        public bool Ready { get { return ready; } }
        public SettlementBackendState State { get { return state; } }
        public string StatusCode { get { return statusCode; } }

        internal void SetCompatibility(bool compatible, string code)
        {
            ready = compatible;
            state = compatible ? SettlementBackendState.Ready : SettlementBackendState.NotReady;
            statusCode = string.IsNullOrWhiteSpace(code) ? (compatible ? "ready" : "compatibility-failed") : code;
            if (!compatible) CancelAll("compatibility-failed");
        }

        public void Reset()
        {
            requests.Clear();
            completed.Clear();
            syncInFlight.Clear();
            successTelemetry.Reset();
            generation++;
        }

        public bool Submit(DeferredElectricChargeRequest request)
        {
            if (!ready || request == null) return false;
            RequestState existing;
            if (requests.TryGetValue(request.Token, out existing)) return RequestsEqual(existing.Request, request);
            RequestState created = new RequestState(request, generation);
            created.ExporterResolved = ProductionSettlementSelection.IsImmediatelyResolved(request.RequestedTonnes, request.ExporterElectricChargePerTon);
            created.ImporterResolved = ProductionSettlementSelection.IsImmediatelyResolved(request.RequestedTonnes, request.ImporterElectricChargePerTon);
            requests.Add(request.Token, created);
            CompleteIfReady(created);
            return true;
        }

        public IReadOnlyList<DeferredElectricChargeAuthorization> DrainAuthorizations()
        {
            var result = new List<DeferredElectricChargeAuthorization>();
            while (completed.Count > 0) result.Add(completed.Dequeue());
            return result.AsReadOnly();
        }

        internal void CancelAll(string reason)
        {
            string code = string.IsNullOrWhiteSpace(reason) ? "cancelled" : reason;
            foreach (RequestState request in requests.Values.ToList())
                CompleteAmbiguous(request, code);
            syncInFlight.Clear();
        }

        internal void Update()
        {
            float now;
            try { now = Time.realtimeSinceStartup; } catch { return; }
            foreach (RequestState request in requests.Values.ToList())
                if (now - request.CreatedRealtime > TimeoutSeconds)
                    CompleteAmbiguous(request, "deferred-timeout");
        }

        internal bool TryPrepare(KResources resources, Vessel vessel, double elapsedSeconds, out ProductionAttempt attempt)
        {
            attempt = null;
            if (!ready || resources == null || vessel == null || double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0.0) return false;
            List<RequestState> matches = null;
            Guid vesselId = Guid.Empty;
            bool lockAcquired = false;
            try
            {
                vesselId = vessel.id;
                lockAcquired = syncInFlight.Add(vesselId);
                if (!lockAcquired) return false;

                matches = requests.Values.Where(item => !item.Completed && MatchesVessel(item.Request, vessel)).ToList();
                if (matches.Count == 0) { ReleaseSync(vesselId); lockAcquired = false; return false; }
                var demands = new List<EndpointDemand>();
                foreach (RequestState request in matches)
                {
                    bool exporter = ContainsTerminal(vessel, request.Request.Exporter.PartPersistentId);
                    bool importer = ContainsTerminal(vessel, request.Request.Importer.PartPersistentId);
                    double exporterElectricCharge = request.Request.RequestedTonnes * request.Request.ExporterElectricChargePerTon;
                    double importerElectricCharge = request.Request.RequestedTonnes * request.Request.ImporterElectricChargePerTon;
                    if (exporter && ProductionSettlementSelection.RequiresDemand(request.ExporterResolved, exporterElectricCharge))
                        demands.Add(new EndpointDemand(request, true, exporterElectricCharge));
                    if (importer && ProductionSettlementSelection.RequiresDemand(request.ImporterResolved, importerElectricCharge))
                        demands.Add(new EndpointDemand(request, false, importerElectricCharge));
                }
                if (demands.Count == 0) { ReleaseSync(vesselId); lockAcquired = false; return false; }

                var distinctTokens = demands.Select(item => item.State.Request.Token).Distinct(StringComparer.Ordinal).ToList();
                var created = new ProductionAttempt { Vessel = vessel, Demands = demands, Ambiguous = distinctTokens.Count > 1 };
                if (created.Ambiguous)
                {
                    // State is still assigned before Harmony returns; the finalizer
                    // path therefore retires all colliding transactions safely.
                    attempt = created;
                    foreach (RequestState request in matches) CompleteAmbiguous(request, "ambiguous-vessel-collision");
                    return true;
                }

                string receiptStatus;
                if (!ProbeReceiptGate.Validate(vessel, out receiptStatus))
                {
                    foreach (RequestState request in matches) CompleteAmbiguous(request, receiptStatus);
                    created.Ambiguous = true;
                    attempt = created;
                    return true;
                }

                double totalRequested = demands.Sum(item => item.RequestedElectricCharge);
                if (double.IsNaN(totalRequested) || double.IsInfinity(totalRequested) || totalRequested <= 0.0)
                {
                    foreach (RequestState request in matches) CompleteAmbiguous(request, "invalid-electric-charge-request");
                    created.Ambiguous = true;
                    attempt = created;
                    return true;
                }
                KRecipe recipe = new KRecipe(GetBroker());
                recipe.AddInput(ElectricCharge, totalRequested);
                recipe.AddOutput(ReceiptResource, 1.0, true);
                created.Recipe = recipe;
                created.TotalRequested = totalRequested;
                created.Token = "DLKS-" + (++generation).ToString("D12");
                attempt = created;
                return true;
            }
            catch (Exception exception)
            {
                string failureCode = PrepareFailureCode(exception);
                try { RetirePrepareMatches(vessel, matches, failureCode); }
                catch
                {
                    if (matches != null)
                        foreach (RequestState request in matches)
                            ForceRetire(request);
                }
                if (lockAcquired) ReleaseSync(vesselId);
                try
                {
                    ProductionLog.Warning("deferred prepare failed status=" + failureCode
                        + " exception=" + ProductionLog.ExceptionValue(exception));
                }
                catch { }
                return false;
            }
        }

        internal void Resolve(ProductionAttempt attempt, Exception exception)
        {
            if (attempt == null || attempt.Resolved) return;
            attempt.Resolved = true;
            if (attempt.Vessel != null) syncInFlight.Remove(attempt.Vessel.id);
            try
            {
                if (attempt.Ambiguous || exception != null)
                {
                    foreach (EndpointDemand demand in attempt.Demands) CompleteAmbiguous(demand.State, exception == null ? "ambiguous-vessel-collision" : "ambiguous-sync-exception");
                    return;
                }
                double fulfilled;
                double normalizedLeft;
                string error;
                if (!ProbeMath.TryResolveFulfillment(attempt.TotalRequested, attempt.Recipe.left, out fulfilled, out normalizedLeft, out error))
                {
                    foreach (EndpointDemand demand in attempt.Demands) CompleteAmbiguous(demand.State, "invalid-left-" + error);
                    return;
                }
                double ratio = attempt.TotalRequested <= 0.0 ? 0.0 : fulfilled / attempt.TotalRequested;
                foreach (EndpointDemand demand in attempt.Demands)
                    SetEndpointFulfillment(demand.State, demand.Exporter, demand.RequestedElectricCharge * ratio);
            }
            catch (Exception resolveException)
            {
                foreach (EndpointDemand demand in attempt.Demands) CompleteAmbiguous(demand.State, "resolve-failed-" + resolveException.GetType().Name);
            }
        }

        private void SetEndpointFulfillment(RequestState request, bool exporter, double amount)
        {
            if (exporter)
            {
                request.ExporterFulfilled = Math.Max(0.0, amount);
                request.ExporterResolved = true;
            }
            else
            {
                request.ImporterFulfilled = Math.Max(0.0, amount);
                request.ImporterResolved = true;
            }
            CompleteIfReady(request);
        }

        private void CompleteIfReady(RequestState request)
        {
            if (!request.ExporterResolved || !request.ImporterResolved || request.Completed) return;
            request.Completed = true;
            var authorization = new DeferredElectricChargeAuthorization(
                request.Request.Token,
                request.ExporterFulfilled,
                request.ImporterFulfilled,
                DeferredAuthorizationStatus.Fulfilled,
                "authorized");
            completed.Enqueue(authorization);
            LogAuthorizationSuccess(request, authorization);
            requests.Remove(request.Request.Token);
        }

        private void CompleteAmbiguous(RequestState request, string code)
        {
            if (request == null || request.Completed) return;
            request.Completed = true;
            request.ExporterResolved = request.ImporterResolved = true;
            string status = string.IsNullOrWhiteSpace(code) ? "ambiguous-authorization" : code;
            completed.Enqueue(new DeferredElectricChargeAuthorization(request.Request.Token, request.ExporterFulfilled, request.ImporterFulfilled, DeferredAuthorizationStatus.Ambiguous, status));
            LogAuthorizationWarning(request, status);
            requests.Remove(request.Request.Token);
        }

        private void RetirePrepareMatches(Vessel vessel, List<RequestState> matches, string failureCode)
        {
            List<RequestState> candidates = matches;
            if (candidates == null)
            {
                candidates = new List<RequestState>();
                try
                {
                    foreach (RequestState request in requests.Values.ToList())
                    {
                        bool matching;
                        try { matching = MatchesVessel(request.Request, vessel); }
                        catch { matching = true; }
                        if (matching) candidates.Add(request);
                    }
                }
                catch { }
            }

            foreach (RequestState request in candidates.ToList())
            {
                try { CompleteAmbiguous(request, failureCode); }
                catch { ForceRetire(request); }
            }
        }

        private void ForceRetire(RequestState request)
        {
            if (request == null) return;
            request.Completed = true;
            request.ExporterResolved = request.ImporterResolved = true;
            try { requests.Remove(request.Request.Token); } catch { }
        }

        private static string PrepareFailureCode(Exception exception)
        {
            string type = exception == null ? null : exception.GetType().Name;
            return "prepare-failed-" + (string.IsNullOrWhiteSpace(type) ? "Exception" : type);
        }

        private void LogAuthorizationSuccess(RequestState request, DeferredElectricChargeAuthorization authorization)
        {
            try
            {
                if (!successTelemetry.ShouldLogSuccess(Time.realtimeSinceStartup)) return;
                DeferredElectricChargeRequest value = request.Request;
                ProductionLog.Info("deferred-authorization core_token=" + value.Token
                    + " body=" + value.BodyName
                    + " resource=" + value.ResourceName
                    + " requested_tonnes=" + ProductionLog.Number(value.RequestedTonnes)
                    + " exporter_part_id=" + value.Exporter.PartPersistentId
                    + " importer_part_id=" + value.Importer.PartPersistentId
                    + " exporter_requested_ec=" + ProductionLog.Number(RequestedElectricCharge(value.RequestedTonnes, value.ExporterElectricChargePerTon))
                    + " importer_requested_ec=" + ProductionLog.Number(RequestedElectricCharge(value.RequestedTonnes, value.ImporterElectricChargePerTon))
                    + " exporter_fulfilled_ec=" + ProductionLog.Number(authorization.ExporterFulfilledElectricCharge)
                    + " importer_fulfilled_ec=" + ProductionLog.Number(authorization.ImporterFulfilledElectricCharge)
                    + " status=" + authorization.StatusCode);
            }
            catch { }
        }

        private static void LogAuthorizationWarning(RequestState request, string status)
        {
            try
            {
                ProductionLog.Warning("deferred-authorization core_token=" + request.Request.Token
                    + " status=" + status
                    + " exporter_fulfilled_ec=" + ProductionLog.Number(request.ExporterFulfilled)
                    + " importer_fulfilled_ec=" + ProductionLog.Number(request.ImporterFulfilled));
            }
            catch { }
        }

        private static double RequestedElectricCharge(double tonnes, double electricChargePerTon)
        {
            return tonnes * electricChargePerTon;
        }

        private void ReleaseSync(Guid vesselId)
        {
            syncInFlight.Remove(vesselId);
        }

        private static bool MatchesVessel(DeferredElectricChargeRequest request, Vessel vessel)
        {
            return request != null && (ContainsTerminal(vessel, request.Exporter.PartPersistentId) || ContainsTerminal(vessel, request.Importer.PartPersistentId));
        }

        private static bool RequestsEqual(DeferredElectricChargeRequest left, DeferredElectricChargeRequest right)
        {
            return left != null && right != null
                && left.Token == right.Token
                && left.Exporter.Equals(right.Exporter)
                && left.Importer.Equals(right.Importer)
                && left.BodyName == right.BodyName
                && left.ResourceName == right.ResourceName
                && left.RequestedTonnes == right.RequestedTonnes
                && left.ExporterElectricChargePerTon == right.ExporterElectricChargePerTon
                && left.ImporterElectricChargePerTon == right.ImporterElectricChargePerTon;
        }

        private static bool ContainsTerminal(Vessel vessel, uint partId)
        {
            if (vessel == null || partId == 0) return false;
            if (vessel.parts != null && vessel.parts.Any(item => item != null && item.persistentId == partId)) return true;
            ProtoVessel proto = vessel.protoVessel;
            return proto != null && proto.protoPartSnapshots != null && proto.protoPartSnapshots.Any(item => item != null && item.persistentId == partId);
        }

        private KBroker GetBroker()
        {
            if (broker == null) broker = KBroker.GetOrCreate("DepotLink", KBroker.BrokerCategory.VesselSystem, "DepotLink deferred ElectricCharge");
            return broker;
        }

        internal sealed class RequestState
        {
            internal RequestState(DeferredElectricChargeRequest request, long generation)
            {
                Request = request;
                CreatedGeneration = generation;
                CreatedRealtime = Time.realtimeSinceStartup;
            }
            internal DeferredElectricChargeRequest Request { get; }
            internal long CreatedGeneration { get; }
            internal float CreatedRealtime { get; }
            internal bool ExporterResolved;
            internal bool ImporterResolved;
            internal bool Completed;
            internal double ExporterFulfilled;
            internal double ImporterFulfilled;
        }

        internal sealed class EndpointDemand
        {
            internal EndpointDemand(RequestState state, bool exporter, double requestedElectricCharge)
            {
                State = state;
                Exporter = exporter;
                RequestedElectricCharge = requestedElectricCharge;
            }
            internal RequestState State { get; }
            internal bool Exporter { get; }
            internal double RequestedElectricCharge { get; }
        }

        internal sealed class ProductionAttempt
        {
            internal Vessel Vessel;
            internal KRecipe Recipe;
            internal List<EndpointDemand> Demands;
            internal string Token;
            internal double TotalRequested;
            internal bool Ambiguous;
            internal bool Resolved;
        }
    }

    internal static class ProductionSettlementPatch
    {
        [HarmonyPriority(Priority.Last)]
        internal static void Prefix(KResources __instance, Vessel v, double elapsed_s, ref ProductionSettlementBackend.ProductionAttempt __state)
        {
            ProductionSettlementBackend backend = ProductionBootstrap.Backend;
            ProductionSettlementBackend.ProductionAttempt attempt;
            if (backend == null || !backend.TryPrepare(__instance, v, elapsed_s, out attempt)) return;
            __state = attempt;
            if (attempt.Recipe != null) __instance.AddRecipe(attempt.Recipe);
        }

        internal static void Postfix(ProductionSettlementBackend.ProductionAttempt __state)
        {
            ProductionBootstrap.Backend?.Resolve(__state, null);
        }

        internal static Exception Finalizer(Exception __exception, ProductionSettlementBackend.ProductionAttempt __state)
        {
            if (__exception != null) ProductionBootstrap.Backend?.Resolve(__state, __exception);
            return __exception;
        }
    }
}
