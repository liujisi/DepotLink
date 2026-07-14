using System;

namespace DepotLink.Api
{
    /// <summary>
    /// Canonical terminal-resource exchange state codes and their shared categories.
    /// </summary>
    public static class ExchangeStateCodes
    {
        public const string Inactive = "inactive";
        public const string Fulfilled = "fulfilled";
        public const string Offering = "offering";
        public const string Requesting = "requesting";
        public const string UnfulfilledOffer = "unfulfilled-offer";
        public const string UnfulfilledRequest = "unfulfilled-request";
        public const string InsufficientElectricCharge = "insufficient-electric-charge";
        public const string CheckpointCaptureFailed = "checkpoint-capture-failed";
        public const string ExporterResourceRemovalFailed = "exporter-resource-removal-failed";
        public const string ExporterElectricChargeRemovalFailed = "exporter-electric-charge-removal-failed";
        public const string ImporterResourceAdditionFailed = "importer-resource-addition-failed";
        public const string ImporterElectricChargeRemovalFailed = "importer-electric-charge-removal-failed";
        public const string Blocked = "blocked";
        public const string IneligibleResource = "ineligible-resource";

        /// <summary>
        /// Returns true only for the exact, case-sensitive public state vocabulary.
        /// </summary>
        public static bool IsDefined(string code)
        {
            switch (code)
            {
                case Inactive:
                case Fulfilled:
                case Offering:
                case Requesting:
                case UnfulfilledOffer:
                case UnfulfilledRequest:
                case InsufficientElectricCharge:
                case CheckpointCaptureFailed:
                case ExporterResourceRemovalFailed:
                case ExporterElectricChargeRemovalFailed:
                case ImporterResourceAdditionFailed:
                case ImporterElectricChargeRemovalFailed:
                case Blocked:
                case IneligibleResource:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsSpecificWait(string code)
        {
            return IsIgnoreCase(code, InsufficientElectricCharge)
                || IsIgnoreCase(code, CheckpointCaptureFailed)
                || IsIgnoreCase(code, ExporterResourceRemovalFailed)
                || IsIgnoreCase(code, ExporterElectricChargeRemovalFailed)
                || IsIgnoreCase(code, ImporterResourceAdditionFailed)
                || IsIgnoreCase(code, ImporterElectricChargeRemovalFailed);
        }

        public static bool IsPendingMarketState(string code)
        {
            return IsIgnoreCase(code, UnfulfilledOffer)
                || IsIgnoreCase(code, UnfulfilledRequest)
                || IsSpecificWait(code);
        }

        public static bool IsFulfilled(string code)
        {
            return IsIgnoreCase(code, Fulfilled);
        }

        public static bool IsBlocked(string code)
        {
            return IsIgnoreCase(code, Blocked);
        }

        public static bool IsIneligibleResource(string code)
        {
            return IsIgnoreCase(code, IneligibleResource);
        }

        public static bool IsElectricChargeLimited(string code)
        {
            return IsIgnoreCase(code, InsufficientElectricCharge);
        }

        private static bool IsIgnoreCase(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
