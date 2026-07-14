using System;
using System.Collections.Generic;
using DepotLink.Api;

namespace DepotLink.UI
{
    public static class DepotLinkUiService
    {
        private static IDepotLinkService current = new UnavailableDepotLinkService();
        private static object owner;

        public static IDepotLinkService Current
        {
            get => current;
            set
            {
                owner = null;
                current = value ?? throw new ArgumentNullException(nameof(value));
            }
        }

        internal static void SetCurrent(object serviceOwner, IDepotLinkService service)
        {
            owner = serviceOwner ?? throw new ArgumentNullException(nameof(serviceOwner));
            current = service ?? throw new ArgumentNullException(nameof(service));
        }

        internal static void ClearCurrent(object serviceOwner)
        {
            if (!ReferenceEquals(owner, serviceOwner)) return;
            owner = null;
            current = new UnavailableDepotLinkService();
        }

        private sealed class UnavailableDepotLinkService : IDepotLinkService
        {
            private static readonly DepotLinkSnapshot EmptySnapshot = new DepotLinkSnapshot(
                0.0,
                new RuntimeStatusSnapshot(0.0, 0.0, ResourceCacheAdapterState.NotPresent, "service-unavailable", false),
                new List<SoiExchangeSnapshot>().AsReadOnly(),
                new List<TerminalSnapshot>().AsReadOnly());

            public DepotLinkSnapshot GetSnapshot() => EmptySnapshot;
            public ValidationResult SetResourcePolicy(TerminalHandle terminal, ResourcePolicyUpdate update) => ValidationResult.Fail("service-unavailable");
            public ValidationResult ClearResourcePolicy(TerminalHandle terminal, string resourceName) => ValidationResult.Fail("service-unavailable");
            public void FlushToNow() { }
        }
    }
}
