using System;
using System.Collections.Generic;
using DepotLink.Api;

namespace DepotLink.Testing
{
    public sealed class FakeDepotLinkService : IDepotLinkService
    {
        private DepotLinkSnapshot snapshot;

        public FakeDepotLinkService(DepotLinkSnapshot snapshot)
        {
            this.snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            ResourcePolicyUpdates = new List<ResourcePolicyUpdate>();
        }

        public int FlushCount { get; private set; }
        public TerminalHandle? LastTerminal { get; private set; }
        public IList<ResourcePolicyUpdate> ResourcePolicyUpdates { get; }
        public string LastClearedResource { get; private set; }
        public ValidationResult CommandResult { get; set; } = ValidationResult.Ok();

        public DepotLinkSnapshot GetSnapshot()
        {
            return snapshot;
        }

        public void SetSnapshot(DepotLinkSnapshot value)
        {
            snapshot = value ?? throw new ArgumentNullException(nameof(value));
        }

        public ValidationResult SetResourcePolicy(TerminalHandle terminal, ResourcePolicyUpdate update)
        {
            FlushToNow();
            LastTerminal = terminal;
            ResourcePolicyUpdates.Add(update);
            return CommandResult;
        }

        public ValidationResult ClearResourcePolicy(TerminalHandle terminal, string resourceName)
        {
            FlushToNow();
            LastTerminal = terminal;
            LastClearedResource = resourceName;
            return CommandResult;
        }

        public void FlushToNow()
        {
            FlushCount++;
        }
    }
}
