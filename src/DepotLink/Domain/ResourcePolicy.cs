using System;

namespace DepotLink.Domain
{
    public enum ResourceRole
    {
        Import,
        Export
    }

    public sealed class ResourcePolicy
    {
        public const double ImportDefaultTargetPercent = 1.0;
        public const double ExportDefaultTargetPercent = 0.0;
        public const double DefaultMarginPercent = 0.05;

        private ResourcePolicy(string resourceName, ResourceRole role, double targetPercent, double marginPercent)
        {
            ResourceName = resourceName;
            Role = role;
            TargetPercent = targetPercent;
            MarginPercent = marginPercent;
        }

        public string ResourceName { get; }
        public ResourceRole Role { get; }
        public double TargetPercent { get; }
        public double MarginPercent { get; }

        public static double DefaultTargetPercent(ResourceRole role)
        {
            switch (role)
            {
                case ResourceRole.Import:
                    return ImportDefaultTargetPercent;
                case ResourceRole.Export:
                    return ExportDefaultTargetPercent;
                default:
                    throw new ArgumentOutOfRangeException(nameof(role));
            }
        }

        public static bool TryCreate(
            string resourceName,
            ResourceRole role,
            double targetPercent,
            out ResourcePolicy policy,
            out string error)
        {
            return TryCreate(resourceName, role, targetPercent, DefaultMarginPercent, out policy, out error);
        }

        public static bool TryCreate(
            string resourceName,
            ResourceRole role,
            double targetPercent,
            double marginPercent,
            out ResourcePolicy policy,
            out string error)
        {
            policy = null;
            error = null;

            if (string.IsNullOrWhiteSpace(resourceName)) error = "resource-name-required";
            else if (!Enum.IsDefined(typeof(ResourceRole), role)) error = "invalid-resource-role";
            else if (double.IsNaN(targetPercent) || double.IsInfinity(targetPercent)) error = "invalid-target-percent";
            else if (targetPercent < 0.0 || targetPercent > 1.0) error = "target-percent-out-of-range";
            else if (double.IsNaN(marginPercent) || double.IsInfinity(marginPercent)) error = "invalid-margin-percent";
            else if (marginPercent < 0.0 || marginPercent > 1.0) error = "margin-percent-out-of-range";

            if (error != null) return false;

            policy = new ResourcePolicy(resourceName, role, targetPercent, marginPercent);
            return true;
        }

        public static bool TryCreate(
            string resourceName,
            ResourceRole role,
            out ResourcePolicy policy,
            out string error)
        {
            if (!Enum.IsDefined(typeof(ResourceRole), role))
            {
                policy = null;
                error = "invalid-resource-role";
                return false;
            }

            return TryCreate(resourceName, role, DefaultTargetPercent(role), DefaultMarginPercent, out policy, out error);
        }

        public static ResourcePolicy Create(string resourceName, ResourceRole role, double targetPercent)
        {
            return Create(resourceName, role, targetPercent, DefaultMarginPercent);
        }

        public static ResourcePolicy Create(string resourceName, ResourceRole role, double targetPercent, double marginPercent)
        {
            ResourcePolicy policy;
            string error;
            if (!TryCreate(resourceName, role, targetPercent, marginPercent, out policy, out error))
                throw new ArgumentException("Invalid resource policy: " + error + ".");
            return policy;
        }

        public static ResourcePolicy CreateDefault(string resourceName, ResourceRole role)
        {
            return Create(resourceName, role, DefaultTargetPercent(role));
        }
    }
}
