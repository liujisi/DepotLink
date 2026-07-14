using DepotLink.Api;
using DepotLink.Persistence;
using UnityEngine;

namespace DepotLink.Runtime
{
    internal sealed class KspClock : IClock
    {
        public double UniversalTime => Planetarium.GetUniversalTime();
    }

    internal sealed class KspRuntimeStateProvider : IRuntimeStateProvider
    {
        private readonly DepotLinkScenario owner;
        internal KspRuntimeStateProvider(DepotLinkScenario owner) { this.owner = owner; }
        public IRuntimeState Current => owner != null && owner.StateLoaded ? owner : null;
    }

    internal static class KspRuntimeSessionSafetyRegistry
    {
        private static string campaignIdentity;
        private static RuntimeSessionSafety sessionSafety;

        internal static RuntimeSessionSafety ForCampaign(string currentCampaignIdentity)
        {
            if (sessionSafety == null)
            {
                sessionSafety = new RuntimeSessionSafety();
            }
            if (string.IsNullOrWhiteSpace(currentCampaignIdentity)) return sessionSafety;
            if (campaignIdentity == null)
            {
                campaignIdentity = currentCampaignIdentity;
            }
            else if (!string.Equals(campaignIdentity, currentCampaignIdentity, System.StringComparison.Ordinal))
            {
                campaignIdentity = currentCampaignIdentity;
                sessionSafety = new RuntimeSessionSafety();
            }
            return sessionSafety;
        }

        internal static void Clear()
        {
            campaignIdentity = null;
            sessionSafety = null;
        }
    }

    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    public sealed class DepotLinkSessionLifecycle : MonoBehaviour
    {
        private void Awake()
        {
            KspRuntimeSessionSafetyRegistry.Clear();
        }
    }
}
