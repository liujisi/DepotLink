using System;
using System.Collections.Generic;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Resources;
using DepotLink.Transactions;

namespace DepotLink.Runtime
{
    internal sealed class RuntimeSessionSafety
    {
        internal bool Failed { get; private set; }
        internal string FailureCode { get; private set; }

        internal void Fail(string code)
        {
            Failed = true;
            FailureCode = string.IsNullOrWhiteSpace(code) ? "runtime-error" : code;
        }
    }

    internal interface IRuntimeState
    {
        double LastProcessedUt { get; set; }
        bool MutationEnabled { get; }
        bool IsLoaded { get; }
        string StateErrorCode { get; }
    }

    internal interface IRuntimeStateProvider
    {
        IRuntimeState Current { get; }
    }

    internal interface ITerminalDiscovery
    {
        bool IsReady { get; }
        IReadOnlyList<RuntimeTerminal> Discover();
        IReadOnlyList<ResourceDefinition> ResourceDefinitions { get; }
    }

    internal sealed class RuntimeResourceView
    {
        internal RuntimeResourceView(string name, double accessibleAmount, double accessibleCapacity, double totalAmount, double totalCapacity, bool eligible, string statusCode)
            : this(name, accessibleAmount, accessibleCapacity, totalAmount, totalCapacity, 0.0, eligible, statusCode)
        {
        }

        internal RuntimeResourceView(string name, double accessibleAmount, double accessibleCapacity, double totalAmount, double totalCapacity, double densityTonsPerUnit, bool eligible, string statusCode)
        {
            Name = name;
            AccessibleAmount = accessibleAmount;
            AccessibleCapacity = accessibleCapacity;
            TotalAmount = totalAmount;
            TotalCapacity = totalCapacity;
            DensityTonsPerUnit = densityTonsPerUnit;
            Eligible = eligible;
            StatusCode = statusCode;
        }

        internal string Name { get; }
        internal double AccessibleAmount { get; }
        internal double AccessibleCapacity { get; }
        internal double TotalAmount { get; }
        internal double TotalCapacity { get; }
        internal double DensityTonsPerUnit { get; }
        internal bool Eligible { get; }
        internal string StatusCode { get; }
    }

    internal sealed class RuntimeTerminal
    {
        private readonly Func<ResourcePolicyUpdate, ValidationResult> setResourcePolicy;
        private readonly Func<string, ValidationResult> clearResourcePolicy;
        private readonly Action<IResourceCacheInvalidator> invalidate;

        internal RuntimeTerminal(
            ExchangeTerminalTickInput input,
            TerminalLocationKind location,
            string situationCode,
            IReadOnlyList<RuntimeResourceView> resources,
            object invalidationKey,
            Func<ResourcePolicyUpdate, ValidationResult> setResourcePolicy,
            Func<string, ValidationResult> clearResourcePolicy,
            Action<IResourceCacheInvalidator> invalidate)
        {
            Input = input ?? throw new ArgumentNullException(nameof(input));
            Location = location;
            SituationCode = situationCode;
            Resources = resources ?? throw new ArgumentNullException(nameof(resources));
            InvalidationKey = invalidationKey ?? throw new ArgumentNullException(nameof(invalidationKey));
            this.setResourcePolicy = setResourcePolicy ?? throw new ArgumentNullException(nameof(setResourcePolicy));
            this.clearResourcePolicy = clearResourcePolicy ?? throw new ArgumentNullException(nameof(clearResourcePolicy));
            this.invalidate = invalidate ?? throw new ArgumentNullException(nameof(invalidate));
        }

        internal ExchangeTerminalTickInput Input { get; }
        internal TerminalLocationKind Location { get; }
        internal string SituationCode { get; }
        internal IReadOnlyList<RuntimeResourceView> Resources { get; }
        internal object InvalidationKey { get; }
        internal ValidationResult SetResourcePolicy(ResourcePolicyUpdate update) => setResourcePolicy(update);
        internal ValidationResult ClearResourcePolicy(string resourceName) => clearResourcePolicy(resourceName);
        internal void Invalidate(IResourceCacheInvalidator invalidator) => invalidate(invalidator);
    }

}
