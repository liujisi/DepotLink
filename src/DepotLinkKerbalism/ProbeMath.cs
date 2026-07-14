using System;
using System.Collections.Generic;

namespace DepotLinkKerbalism
{
    /// <summary>
    /// Pure, dependency-free arithmetic used by the EC rate probe.
    /// </summary>
    public static class ProbeMath
    {
        public const double KerbinDaySeconds = 21600.0;
        public const double LeftTolerance = 1.0e-7;

        public struct TerminalRateMember
        {
            public TerminalRateMember(uint partId, double throughputTonsPerDay, double electricChargePerTon)
            {
                PartId = partId;
                ThroughputTonsPerDay = throughputTonsPerDay;
                ElectricChargePerTon = electricChargePerTon;
            }

            public uint PartId { get; private set; }
            public double ThroughputTonsPerDay { get; private set; }
            public double ElectricChargePerTon { get; private set; }
        }

        public static bool TryValidateReceiptDefinition(
            string expectedName,
            string resolvedName,
            double density,
            bool isVisible,
            IEnumerable<string> loadedNames,
            out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(expectedName))
            {
                error = "receipt-name-invalid";
                return false;
            }

            int exactCount = 0;
            string collision = null;
            int expectedHash = expectedName.GetHashCode();
            if (loadedNames != null)
            {
                foreach (string name in loadedNames)
                {
                    if (string.Equals(name, expectedName, StringComparison.Ordinal))
                    {
                        exactCount++;
                        continue;
                    }
                    if (name != null && name.GetHashCode() == expectedHash && collision == null)
                        collision = name;
                }
            }

            if (exactCount != 1 || !string.Equals(resolvedName, expectedName, StringComparison.Ordinal))
            {
                error = "receipt-definition-missing-or-duplicate";
                return false;
            }
            if (double.IsNaN(density) || double.IsInfinity(density) || density != 0.0)
            {
                error = "receipt-density-not-zero";
                return false;
            }
            if (isVisible)
            {
                error = "receipt-visible";
                return false;
            }
            if (collision != null)
            {
                error = "receipt-hash-collision:" + collision;
                return false;
            }
            return true;
        }

        public static bool TryComputeTerminalRate(
            IEnumerable<TerminalRateMember> members,
            out double aggregateThroughputTonsPerDay,
            out double representativeElectricChargePerTon,
            out uint representativePartId,
            out int memberCount,
            out double electricChargePerSecond,
            out string error)
        {
            aggregateThroughputTonsPerDay = 0.0;
            representativeElectricChargePerTon = 0.0;
            representativePartId = 0;
            memberCount = 0;
            electricChargePerSecond = 0.0;
            error = null;
            if (members == null)
            {
                error = "terminals-missing";
                return false;
            }

            var ordered = new List<TerminalRateMember>();
            foreach (TerminalRateMember member in members) ordered.Add(member);
            if (ordered.Count == 0)
            {
                error = "terminals-missing";
                return false;
            }
            ordered.Sort((left, right) => left.PartId.CompareTo(right.PartId));

            uint previousPartId = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                TerminalRateMember member = ordered[i];
                if (member.PartId == 0)
                {
                    error = "terminal-part-id-invalid";
                    return false;
                }
                if (i > 0 && member.PartId == previousPartId)
                {
                    error = "terminal-part-id-duplicate";
                    return false;
                }
                if (!IsFiniteNonNegative(member.ThroughputTonsPerDay))
                {
                    error = "throughput-invalid";
                    return false;
                }
                if (!IsFiniteNonNegative(member.ElectricChargePerTon))
                {
                    error = "electric-charge-per-ton-invalid";
                    return false;
                }

                aggregateThroughputTonsPerDay += member.ThroughputTonsPerDay;
                if (!IsFiniteNonNegative(aggregateThroughputTonsPerDay))
                {
                    error = "throughput-overflow";
                    return false;
                }
                previousPartId = member.PartId;
            }

            representativePartId = ordered[0].PartId;
            representativeElectricChargePerTon = ordered[0].ElectricChargePerTon;
            double numerator = aggregateThroughputTonsPerDay * representativeElectricChargePerTon;
            if (!IsFiniteNonNegative(numerator))
            {
                error = "rate-overflow";
                return false;
            }
            electricChargePerSecond = numerator / KerbinDaySeconds;
            if (!IsFinitePositive(electricChargePerSecond))
            {
                error = "rate-nonpositive";
                return false;
            }
            memberCount = ordered.Count;
            return true;
        }

        public static bool TryComputeRateDemand(
            double aggregateThroughputTonsPerDay,
            double representativeElectricChargePerTon,
            double elapsedSeconds,
            out double electricChargePerSecond,
            out double requested)
        {
            electricChargePerSecond = 0.0;
            requested = 0.0;
            if (!IsFiniteNonNegative(aggregateThroughputTonsPerDay)
                || !IsFiniteNonNegative(representativeElectricChargePerTon)
                || !IsFiniteNonNegative(elapsedSeconds))
                return false;

            double numerator = aggregateThroughputTonsPerDay * representativeElectricChargePerTon;
            if (!IsFiniteNonNegative(numerator)) return false;
            electricChargePerSecond = numerator / KerbinDaySeconds;
            if (!IsFinitePositive(electricChargePerSecond)) return false;
            if (elapsedSeconds == 0.0) return true;

            double demandNumerator = numerator * elapsedSeconds;
            if (!IsFiniteNonNegative(demandNumerator)) return false;
            requested = demandNumerator / KerbinDaySeconds;
            return IsFinitePositive(requested);
        }

        public static bool TryResolveFulfillment(
            double requested,
            double rawLeft,
            out double fulfilled,
            out double normalizedLeft,
            out string error)
        {
            fulfilled = 0.0;
            normalizedLeft = rawLeft;
            error = null;
            if (!IsFiniteNonNegative(requested))
            {
                error = "requested-nonfinite-or-negative";
                return false;
            }
            if (!IsFinite(rawLeft) || rawLeft < -LeftTolerance || rawLeft > 1.0 + LeftTolerance)
            {
                error = "left-out-of-range";
                return false;
            }

            normalizedLeft = ClampTinyResidual(rawLeft, 0.0, 1.0);
            fulfilled = requested * (1.0 - normalizedLeft);
            if (!IsFinite(fulfilled) || fulfilled < -ToleranceFor(requested) || fulfilled > requested + ToleranceFor(requested))
            {
                error = "fulfilled-out-of-range";
                fulfilled = 0.0;
                return false;
            }

            if (Math.Abs(fulfilled) <= ToleranceFor(requested)) fulfilled = 0.0;
            if (Math.Abs(fulfilled - requested) <= ToleranceFor(requested)) fulfilled = requested;
            return true;
        }

        private static double ClampTinyResidual(double value, double lower, double upper)
        {
            if (value < lower) return lower;
            if (value > upper) return upper;
            return value;
        }

        private static double ToleranceFor(double requested)
        {
            return LeftTolerance * Math.Max(1.0, Math.Abs(requested));
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return IsFinite(value) && value >= 0.0;
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0.0;
        }
    }
}
