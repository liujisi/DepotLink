using System;
using System.Collections.Generic;
using System.Globalization;
using DepotLink.Domain;

namespace DepotLink.Persistence
{
    public static class ResourcePolicySerializer
    {
        public const int CurrentVersion = 2;

        public static bool IsCanonical(ConfigNode owner)
        {
            if (owner == null) return false;
            ConfigNode[] nodes = owner.GetNodes("POLICY");
            if (nodes.Length != Load(owner).Count) return false;

            foreach (ConfigNode node in nodes)
            {
                if (node.GetValues("resource").Length != 1
                    || node.GetValues("role").Length != 1
                    || node.GetValues("targetPercent").Length != 1
                    || node.GetValues("marginPercent").Length > 1
                    || node.GetValues("mode").Length != 0
                    || node.GetValues("thresholdKind").Length != 0
                    || node.GetValues("target").Length != 0
                    || node.GetValues("deadband").Length != 0
                    || node.GetValues("priority").Length != 0)
                    return false;
            }

            return true;
        }

        public static Dictionary<string, ResourcePolicy> Load(ConfigNode owner, Action<string> warning = null)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            var policies = new Dictionary<string, ResourcePolicy>(StringComparer.Ordinal);

            foreach (ConfigNode node in owner.GetNodes("POLICY"))
            {
                string resourceName = node.GetValue("resource");
                ResourceRole role = ResourceRole.Import;
                double targetPercent = 0.0;
                double marginPercent = ResourcePolicy.DefaultMarginPercent;
                string[] resourceValues = node.GetValues("resource");
                string[] roleValues = node.GetValues("role");
                string[] targetValues = node.GetValues("targetPercent");
                string[] marginValues = node.GetValues("marginPercent");
                bool parsed = resourceValues.Length == 1
                    && roleValues.Length == 1
                    && targetValues.Length == 1
                    && Enum.TryParse(roleValues[0], false, out role)
                    && double.TryParse(targetValues[0], NumberStyles.Float, CultureInfo.InvariantCulture, out targetPercent);
                if (node.GetValues("mode").Length != 0
                    || node.GetValues("thresholdKind").Length != 0
                    || node.GetValues("target").Length != 0
                    || node.GetValues("deadband").Length != 0
                    || node.GetValues("priority").Length != 0)
                    parsed = false;
                if (marginValues.Length > 1)
                    parsed = false;
                else if (marginValues.Length == 1)
                    parsed = parsed && double.TryParse(marginValues[0], NumberStyles.Float, CultureInfo.InvariantCulture, out marginPercent);

                ResourcePolicy policy;
                string error;
                if (!parsed || !ResourcePolicy.TryCreate(resourceName, role, targetPercent, marginPercent, out policy, out error))
                {
                    warning?.Invoke("Ignored invalid resource policy for " + (resourceName ?? "<missing>") + ".");
                    continue;
                }

                if (policies.ContainsKey(resourceName))
                    warning?.Invoke("Duplicate resource policy for " + resourceName + "; last valid value wins.");
                policies[resourceName] = policy;
            }

            return policies;
        }

        public static void Save(ConfigNode owner, IEnumerable<ResourcePolicy> policies)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (policies == null) throw new ArgumentNullException(nameof(policies));

            owner.RemoveNodes("POLICY");
            var sorted = new List<ResourcePolicy>(policies);
            for (int i = 0; i < sorted.Count; i++)
                if (sorted[i] == null) throw new ArgumentException("Policy collection members cannot be null.", nameof(policies));
            sorted.Sort((left, right) => string.CompareOrdinal(left.ResourceName, right.ResourceName));

            foreach (ResourcePolicy policy in sorted)
            {
                ConfigNode node = owner.AddNode("POLICY");
                node.AddValue("resource", policy.ResourceName);
                node.AddValue("role", policy.Role.ToString());
                node.AddValue("targetPercent", policy.TargetPercent.ToString("R", CultureInfo.InvariantCulture));
                node.AddValue("marginPercent", policy.MarginPercent.ToString("R", CultureInfo.InvariantCulture));
            }
        }
    }
}
