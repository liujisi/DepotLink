using System;

namespace DepotLink.Transactions
{
    public static class TransactionCode
    {
        public static string Eligibility(EligibilityCode code)
        {
            switch (code)
            {
                case EligibilityCode.Eligible: return "eligible";
                case EligibilityCode.TerminalDisabled: return "terminal-disabled";
                case EligibilityCode.DuplicateTerminalHandle: return "duplicate-terminal-handle";
                case EligibilityCode.InvalidVesselType: return "invalid-vessel-type";
                case EligibilityCode.InvalidSituation: return "invalid-situation";
                case EligibilityCode.UnstableOrbit: return "unstable-orbit";
                case EligibilityCode.BodyDisabled: return "body-disabled";
                case EligibilityCode.InvalidPolicy: return "invalid-policy";
                case EligibilityCode.InvalidThroughput: return "invalid-throughput";
                case EligibilityCode.MissingResourcePort: return "missing-resource-port";
                default: throw new ArgumentOutOfRangeException(nameof(code));
            }
        }

    }
}
