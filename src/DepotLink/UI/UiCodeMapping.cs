using System;
using DepotLink.Api;
using DepotLink.Transactions;
using KSP.Localization;

namespace DepotLink.UI
{
    public static class UiCodeMapping
    {
        public static string BodyDisplayName(string displayName)
        {
            return string.IsNullOrEmpty(displayName) ? string.Empty : displayName.LocalizeRemoveGender();
        }

        public static string TerminalStatusTag(string code)
        {
            if (Is(code, "ok")) return "#LOC_DepotLink_UI_StatusOk";
            if (Is(code, "active") || Is(code, "transferring")) return "#LOC_DepotLink_UI_StatusActive";
            if (Is(code, "shortage")) return "#LOC_DepotLink_UI_StatusShortage";
            if (Is(code, ExchangeStateCodes.Blocked)) return "#LOC_DepotLink_UI_StatusBlocked";
            if (Is(code, "stale")) return "#LOC_DepotLink_UI_StatusStale";
            if (Is(code, "disabled")) return "#LOC_DepotLink_Core_Disabled";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.Eligible))) return "#LOC_DepotLink_UI_StatusOk";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.TerminalDisabled))) return "#LOC_DepotLink_Core_Disabled";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.DuplicateTerminalHandle))) return "#LOC_DepotLink_UI_EligibilityDuplicateHandle";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.InvalidVesselType))) return "#LOC_DepotLink_UI_EligibilityInvalidVessel";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.InvalidSituation))) return "#LOC_DepotLink_UI_EligibilityInvalidSituation";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.UnstableOrbit))) return "#LOC_DepotLink_UI_EligibilityUnstableOrbit";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.BodyDisabled))) return "#LOC_DepotLink_UI_EligibilityBodyDisabled";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.InvalidPolicy))) return "#LOC_DepotLink_UI_EligibilityInvalidPolicy";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.InvalidThroughput))) return "#LOC_DepotLink_UI_EligibilityInvalidThroughput";
            if (Is(code, TransactionCode.Eligibility(EligibilityCode.MissingResourcePort))) return "#LOC_DepotLink_UI_EligibilityMissingResources";
            return "#LOC_DepotLink_UI_TerminalStatusUnknown";
        }

        public static string ResourceStatusTag(string code)
        {
            if (Is(code, "ok") || Is(code, "ready") || Is(code, "eligible")) return "#LOC_DepotLink_UI_StatusOk";
            if (Is(code, "locked") || Is(code, "locked-tanks")) return "#LOC_DepotLink_UI_ResourceStatusLocked";
            if (Is(code, "disabled")) return "#LOC_DepotLink_Core_Disabled";
            if (Is(code, "definition-missing")) return "#LOC_DepotLink_UI_ResourceStatusDefinitionMissing";
            if (Is(code, "invalid-density")) return "#LOC_DepotLink_UI_ResourceStatusInvalidDensity";
            if (Is(code, "transfer-disabled")) return "#LOC_DepotLink_UI_ResourceStatusTransferDisabled";
            if (Is(code, "blacklisted")) return "#LOC_DepotLink_UI_ResourceStatusBlacklisted";
            if (Is(code, "invalid-inventory")) return "#LOC_DepotLink_UI_ResourceStatusInvalidInventory";
            if (Is(code, "no-capacity")) return "#LOC_DepotLink_UI_ResourceStatusNoCapacity";
            if (Is(code, "unsupported")) return "#LOC_DepotLink_UI_ResourceStatusUnsupported";
            if (Is(code, "stale") || Is(code, "unavailable") || Is(code, "ineligible")) return "#LOC_DepotLink_UI_ResourceStatusUnavailable";
            return "#LOC_DepotLink_UI_ResourceStatusUnknown";
        }

        public static string ExchangeStateTag(string code)
        {
            if (Is(code, ExchangeStateCodes.Inactive)) return "#LOC_DepotLink_UI_ExchangeInactive";
            if (Is(code, ExchangeStateCodes.Fulfilled)) return "#LOC_DepotLink_UI_ExchangeFulfilled";
            if (Is(code, ExchangeStateCodes.Offering)) return "#LOC_DepotLink_UI_ExchangeOffering";
            if (Is(code, ExchangeStateCodes.Requesting)) return "#LOC_DepotLink_UI_ExchangeRequesting";
            if (Is(code, ExchangeStateCodes.UnfulfilledOffer)) return "#LOC_DepotLink_UI_ExchangeUnfulfilledOffer";
            if (Is(code, ExchangeStateCodes.UnfulfilledRequest)) return "#LOC_DepotLink_UI_ExchangeUnfulfilledRequest";
            if (Is(code, ExchangeStateCodes.InsufficientElectricCharge)) return "#LOC_DepotLink_UI_ExchangeInsufficientElectricCharge";
            if (Is(code, ExchangeStateCodes.CheckpointCaptureFailed)) return "#LOC_DepotLink_UI_ExchangeCheckpointFailed";
            if (Is(code, ExchangeStateCodes.ExporterResourceRemovalFailed)) return "#LOC_DepotLink_UI_ExchangeExporterResourceChanged";
            if (Is(code, ExchangeStateCodes.ExporterElectricChargeRemovalFailed)) return "#LOC_DepotLink_UI_ExchangeExporterElectricChargeChanged";
            if (Is(code, ExchangeStateCodes.ImporterResourceAdditionFailed)) return "#LOC_DepotLink_UI_ExchangeImporterStorageChanged";
            if (Is(code, ExchangeStateCodes.ImporterElectricChargeRemovalFailed)) return "#LOC_DepotLink_UI_ExchangeImporterElectricChargeChanged";
            if (Is(code, ExchangeStateCodes.Blocked)) return "#LOC_DepotLink_UI_ExchangeBlocked";
            if (Is(code, ExchangeStateCodes.IneligibleResource)) return "#LOC_DepotLink_UI_ExchangeIneligible";
            return "#LOC_DepotLink_UI_ExchangeUnknown";
        }

        public static string SituationTag(string code)
        {
            if (string.IsNullOrEmpty(code)) return "#LOC_DepotLink_UI_SituationUnavailable";
            if (Is(code, "landed")) return "#LOC_DepotLink_UI_SituationLanded";
            if (Is(code, "splashed")) return "#LOC_DepotLink_UI_SituationSplashed";
            if (Is(code, "prelaunch")) return "#LOC_DepotLink_UI_SituationPrelaunch";
            if (Is(code, "orbiting")) return "#LOC_DepotLink_UI_SituationOrbiting";
            if (Is(code, "suborbital")) return "#LOC_DepotLink_UI_SituationSuborbital";
            if (Is(code, "escaping")) return "#LOC_DepotLink_UI_SituationEscaping";
            if (Is(code, "flying")) return "#LOC_DepotLink_UI_SituationFlying";
            return "#LOC_DepotLink_UI_SituationUnknown";
        }

        public static string RuntimeStatusTag(ResourceCacheAdapterState adapterState, string code)
        {
            if (Is(code, "ready")) return "#LOC_DepotLink_UI_RuntimeReady";
            if (Is(code, "not-present")) return "#LOC_DepotLink_UI_RuntimeNotPresent";
            if (Is(code, "binding-failed") || Is(code, "resource-cache-binding-failed")) return "#LOC_DepotLink_UI_RuntimeFailed";
            if (Is(code, "runtime-error")) return "#LOC_DepotLink_UI_RuntimeError";
            if (Is(code, "resource-cache-purge-failed")) return "#LOC_DepotLink_UI_RuntimeCachePurgeFailed";
            if (Is(code, "rollback-failed")) return "#LOC_DepotLink_UI_RuntimeRollbackFailed";
            if (Is(code, "invalid-universal-time")) return "#LOC_DepotLink_UI_RuntimeInvalidTime";
            if (Is(code, "discovery-unavailable")) return "#LOC_DepotLink_UI_RuntimeDiscoveryUnavailable";
            if (Is(code, "scenario-unavailable") || Is(code, "service-unavailable")) return "#LOC_DepotLink_UI_RuntimeScenarioUnavailable";
            if (Is(code, "runtime-initializing")) return "#LOC_DepotLink_UI_RuntimeInitializing";
            if (Is(code, "exchange-read-only") || Is(code, "unsupported-exchange-state")) return "#LOC_DepotLink_UI_RuntimeReadOnly";
            if (adapterState == ResourceCacheAdapterState.BindingFailed) return "#LOC_DepotLink_UI_RuntimeFailed";
            return "#LOC_DepotLink_UI_RuntimeUnavailable";
        }

        private static bool Is(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
