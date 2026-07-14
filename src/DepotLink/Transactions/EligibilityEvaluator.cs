using DepotLink.Resources;

namespace DepotLink.Transactions
{
    public static class EligibilityEvaluator
    {
        public static EligibilityResult Evaluate(ExchangeTerminalTickInput terminal)
        {
            if (terminal == null || terminal.ResourcePort == null) return EligibilityResult.Blocked(EligibilityCode.MissingResourcePort);
            if (!terminal.TerminalEnabled) return EligibilityResult.Blocked(EligibilityCode.TerminalDisabled);
            if (IsInvalidType(terminal.VesselType)) return EligibilityResult.Blocked(EligibilityCode.InvalidVesselType);
            if (!terminal.BodyEnabled || string.IsNullOrWhiteSpace(terminal.BodyName)) return EligibilityResult.Blocked(EligibilityCode.BodyDisabled);
            if (!terminal.PoliciesValid) return EligibilityResult.Blocked(EligibilityCode.InvalidPolicy);
            if (!IsFinite(terminal.ThroughputTonsPerDay) || terminal.ThroughputTonsPerDay <= 0.0)
                return EligibilityResult.Blocked(EligibilityCode.InvalidThroughput);

            if (terminal.Situation == NormalizedSituation.Landed || terminal.Situation == NormalizedSituation.Splashed)
                return EligibilityResult.Success();
            if (terminal.Situation != NormalizedSituation.Orbiting)
                return EligibilityResult.Blocked(EligibilityCode.InvalidSituation);
            if (!IsFinite(terminal.PeriapsisAltitude)
                || !IsFinite(terminal.MinimumSafeOrbitAltitude)
                || terminal.PeriapsisAltitude < terminal.MinimumSafeOrbitAltitude)
                return EligibilityResult.Blocked(EligibilityCode.UnstableOrbit);
            return EligibilityResult.Success();
        }

        public static bool IsResourceEligible(ResourceDefinition definition, ResourceInventory inventory)
        {
            return definition != null && definition.IsTransferEligible && inventory != null && inventory.IsValid && inventory.Capacity > 0.0;
        }

        private static bool IsInvalidType(NormalizedVesselType type)
        {
            return !System.Enum.IsDefined(typeof(NormalizedVesselType), type)
                || type == NormalizedVesselType.Eva
                || type == NormalizedVesselType.Debris
                || type == NormalizedVesselType.Flag
                || type == NormalizedVesselType.Asteroid
                || type == NormalizedVesselType.Unknown
                || type == NormalizedVesselType.SpaceObject;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
