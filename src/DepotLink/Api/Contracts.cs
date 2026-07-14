using System;
using System.Collections.Generic;
using DepotLink.Domain;

namespace DepotLink.Api
{
    public interface IDepotLinkService
    {
        DepotLinkSnapshot GetSnapshot();

        // Mutation methods flush elapsed time under the previous role before applying the change.
        ValidationResult SetResourcePolicy(TerminalHandle terminal, ResourcePolicyUpdate update);
        ValidationResult ClearResourcePolicy(TerminalHandle terminal, string resourceName);
        void FlushToNow();
    }

    public interface IClock
    {
        double UniversalTime { get; }
    }

    public interface IResourceCacheInvalidator
    {
        void Invalidate(Vessel vessel);
        void Invalidate(ProtoVessel vessel);
    }

    public sealed class ValidationResult
    {
        private ValidationResult(bool success, string errorCode)
        {
            Success = success;
            ErrorCode = errorCode;
        }

        public bool Success { get; }
        public string ErrorCode { get; }
        public static ValidationResult Ok() => new ValidationResult(true, null);
        public static ValidationResult Fail(string errorCode) => new ValidationResult(false, errorCode);
    }

    public struct TerminalHandle : IEquatable<TerminalHandle>
    {
        public TerminalHandle(Guid vesselId, uint partPersistentId)
        {
            VesselId = vesselId;
            PartPersistentId = partPersistentId;
        }

        public Guid VesselId { get; }
        public uint PartPersistentId { get; }

        public bool Equals(TerminalHandle other)
        {
            return VesselId.Equals(other.VesselId) && PartPersistentId == other.PartPersistentId;
        }

        public override bool Equals(object obj)
        {
            return obj is TerminalHandle && Equals((TerminalHandle)obj);
        }

        public override int GetHashCode()
        {
            unchecked { return (VesselId.GetHashCode() * 397) ^ (int)PartPersistentId; }
        }
    }

    public sealed class DepotLinkSnapshot
    {
        public DepotLinkSnapshot(
            double universalTime,
            RuntimeStatusSnapshot runtimeStatus,
            IReadOnlyList<SoiExchangeSnapshot> sois,
            IReadOnlyList<TerminalSnapshot> terminals)
            : this(universalTime, runtimeStatus, sois, terminals, new List<RuntimeDiagnosticSnapshot>().AsReadOnly())
        {
        }

        public DepotLinkSnapshot(
            double universalTime,
            RuntimeStatusSnapshot runtimeStatus,
            IReadOnlyList<SoiExchangeSnapshot> sois,
            IReadOnlyList<TerminalSnapshot> terminals,
            IReadOnlyList<RuntimeDiagnosticSnapshot> diagnostics)
        {
            SnapshotValidation.FiniteNonNegative(universalTime, nameof(universalTime));
            if (runtimeStatus == null) throw new ArgumentNullException(nameof(runtimeStatus));
            UniversalTime = universalTime;
            SnapshotValidation.Members(sois, nameof(sois));
            SnapshotValidation.Members(terminals, nameof(terminals));
            SnapshotValidation.Members(diagnostics, nameof(diagnostics));
            RuntimeStatus = runtimeStatus;
            Sois = new List<SoiExchangeSnapshot>(sois).AsReadOnly();
            Terminals = new List<TerminalSnapshot>(terminals).AsReadOnly();
            Diagnostics = new List<RuntimeDiagnosticSnapshot>(diagnostics).AsReadOnly();
        }

        public double UniversalTime { get; }
        public RuntimeStatusSnapshot RuntimeStatus { get; }
        public IReadOnlyList<SoiExchangeSnapshot> Sois { get; }
        public IReadOnlyList<TerminalSnapshot> Terminals { get; }
        public IReadOnlyList<RuntimeDiagnosticSnapshot> Diagnostics { get; }
    }

    public sealed class RuntimeDiagnosticSnapshot
    {
        public RuntimeDiagnosticSnapshot(double universalTime, string code, string message)
        {
            SnapshotValidation.FiniteNonNegative(universalTime, nameof(universalTime));
            SnapshotValidation.Identifier(code, nameof(code));
            SnapshotValidation.Identifier(message, nameof(message));
            UniversalTime = universalTime;
            Code = code;
            Message = message;
        }

        public double UniversalTime { get; }
        public string Code { get; }
        public string Message { get; }
    }

    public enum ResourceCacheAdapterState
    {
        NotPresent,
        Ready,
        BindingFailed
    }

    public sealed class RuntimeStatusSnapshot
    {
        public RuntimeStatusSnapshot(
            double lastProcessedUt,
            double elapsedUt,
            ResourceCacheAdapterState adapterState,
            string adapterStatusCode,
            bool mutationsEnabled)
            : this(lastProcessedUt, elapsedUt, adapterState, adapterStatusCode, mutationsEnabled,
                SettlementBackendState.NotPresent, "not-present")
        {
        }

        public RuntimeStatusSnapshot(
            double lastProcessedUt,
            double elapsedUt,
            ResourceCacheAdapterState adapterState,
            string adapterStatusCode,
            bool mutationsEnabled,
            SettlementBackendState backendState,
            string backendStatusCode)
        {
            SnapshotValidation.FiniteNonNegative(lastProcessedUt, nameof(lastProcessedUt));
            SnapshotValidation.FiniteNonNegative(elapsedUt, nameof(elapsedUt));
            SnapshotValidation.EnumValue(adapterState, nameof(adapterState));
            SnapshotValidation.Identifier(adapterStatusCode, nameof(adapterStatusCode));
            SnapshotValidation.EnumValue(backendState, nameof(backendState));
            SnapshotValidation.Identifier(backendStatusCode, nameof(backendStatusCode));
            if (adapterState == ResourceCacheAdapterState.BindingFailed && mutationsEnabled)
                throw new ArgumentException("Mutations must be disabled when resource-cache binding fails.", nameof(mutationsEnabled));
            LastProcessedUt = lastProcessedUt;
            ElapsedUt = elapsedUt;
            AdapterState = adapterState;
            AdapterStatusCode = adapterStatusCode;
            MutationsEnabled = mutationsEnabled;
            BackendState = backendState;
            BackendStatusCode = backendStatusCode;
        }

        public double LastProcessedUt { get; }
        public double ElapsedUt { get; }
        public ResourceCacheAdapterState AdapterState { get; }
        public string AdapterStatusCode { get; }
        public bool MutationsEnabled { get; }
        public SettlementBackendState BackendState { get; }
        public string BackendStatusCode { get; }
    }

    public enum TerminalLocationKind
    {
        Unknown,
        Surface,
        Orbit
    }

    public sealed class TerminalResourceSnapshot
    {
        public TerminalResourceSnapshot(
            string resourceName,
            double accessibleAmount,
            double accessibleCapacity,
            double totalAmount,
            double totalCapacity,
            bool eligible,
            string statusCode)
            : this(
                resourceName,
                accessibleAmount,
                accessibleCapacity,
                totalAmount,
                totalCapacity,
                0.0,
                eligible,
                statusCode,
                null,
                null,
                null,
                0.0,
                0.0,
                0.0,
                "inactive")
        {
        }

        public TerminalResourceSnapshot(
            string resourceName,
            double accessibleAmount,
            double accessibleCapacity,
            double totalAmount,
            double totalCapacity,
            bool eligible,
            string statusCode,
            ResourceRole? role,
            double? targetPercent,
            double offeredUnits,
            double requestedUnits,
            double matchedUnits,
            string exchangeStateCode)
            : this(
                resourceName,
                accessibleAmount,
                accessibleCapacity,
                totalAmount,
                totalCapacity,
                0.0,
                eligible,
                statusCode,
                role,
                targetPercent,
                role.HasValue ? (double?)ResourcePolicy.DefaultMarginPercent : null,
                offeredUnits,
                requestedUnits,
                matchedUnits,
                exchangeStateCode)
        {
        }

        public TerminalResourceSnapshot(
            string resourceName,
            double accessibleAmount,
            double accessibleCapacity,
            double totalAmount,
            double totalCapacity,
            bool eligible,
            string statusCode,
            ResourceRole? role,
            double? targetPercent,
            double? marginPercent,
            double offeredUnits,
            double requestedUnits,
            double matchedUnits,
            string exchangeStateCode)
            : this(
                resourceName,
                accessibleAmount,
                accessibleCapacity,
                totalAmount,
                totalCapacity,
                0.0,
                eligible,
                statusCode,
                role,
                targetPercent,
                marginPercent,
                offeredUnits,
                requestedUnits,
                matchedUnits,
                exchangeStateCode)
        {
        }

        public TerminalResourceSnapshot(
            string resourceName,
            double accessibleAmount,
            double accessibleCapacity,
            double totalAmount,
            double totalCapacity,
            double densityTonsPerUnit,
            bool eligible,
            string statusCode,
            ResourceRole? role,
            double? targetPercent,
            double? marginPercent,
            double offeredUnits,
            double requestedUnits,
            double matchedUnits,
            string exchangeStateCode)
        {
            SnapshotValidation.Identifier(resourceName, nameof(resourceName));
            SnapshotValidation.FiniteNonNegative(accessibleAmount, nameof(accessibleAmount));
            SnapshotValidation.FiniteNonNegative(accessibleCapacity, nameof(accessibleCapacity));
            SnapshotValidation.FiniteNonNegative(totalAmount, nameof(totalAmount));
            SnapshotValidation.FiniteNonNegative(totalCapacity, nameof(totalCapacity));
            SnapshotValidation.FiniteNonNegative(densityTonsPerUnit, nameof(densityTonsPerUnit));
            if (accessibleAmount > accessibleCapacity) throw new ArgumentOutOfRangeException(nameof(accessibleAmount));
            if (totalAmount > totalCapacity) throw new ArgumentOutOfRangeException(nameof(totalAmount));
            if (accessibleAmount > totalAmount) throw new ArgumentOutOfRangeException(nameof(accessibleAmount));
            if (accessibleCapacity > totalCapacity) throw new ArgumentOutOfRangeException(nameof(accessibleCapacity));
            SnapshotValidation.Identifier(statusCode, nameof(statusCode));
            SnapshotValidation.ExchangeStateCode(exchangeStateCode, nameof(exchangeStateCode));
            if (role.HasValue != targetPercent.HasValue || role.HasValue != marginPercent.HasValue)
                throw new ArgumentException("Resource role, target percent, and margin percent must be provided together.", nameof(targetPercent));
            if (role.HasValue)
            {
                SnapshotValidation.EnumValue(role.Value, nameof(role));
                SnapshotValidation.FiniteNonNegative(targetPercent.Value, nameof(targetPercent));
                if (targetPercent.Value > 1.0) throw new ArgumentOutOfRangeException(nameof(targetPercent));
                SnapshotValidation.FiniteNonNegative(marginPercent.Value, nameof(marginPercent));
                if (marginPercent.Value > 1.0) throw new ArgumentOutOfRangeException(nameof(marginPercent));
            }
            SnapshotValidation.FiniteNonNegative(offeredUnits, nameof(offeredUnits));
            SnapshotValidation.FiniteNonNegative(requestedUnits, nameof(requestedUnits));
            SnapshotValidation.FiniteNonNegative(matchedUnits, nameof(matchedUnits));
            if (!role.HasValue)
            {
                if (offeredUnits != 0.0) throw new ArgumentException("A resource without a role cannot offer units.", nameof(offeredUnits));
                if (requestedUnits != 0.0) throw new ArgumentException("A resource without a role cannot request units.", nameof(requestedUnits));
                if (matchedUnits != 0.0) throw new ArgumentException("A resource without a role cannot match units.", nameof(matchedUnits));
            }
            else if (role.Value == ResourceRole.Export)
            {
                if (requestedUnits != 0.0) throw new ArgumentException("Export resources cannot request units.", nameof(requestedUnits));
                if (matchedUnits > offeredUnits) throw new ArgumentOutOfRangeException(nameof(matchedUnits));
            }
            else if (role.Value == ResourceRole.Import)
            {
                if (offeredUnits != 0.0) throw new ArgumentException("Import resources cannot offer units.", nameof(offeredUnits));
                if (matchedUnits > requestedUnits) throw new ArgumentOutOfRangeException(nameof(matchedUnits));
            }
            ResourceName = resourceName;
            AccessibleAmount = accessibleAmount;
            AccessibleCapacity = accessibleCapacity;
            TotalAmount = totalAmount;
            TotalCapacity = totalCapacity;
            DensityTonsPerUnit = densityTonsPerUnit;
            Eligible = eligible;
            StatusCode = statusCode;
            Role = role;
            TargetPercent = targetPercent;
            MarginPercent = marginPercent;
            OfferedUnits = offeredUnits;
            RequestedUnits = requestedUnits;
            MatchedUnits = matchedUnits;
            ExchangeStateCode = exchangeStateCode;
        }

        public string ResourceName { get; }
        public double AccessibleAmount { get; }
        public double AccessibleCapacity { get; }
        public double TotalAmount { get; }
        public double TotalCapacity { get; }
        public double DensityTonsPerUnit { get; }
        public bool Eligible { get; }
        public string StatusCode { get; }
        public ResourceRole? Role { get; }
        public double? TargetPercent { get; }
        public double? MarginPercent { get; }
        public double OfferedUnits { get; }
        public double RequestedUnits { get; }
        public double MatchedUnits { get; }
        public string ExchangeStateCode { get; }
    }

    public sealed class ResourceActivitySnapshot
    {
        public ResourceActivitySnapshot(
            string resourceName,
            double importedUnits,
            double importedTons,
            double exportedUnits,
            double exportedTons,
            string curtailmentCode)
        {
            SnapshotValidation.Identifier(resourceName, nameof(resourceName));
            SnapshotValidation.FiniteNonNegative(importedUnits, nameof(importedUnits));
            SnapshotValidation.FiniteNonNegative(importedTons, nameof(importedTons));
            SnapshotValidation.FiniteNonNegative(exportedUnits, nameof(exportedUnits));
            SnapshotValidation.FiniteNonNegative(exportedTons, nameof(exportedTons));
            ResourceName = resourceName;
            ImportedUnits = importedUnits;
            ImportedTons = importedTons;
            ExportedUnits = exportedUnits;
            ExportedTons = exportedTons;
            CurtailmentCode = curtailmentCode;
        }

        public string ResourceName { get; }
        public double ImportedUnits { get; }
        public double ImportedTons { get; }
        public double ExportedUnits { get; }
        public double ExportedTons { get; }
        public string CurtailmentCode { get; }
    }

    public sealed class TerminalActivitySnapshot
    {
        public TerminalActivitySnapshot(
            double universalTime,
            double importedTons,
            double exportedTons,
            double electricChargeUsed,
            string curtailmentCode)
            : this(
                universalTime,
                0.0,
                importedTons,
                exportedTons,
                electricChargeUsed,
                curtailmentCode,
                new List<ResourceActivitySnapshot>().AsReadOnly())
        {
        }

        public TerminalActivitySnapshot(
            double universalTime,
            double importedTons,
            double exportedTons,
            double electricChargeUsed,
            string curtailmentCode,
            IReadOnlyList<ResourceActivitySnapshot> resources)
            : this(
                universalTime,
                0.0,
                importedTons,
                exportedTons,
                electricChargeUsed,
                curtailmentCode,
                resources)
        {
        }

        public TerminalActivitySnapshot(
            double universalTime,
            double elapsedUniversalTime,
            double importedTons,
            double exportedTons,
            double electricChargeUsed,
            string curtailmentCode)
            : this(
                universalTime,
                elapsedUniversalTime,
                importedTons,
                exportedTons,
                electricChargeUsed,
                curtailmentCode,
                new List<ResourceActivitySnapshot>().AsReadOnly())
        {
        }

        public TerminalActivitySnapshot(
            double universalTime,
            double elapsedUniversalTime,
            double importedTons,
            double exportedTons,
            double electricChargeUsed,
            string curtailmentCode,
            IReadOnlyList<ResourceActivitySnapshot> resources)
        {
            SnapshotValidation.FiniteNonNegative(universalTime, nameof(universalTime));
            SnapshotValidation.FiniteNonNegative(elapsedUniversalTime, nameof(elapsedUniversalTime));
            SnapshotValidation.FiniteNonNegative(importedTons, nameof(importedTons));
            SnapshotValidation.FiniteNonNegative(exportedTons, nameof(exportedTons));
            SnapshotValidation.FiniteNonNegative(electricChargeUsed, nameof(electricChargeUsed));
            SnapshotValidation.Members(resources, nameof(resources));
            if (resources.Count > 0)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                double detailImportedTons = 0.0;
                double detailExportedTons = 0.0;
                for (int i = 0; i < resources.Count; i++)
                {
                    if (!names.Add(resources[i].ResourceName))
                        throw new ArgumentException("Resource activity entries must be unique.", nameof(resources));
                    detailImportedTons += resources[i].ImportedTons;
                    detailExportedTons += resources[i].ExportedTons;
                }

                SnapshotValidation.FiniteNonNegative(detailImportedTons, nameof(resources));
                SnapshotValidation.FiniteNonNegative(detailExportedTons, nameof(resources));
                if (!SnapshotValidation.NearlyEqual(importedTons, detailImportedTons)
                    || !SnapshotValidation.NearlyEqual(exportedTons, detailExportedTons))
                    throw new ArgumentException("Activity totals must equal the per-resource totals.", nameof(resources));
            }
            UniversalTime = universalTime;
            ElapsedUniversalTime = elapsedUniversalTime;
            ImportedTons = importedTons;
            ExportedTons = exportedTons;
            ElectricChargeUsed = electricChargeUsed;
            CurtailmentCode = curtailmentCode;
            Resources = new List<ResourceActivitySnapshot>(resources).AsReadOnly();
        }

        public double UniversalTime { get; }
        public double ElapsedUniversalTime { get; }
        public double ImportedTons { get; }
        public double ExportedTons { get; }
        public double ElectricChargeUsed { get; }
        public string CurtailmentCode { get; }
        public IReadOnlyList<ResourceActivitySnapshot> Resources { get; }
    }

    public sealed class TerminalSnapshot
    {
        public TerminalSnapshot(
            TerminalHandle handle,
            string bodyName,
            string vesselName,
            bool automationEnabled,
            string statusCode,
            double throughputTonsPerDay,
            TerminalLocationKind location,
            string situationCode,
            IReadOnlyList<TerminalResourceSnapshot> resources,
            TerminalActivitySnapshot lastActivity)
        {
            SnapshotValidation.Identifier(bodyName, nameof(bodyName));
            SnapshotValidation.Identifier(vesselName, nameof(vesselName));
            SnapshotValidation.Identifier(statusCode, nameof(statusCode));
            SnapshotValidation.FiniteNonNegative(throughputTonsPerDay, nameof(throughputTonsPerDay));
            SnapshotValidation.EnumValue(location, nameof(location));
            if (location != TerminalLocationKind.Unknown) SnapshotValidation.Identifier(situationCode, nameof(situationCode));
            SnapshotValidation.Members(resources, nameof(resources));
            Handle = handle;
            BodyName = bodyName;
            VesselName = vesselName;
            AutomationEnabled = automationEnabled;
            StatusCode = statusCode;
            ThroughputTonsPerDay = throughputTonsPerDay;
            Location = location;
            SituationCode = situationCode;
            Resources = new List<TerminalResourceSnapshot>(resources).AsReadOnly();
            LastActivity = lastActivity;
        }

        public TerminalHandle Handle { get; }
        public string BodyName { get; }
        public string VesselName { get; }
        public bool AutomationEnabled { get; }
        public string StatusCode { get; }
        public double ThroughputTonsPerDay { get; }
        public TerminalLocationKind Location { get; }
        public string SituationCode { get; }
        public IReadOnlyList<TerminalResourceSnapshot> Resources { get; }
        public TerminalActivitySnapshot LastActivity { get; }
    }

    internal static class SnapshotValidation
    {
        public static void Identifier(string value, string parameterName)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Value is required.", parameterName);
        }

        public static void FiniteNonNegative(double value, string parameterName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
                throw new ArgumentOutOfRangeException(parameterName);
        }

        public static void EnumValue<T>(T value, string parameterName) where T : struct
        {
            if (!Enum.IsDefined(typeof(T), value)) throw new ArgumentOutOfRangeException(parameterName);
        }

        public static void ExchangeStateCode(string value, string parameterName)
        {
            Identifier(value, parameterName);
            switch (value)
            {
                case "inactive":
                case "fulfilled":
                case "offering":
                case "requesting":
                case "unfulfilled-offer":
                case "unfulfilled-request":
                case "insufficient-electric-charge":
                case "checkpoint-capture-failed":
                case "exporter-resource-removal-failed":
                case "exporter-electric-charge-removal-failed":
                case "importer-resource-addition-failed":
                case "importer-electric-charge-removal-failed":
                case "blocked":
                case "ineligible-resource":
                    return;
                default:
                    throw new ArgumentException("Unknown exchange state code.", parameterName);
            }
        }

        public static void Members<T>(IReadOnlyList<T> values, string parameterName) where T : class
        {
            if (values == null) throw new ArgumentNullException(parameterName);
            for (int i = 0; i < values.Count; i++)
                if (values[i] == null) throw new ArgumentException("Collection members cannot be null.", parameterName);
        }

        public static bool NearlyEqual(double left, double right)
        {
            double scale = Math.Max(1.0, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) <= 1e-9 * scale;
        }
    }
}
