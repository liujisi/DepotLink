using System;

namespace DepotLink.Transactions
{
    public enum NormalizedVesselType
    {
        Ship,
        Station,
        Lander,
        Probe,
        Rover,
        Base,
        Plane,
        Relay,
        Eva,
        Debris,
        Flag,
        Asteroid,
        Unknown,
        SpaceObject
    }

    public enum NormalizedSituation
    {
        Prelaunch,
        Landed,
        Splashed,
        Flying,
        Suborbital,
        Orbiting,
        Escaping
    }

    public enum EligibilityCode
    {
        Eligible,
        TerminalDisabled,
        DuplicateTerminalHandle,
        InvalidVesselType,
        InvalidSituation,
        UnstableOrbit,
        BodyDisabled,
        InvalidPolicy,
        InvalidThroughput,
        MissingResourcePort
    }

    public sealed class EligibilityResult
    {
        private EligibilityResult(bool eligible, EligibilityCode code)
        {
            Eligible = eligible;
            Code = code;
        }

        public bool Eligible { get; }
        public EligibilityCode Code { get; }
        public static EligibilityResult Success() => new EligibilityResult(true, EligibilityCode.Eligible);
        public static EligibilityResult Blocked(EligibilityCode code) => new EligibilityResult(false, code);
    }
}
