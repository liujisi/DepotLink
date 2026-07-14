using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using DepotLink.Configuration;
using DepotLink.Domain;
using DepotLink.Infrastructure;
using DepotLink.Modules;
using DepotLink.Persistence;
using DepotLink.Resources;
using DepotLink.Transactions;

namespace DepotLink.Runtime
{
    internal sealed class KspTerminalDiscovery : ITerminalDiscovery
    {
        private readonly List<ResourceDefinition> definitions = new List<ResourceDefinition>();
        private readonly Dictionary<string, ResourceDefinition> definitionByName = new Dictionary<string, ResourceDefinition>(StringComparer.Ordinal);

        internal KspTerminalDiscovery()
        {
            RefreshDefinitions();
            DepotLinkLog.Info(KspResourceDefinitionFactory.Summary(definitions));
        }
        public bool IsReady => HighLogic.CurrentGame != null && HighLogic.CurrentGame.flightState != null;
        public IReadOnlyList<ResourceDefinition> ResourceDefinitions => definitions.AsReadOnly();

        internal static TerminalLocationKind LocationForSituation(Vessel.Situations value) => value == Vessel.Situations.LANDED || value == Vessel.Situations.SPLASHED || value == Vessel.Situations.PRELAUNCH ? TerminalLocationKind.Surface : value == Vessel.Situations.ORBITING ? TerminalLocationKind.Orbit : TerminalLocationKind.Unknown;

        public IReadOnlyList<RuntimeTerminal> Discover()
        {
            if (!IsReady) return new List<RuntimeTerminal>().AsReadOnly();
            var candidates = new List<Candidate>();
            foreach (ProtoVessel proto in HighLogic.CurrentGame.flightState.protoVessels)
            {
                if (proto == null) continue;
                if (proto.vesselRef != null && proto.vesselRef.loaded) DiscoverLoaded(proto.vesselRef, candidates);
                else DiscoverUnloaded(proto, candidates);
            }

            // Legacy automationEnabled values are ignored; every installed candidate contributes to one vessel terminal.
            return candidates
                .GroupBy(item => item.VesselId)
                .Select(group => Candidate.Build(group, definitionByName))
                .ToList()
                .AsReadOnly();
        }

        private void RefreshDefinitions()
        {
            definitions.Clear();
            definitionByName.Clear();
            DepotLinkSettings.EnsureLoaded();
            PartResourceDefinitionList source = PartResourceLibrary.Instance == null ? null : PartResourceLibrary.Instance.resourceDefinitions;
            if (source == null) return;
            foreach (PartResourceDefinition item in source)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.name)) continue;
                ResourceDefinition definition = KspResourceDefinitionFactory.Create(item.name, item.density, item.resourceTransferMode, DepotLinkSettings.Current.IsResourceDisabled(item.name));
                definitions.Add(definition);
                definitionByName[item.name] = definition;
            }
        }

        private void DiscoverLoaded(Vessel vessel, ICollection<Candidate> destination)
        {
            if (vessel == null || vessel.parts == null) return;
            if (vessel.id == Guid.Empty) return;
            var tanks = new List<IResourceTank>();
            foreach (Part part in vessel.parts)
                if (part != null && part.Resources != null) foreach (PartResource resource in part.Resources) if (resource != null) tanks.Add(new LoadedResourceTank(resource));
            foreach (Part part in vessel.parts)
            {
                if (part == null || part.Modules == null) continue;
                foreach (PartModule module in part.Modules)
                {
                    var terminal = module as ModuleDepotLinkTerminal;
                    if (terminal == null || terminal.part == null || terminal.part.persistentId == 0) continue;
                    destination.Add(Candidate.Loaded(vessel, terminal, tanks));
                }
            }
        }

        private void DiscoverUnloaded(ProtoVessel vessel, ICollection<Candidate> destination)
        {
            var tanks = new List<IResourceTank>();
            if (vessel.vesselID == Guid.Empty || vessel.protoPartSnapshots == null) return;
            foreach (ProtoPartSnapshot part in vessel.protoPartSnapshots)
                if (part != null && part.resources != null) foreach (ProtoPartResourceSnapshot resource in part.resources) if (resource != null) tanks.Add(new UnloadedResourceTank(resource));
            foreach (ProtoPartSnapshot part in vessel.protoPartSnapshots)
            {
                if (part == null || part.modules == null) continue;
                int occurrence = 0;
                foreach (ProtoPartModuleSnapshot module in part.modules)
                {
                    if (module == null || module.moduleValues == null || part == null || part.persistentId == 0 || !string.Equals(module.moduleName, nameof(ModuleDepotLinkTerminal), StringComparison.Ordinal)) continue;
                    ModuleDepotLinkTerminal prefab = FindPrefabTerminal(part, occurrence++);
                    destination.Add(Candidate.Unloaded(vessel, part, module, prefab, tanks));
                }
            }
        }

        private static ModuleDepotLinkTerminal FindPrefabTerminal(ProtoPartSnapshot part, int occurrence)
        {
            if (part == null || part.partPrefab == null) return null;
            foreach (PartModule module in part.partPrefab.Modules)
            {
                var terminal = module as ModuleDepotLinkTerminal;
                if (terminal != null && occurrence-- == 0) return terminal;
            }
            return null;
        }

        private sealed class Candidate : ITerminalStackCandidate
        {
            private readonly Guid vesselId;
            private readonly uint partId;
            private readonly string vesselName;
            private readonly CelestialBody body;
            private readonly VesselType vesselType;
            private readonly Vessel.Situations situation;
            private readonly double periapsis;
            private readonly double throughput;
            private readonly double ecPerTon;
            private readonly List<IResourceTank> tanks;
            private readonly Func<IReadOnlyList<ResourcePolicy>> policies;
            private readonly Func<bool> policiesValid;
            private readonly Func<ResourcePolicyUpdate, ValidationResult> setResourcePolicy;
            private readonly Func<string, ValidationResult> clearResourcePolicy;
            private readonly Action<IResourceCacheInvalidator> invalidate;
            private readonly bool loaded;

            private Candidate(Guid vesselId, uint partId, string vesselName, CelestialBody body, VesselType vesselType, Vessel.Situations situation, double periapsis, double throughput, double ecPerTon, List<IResourceTank> tanks, bool loaded, Func<IReadOnlyList<ResourcePolicy>> policies, Func<bool> policiesValid, Func<ResourcePolicyUpdate, ValidationResult> setResourcePolicy, Func<string, ValidationResult> clearResourcePolicy, Action<IResourceCacheInvalidator> invalidate)
            {
                this.vesselId = vesselId; this.partId = partId; this.vesselName = vesselName; this.body = body; this.vesselType = vesselType; this.situation = situation; this.periapsis = periapsis; this.throughput = throughput; this.ecPerTon = ecPerTon; this.tanks = tanks; this.loaded = loaded; this.policies = policies; this.policiesValid = policiesValid; this.setResourcePolicy = setResourcePolicy; this.clearResourcePolicy = clearResourcePolicy; this.invalidate = invalidate;
            }

            internal Guid VesselId => vesselId;
            internal uint PartId => partId;
            Guid ITerminalStackCandidate.VesselId => vesselId;
            uint ITerminalStackCandidate.PartId => partId;
            double ITerminalStackCandidate.ThroughputTonsPerDay => throughput;

            internal static Candidate Loaded(Vessel vessel, ModuleDepotLinkTerminal terminal, List<IResourceTank> tanks)
            {
                return new Candidate(vessel.id, terminal.part.persistentId, vessel.vesselName, vessel.mainBody, vessel.vesselType, vessel.situation, vessel.orbit == null ? double.NaN : vessel.orbit.PeA, terminal.throughputTonsPerDay, terminal.electricChargePerTon, tanks, true,
                    () => terminal.Policies,
                    () => terminal.PoliciesValid,
                    update => { string error; return terminal.TrySetResourcePolicy(update.ResourceName, update.Role, update.TargetPercent, update.MarginPercent, out error) ? ValidationResult.Ok() : ValidationResult.Fail(error); },
                    resource => terminal.ClearResourcePolicy(resource) ? ValidationResult.Ok() : ValidationResult.Fail("policy-not-found"),
                    invalidator => invalidator.Invalidate(vessel));
            }

            internal static Candidate Unloaded(ProtoVessel vessel, ProtoPartSnapshot part, ProtoPartModuleSnapshot module, ModuleDepotLinkTerminal prefab, List<IResourceTank> tanks)
            {
                CelestialBody body = Body(vessel);
                double periapsis = body == null || vessel.orbitSnapShot == null ? double.NaN : vessel.orbitSnapShot.semiMajorAxis * (1.0 - vessel.orbitSnapShot.eccentricity) - body.Radius;
                Func<Dictionary<string, ResourcePolicy>> read = () => ResourcePolicySerializer.Load(module.moduleValues);
                return new Candidate(vessel.vesselID, part.persistentId, vessel.vesselName, body, vessel.vesselType, vessel.situation, periapsis, prefab == null ? 0.0 : prefab.throughputTonsPerDay, prefab == null ? 0.0 : prefab.electricChargePerTon, tanks, false,
                    () => read().Values.OrderBy(item => item.ResourceName, StringComparer.Ordinal).ToList().AsReadOnly(),
                    () => ResourcePolicySerializer.IsCanonical(module.moduleValues),
                    update => { ResourcePolicy policy; string error; if (!ResourcePolicy.TryCreate(update.ResourceName, update.Role, update.TargetPercent, update.MarginPercent, out policy, out error)) return ValidationResult.Fail(error); Dictionary<string, ResourcePolicy> all = read(); all[policy.ResourceName] = policy; ResourcePolicySerializer.Save(module.moduleValues, all.Values); return ValidationResult.Ok(); },
                    resource => { Dictionary<string, ResourcePolicy> all = read(); if (!all.Remove(resource)) return ValidationResult.Fail("policy-not-found"); ResourcePolicySerializer.Save(module.moduleValues, all.Values); return ValidationResult.Ok(); },
                    invalidator => invalidator.Invalidate(vessel));
            }

            internal static RuntimeTerminal Build(IEnumerable<Candidate> members, IReadOnlyDictionary<string, ResourceDefinition> definitions)
            {
                List<Candidate> ordered = (members ?? new Candidate[0]).OrderBy(item => item.PartId).ToList();
                TerminalStackAggregate aggregate = TerminalStackAggregator.Aggregate(ordered);
                // The lowest part ID owns the handle and policy; its vessel-wide tanks are shared by the stack.
                Candidate representative = ordered[0];
                return representative.Build(aggregate.ThroughputTonsPerDay, definitions);
            }

            private RuntimeTerminal Build(double aggregateThroughput, IReadOnlyDictionary<string, ResourceDefinition> definitions)
            {
                var port = loaded ? (IVesselResourcePort)new LoadedVesselResourcePort(tanks) : new UnloadedVesselResourcePort(tanks);
                IReadOnlyList<ResourcePolicy> currentPolicies = policies();
                string bodyName = body == null ? "<unknown>" : body.bodyName;
                var input = new ExchangeTerminalTickInput(new TerminalHandle(vesselId, partId), bodyName, string.IsNullOrWhiteSpace(vesselName) ? "<unnamed>" : vesselName, true, NormalizeType(vesselType), NormalizeSituation(situation), periapsis, SafeOrbitAltitude(body), body != null && DepotLinkSettings.Current.IsBodyEnabled(body.bodyName, body.isHomeWorld), policiesValid(), aggregateThroughput, ecPerTon, port, currentPolicies);
                return new RuntimeTerminal(input, KspTerminalDiscovery.LocationForSituation(situation), SituationCode(situation), BuildViews(tanks, definitions), vesselId, setResourcePolicy, clearResourcePolicy, invalidate);
            }

            private static IReadOnlyList<RuntimeResourceView> BuildViews(IEnumerable<IResourceTank> tanks, IReadOnlyDictionary<string, ResourceDefinition> definitions)
            {
                var views = new List<RuntimeResourceView>();
                foreach (IGrouping<string, IResourceTank> group in tanks.GroupBy(item => item.ResourceName, StringComparer.Ordinal))
                {
                    double totalAmount = group.Sum(item => item.Amount); double totalCapacity = group.Sum(item => item.MaxAmount); double accessibleAmount = group.Where(item => item.FlowState).Sum(item => item.Amount); double accessibleCapacity = group.Where(item => item.FlowState).Sum(item => item.MaxAmount);
                    ResourceDefinition definition; definitions.TryGetValue(group.Key, out definition);
                    views.Add(KspRuntimeResourceViewFactory.Create(group.Key, accessibleAmount, accessibleCapacity, totalAmount, totalCapacity, definition));
                }
                return views.AsReadOnly();
            }

            private static CelestialBody Body(ProtoVessel vessel)
            {
                int index = vessel.orbitSnapShot == null ? -1 : vessel.orbitSnapShot.ReferenceBodyIndex;
                return index >= 0 && index < FlightGlobals.Bodies.Count ? FlightGlobals.Bodies[index] : null;
            }

            private static double SafeOrbitAltitude(CelestialBody body)
            {
                if (body == null) return double.PositiveInfinity;
                double terrain = body.pqsController == null ? 0.0 : Math.Max(0.0, body.pqsController.radiusMax - body.Radius);
                return Math.Max(body.atmosphere ? Math.Max(0.0, body.atmosphereDepth) : 0.0, terrain);
            }

            private static string SituationCode(Vessel.Situations value) => value == Vessel.Situations.SUB_ORBITAL ? "suborbital" : value.ToString().ToLowerInvariant();
            private static NormalizedSituation NormalizeSituation(Vessel.Situations value) { if (value == Vessel.Situations.SUB_ORBITAL) return NormalizedSituation.Suborbital; NormalizedSituation result; return Enum.TryParse(value.ToString(), true, out result) ? result : NormalizedSituation.Flying; }
            private static NormalizedVesselType NormalizeType(VesselType value) { NormalizedVesselType result; return Enum.TryParse(value.ToString(), true, out result) ? result : NormalizedVesselType.Unknown; }
        }
    }

    internal interface ITerminalStackCandidate
    {
        Guid VesselId { get; }
        uint PartId { get; }
        double ThroughputTonsPerDay { get; }
    }

    internal sealed class TerminalStackAggregate
    {
        internal TerminalStackAggregate(Guid vesselId, uint representativePartId, double throughputTonsPerDay, int memberCount)
        {
            VesselId = vesselId;
            RepresentativePartId = representativePartId;
            ThroughputTonsPerDay = throughputTonsPerDay;
            MemberCount = memberCount;
        }

        internal Guid VesselId { get; }
        internal uint RepresentativePartId { get; }
        internal double ThroughputTonsPerDay { get; }
        internal int MemberCount { get; }
    }

    internal static class TerminalStackAggregator
    {
        internal static TerminalStackAggregate Aggregate(IEnumerable<ITerminalStackCandidate> members)
        {
            List<ITerminalStackCandidate> ordered = (members ?? new ITerminalStackCandidate[0]).OrderBy(item => item.PartId).ToList();
            if (ordered.Count == 0) throw new ArgumentException("A terminal stack requires at least one member.", nameof(members));
            double throughput = 0.0;
            foreach (ITerminalStackCandidate member in ordered) throughput += member.ThroughputTonsPerDay;
            return new TerminalStackAggregate(ordered[0].VesselId, ordered[0].PartId, throughput, ordered.Count);
        }

        internal static IReadOnlyList<TerminalStackAggregate> AggregateByVessel(IEnumerable<ITerminalStackCandidate> candidates)
        {
            var aggregates = new List<TerminalStackAggregate>();
            foreach (IGrouping<Guid, ITerminalStackCandidate> group in (candidates ?? new ITerminalStackCandidate[0]).GroupBy(item => item.VesselId))
                aggregates.Add(Aggregate(group));
            return aggregates.AsReadOnly();
        }
    }

    internal static class KspRuntimeResourceViewFactory
    {
        internal static RuntimeResourceView Create(
            string resourceName,
            double accessibleAmount,
            double accessibleCapacity,
            double totalAmount,
            double totalCapacity,
            ResourceDefinition definition)
        {
            if (!IsValid(accessibleAmount, accessibleCapacity, totalAmount, totalCapacity))
            {
                double safeTotalCapacity = SafeNonNegative(totalCapacity);
                double safeTotalAmount = Math.Min(SafeNonNegative(totalAmount), safeTotalCapacity);
                double safeAccessibleCapacity = Math.Min(SafeNonNegative(accessibleCapacity), safeTotalCapacity);
                double safeAccessibleAmount = Math.Min(SafeNonNegative(accessibleAmount), Math.Min(safeAccessibleCapacity, safeTotalAmount));
                return new RuntimeResourceView(
                    resourceName,
                    safeAccessibleAmount,
                    safeAccessibleCapacity,
                    safeTotalAmount,
                    safeTotalCapacity,
                    SafeDensity(definition),
                    false,
                    "invalid-inventory");
            }

            var inventory = new ResourceInventory(resourceName, accessibleAmount, accessibleCapacity);
            string status = KspResourceDefinitionFactory.Status(definition, inventory, totalCapacity);
            return new RuntimeResourceView(
                resourceName,
                accessibleAmount,
                accessibleCapacity,
                totalAmount,
                totalCapacity,
                SafeDensity(definition),
                string.Equals(status, "ok", StringComparison.Ordinal),
                status);
        }

        private static double SafeDensity(ResourceDefinition definition)
        {
            if (definition == null || !IsFiniteNonNegative(definition.Density) || definition.Density <= 0.0)
                return 0.0;
            string status = definition.TransferStatusCode;
            return string.Equals(status, "definition-missing", StringComparison.Ordinal)
                || string.Equals(status, "invalid-density", StringComparison.Ordinal)
                ? 0.0
                : definition.Density;
        }

        private static bool IsValid(double accessibleAmount, double accessibleCapacity, double totalAmount, double totalCapacity)
        {
            return IsFiniteNonNegative(accessibleAmount)
                && IsFiniteNonNegative(accessibleCapacity)
                && IsFiniteNonNegative(totalAmount)
                && IsFiniteNonNegative(totalCapacity)
                && accessibleAmount <= accessibleCapacity
                && accessibleCapacity <= totalCapacity
                && accessibleAmount <= totalAmount
                && totalAmount <= totalCapacity;
        }

        private static double SafeNonNegative(double value)
        {
            return IsFiniteNonNegative(value) ? value : 0.0;
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }
    }

    internal static class KspResourceDefinitionFactory
    {
        internal static ResourceDefinition Create(string name, double density, ResourceTransferMode transferMode, bool blacklisted)
        {
            return new ResourceDefinition(name, density, transferMode != ResourceTransferMode.NONE, blacklisted);
        }

        internal static string Status(ResourceDefinition definition, ResourceInventory inventory, double totalCapacity)
        {
            if (definition == null) return "definition-missing";
            if (!definition.IsTransferEligible) return definition.TransferStatusCode;
            if (inventory == null || !inventory.IsValid || !string.Equals(definition.Name, inventory.ResourceName, StringComparison.Ordinal)) return "invalid-inventory";
            if (inventory.Capacity <= 0.0) return totalCapacity > 0.0 ? "locked" : "no-capacity";
            return "ok";
        }

        internal static string Summary(IEnumerable<ResourceDefinition> definitions)
        {
            var list = definitions == null ? new List<ResourceDefinition>() : definitions.Where(item => item != null).ToList();
            return "Resource definitions: " + list.Count + "; "
                + Describe(list, "LiquidFuel") + "; "
                + Describe(list, "Oxidizer") + "; "
                + Describe(list, "MonoPropellant") + ".";
        }

        private static string Describe(IEnumerable<ResourceDefinition> definitions, string name)
        {
            ResourceDefinition definition = definitions.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
            return definition == null
                ? name + "=missing"
                : name + "=" + definition.TransferStatusCode + ",density=" + definition.Density.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",transfer=" + definition.StockTransferable;
        }
    }
}
