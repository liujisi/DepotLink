using System;
using System.Collections.Generic;
using DepotLink.Domain;
using DepotLink.Infrastructure;
using DepotLink.Persistence;
using DepotLink.UI;

namespace DepotLink.Modules
{
    public sealed class ModuleDepotLinkTerminal : PartModule
    {
        private readonly Dictionary<string, ResourcePolicy> policies =
            new Dictionary<string, ResourcePolicy>(System.StringComparer.Ordinal);

        [KSPField]
        public double throughputTonsPerDay = 25.0;

        [KSPField]
        public double electricChargePerTon = 0.0;

        public IReadOnlyList<ResourcePolicy> Policies
        {
            get
            {
                var result = new List<ResourcePolicy>(policies.Values);
                result.Sort((left, right) => string.CompareOrdinal(left.ResourceName, right.ResourceName));
                return result.AsReadOnly();
            }
        }

        public bool PoliciesValid { get; private set; } = true;

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            LoadPolicies(node, DepotLinkLog.Warning);
        }

        internal void LoadPolicies(ConfigNode node, Action<string> warning = null)
        {
            policies.Clear();
            PoliciesValid = ResourcePolicySerializer.IsCanonical(node);
            foreach (KeyValuePair<string, ResourcePolicy> entry in ResourcePolicySerializer.Load(node, warning))
                policies.Add(entry.Key, entry.Value);
        }

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            ResourcePolicySerializer.Save(node, policies.Values);
        }

        public bool TrySetResourcePolicy(
            string resourceName,
            ResourceRole role,
            double targetPercent,
            out string error)
        {
            return TrySetResourcePolicy(resourceName, role, targetPercent, ResourcePolicy.DefaultMarginPercent, out error);
        }

        public bool TrySetResourcePolicy(
            string resourceName,
            ResourceRole role,
            double targetPercent,
            double marginPercent,
            out string error)
        {
            ResourcePolicy policy;
            if (!ResourcePolicy.TryCreate(resourceName, role, targetPercent, marginPercent, out policy, out error))
                return false;

            policies[resourceName] = policy;
            PoliciesValid = true;
            return true;
        }

        public bool ClearResourcePolicy(string resourceName)
        {
            bool removed = !string.IsNullOrEmpty(resourceName) && policies.Remove(resourceName);
            if (removed) PoliciesValid = true;
            return removed;
        }

        [KSPEvent(guiActive = true, guiActiveEditor = false, guiName = "#LOC_DepotLink_UI_OpenManagement")]
        public void OpenManagement()
        {
            DepotLinkUiController.OpenManagementWindow();
        }

    }
}
