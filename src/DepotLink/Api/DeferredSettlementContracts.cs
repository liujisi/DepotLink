using System;
using System.Collections.Generic;

namespace DepotLink.Api
{
    /// <summary>Bounded health state exposed by an optional deferred backend.</summary>
    public enum SettlementBackendState
    {
        NotPresent,
        Ready,
        NotReady,
        Failed
    }

    /// <summary>Stable status attached to one deferred EC authorization.</summary>
    public enum DeferredAuthorizationStatus
    {
        Fulfilled,
        Ambiguous,
        Failed
    }

    /// <summary>
    /// Immutable request for transport EC.  The core deliberately knows only
    /// endpoint handles and strings; a companion owns how EC is scheduled.
    /// </summary>
    public sealed class DeferredElectricChargeRequest
    {
        public DeferredElectricChargeRequest(
            string token,
            TerminalHandle exporter,
            TerminalHandle importer,
            string bodyName,
            string resourceName,
            double requestedTonnes,
            double exporterElectricChargePerTon,
            double importerElectricChargePerTon)
        {
            Identifier(token, nameof(token));
            Handle(exporter, nameof(exporter));
            Handle(importer, nameof(importer));
            if (exporter.Equals(importer)) throw new ArgumentException("Deferred endpoints must differ.", nameof(importer));
            Identifier(bodyName, nameof(bodyName));
            Identifier(resourceName, nameof(resourceName));
            FiniteNonNegative(requestedTonnes, nameof(requestedTonnes));
            FiniteNonNegative(exporterElectricChargePerTon, nameof(exporterElectricChargePerTon));
            FiniteNonNegative(importerElectricChargePerTon, nameof(importerElectricChargePerTon));
            Token = token;
            Exporter = exporter;
            Importer = importer;
            BodyName = bodyName;
            ResourceName = resourceName;
            RequestedTonnes = requestedTonnes;
            ExporterElectricChargePerTon = exporterElectricChargePerTon;
            ImporterElectricChargePerTon = importerElectricChargePerTon;
        }

        public string Token { get; }
        public TerminalHandle Exporter { get; }
        public TerminalHandle Importer { get; }
        public string BodyName { get; }
        public string ResourceName { get; }
        public double RequestedTonnes { get; }
        public double ExporterElectricChargePerTon { get; }
        public double ImporterElectricChargePerTon { get; }

        private static void Handle(TerminalHandle value, string name)
        {
            if (value.VesselId == Guid.Empty || value.PartPersistentId == 0)
                throw new ArgumentException("A terminal handle must contain a vessel and persistent part ID.", name);
        }

        private static void Identifier(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("An identifier is required.", name);
        }

        private static void FiniteNonNegative(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
                throw new ArgumentOutOfRangeException(name);
        }
    }

    /// <summary>Result emitted by a deferred EC participant after one sync.</summary>
    public sealed class DeferredElectricChargeAuthorization
    {
        public DeferredElectricChargeAuthorization(
            string token,
            double exporterFulfilledElectricCharge,
            double importerFulfilledElectricCharge,
            DeferredAuthorizationStatus status,
            string statusCode = null)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("A token is required.", nameof(token));
            FiniteNonNegative(exporterFulfilledElectricCharge, nameof(exporterFulfilledElectricCharge));
            FiniteNonNegative(importerFulfilledElectricCharge, nameof(importerFulfilledElectricCharge));
            if (!Enum.IsDefined(typeof(DeferredAuthorizationStatus), status)) throw new ArgumentOutOfRangeException(nameof(status));
            if (status == DeferredAuthorizationStatus.Ambiguous && string.IsNullOrWhiteSpace(statusCode)) statusCode = "ambiguous-authorization";
            if (string.IsNullOrWhiteSpace(statusCode)) statusCode = status == DeferredAuthorizationStatus.Fulfilled ? "authorized" : "authorization-failed";
            Token = token;
            ExporterFulfilledElectricCharge = exporterFulfilledElectricCharge;
            ImporterFulfilledElectricCharge = importerFulfilledElectricCharge;
            Status = status;
            StatusCode = statusCode;
        }

        public string Token { get; }
        public double ExporterFulfilledElectricCharge { get; }
        public double ImporterFulfilledElectricCharge { get; }
        public DeferredAuthorizationStatus Status { get; }
        public string StatusCode { get; }

        private static void FiniteNonNegative(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
                throw new ArgumentOutOfRangeException(name);
        }
    }

    /// <summary>
    /// Optional backend implemented by an integration package.  It owns EC
    /// authorization only; it never receives payload ports or mutates cargo.
    /// </summary>
    public interface IDeferredElectricChargeBackend
    {
        bool Ready { get; }
        SettlementBackendState State { get; }
        string StatusCode { get; }
        void Reset();
        bool Submit(DeferredElectricChargeRequest request);
        IReadOnlyList<DeferredElectricChargeAuthorization> DrainAuthorizations();
    }

    /// <summary>Single optional backend registration for the current game.</summary>
    public static class DeferredElectricChargeBackendRegistry
    {
        private static IDeferredElectricChargeBackend backend;
        private static bool registrationFailed;

        public static IDeferredElectricChargeBackend Current { get { return backend; } }
        public static bool RegistrationFailed { get { return registrationFailed; } }

        public static bool Register(IDeferredElectricChargeBackend value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (backend != null && !ReferenceEquals(backend, value))
            {
                registrationFailed = true;
                return false;
            }
            backend = value;
            return true;
        }

        public static void Clear()
        {
            backend = null;
            registrationFailed = false;
        }
    }
}
