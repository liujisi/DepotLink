using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Modules;
using DepotLink.Persistence;
using DepotLink.Resources;
using DepotLink.Runtime;
using DepotLink.Transactions;
using DepotLink.UI;
using KSP.UI.Screens;

namespace DepotLink.Runtime.Tests
{
    internal static class Program
    {
        private const double Day = 21600.0;
        private static int failures;

        private static void Main()
        {
            Run("backward UT resets without movement", BackwardUtResets);
            Run("no elapsed accumulation", NoElapsedAccumulation);
            Run("exchange command flushes previous role", ExchangeCommandFlushesPreviousRole);
            Run("exchange resource commands validate exact resources", ExchangeCommandsValidateResources);
            Run("loaded and unloaded policy persistence is canonical", PolicyPersistenceIsCanonical);
            Run("KSP resource definition mapping preserves pump resources", ResourceDefinitionMapping);
            Run("stacked discovery aggregates one logical terminal", StackedDiscoveryAggregation);
            Run("unloaded snapshot amount mutation defers config synchronization", UnloadedSnapshotAmountMutation);
            Run("presentation resource views sanitize invalid aggregates", PresentationViewsSanitizeInvalidAggregates);
            Run("runtime resource views expose valid density", RuntimeResourceViewsExposeDensity);
            Run("presentation-invalid resource remains excluded from policy commands", PresentationInvalidResourceRemainsExcluded);
            Run("prelaunch is grouped as surface but remains ineligible", PrelaunchSurfaceGrouping);
            Run("configured policy remains visible on disabled terminal", DisabledConfiguredPolicyProjection);
            Run("stale exchange handle does not mutate", StaleHandleFails);
            Run("loaded exporter and unloaded importer conserve", LoadedUnloadedConserve);
            Run("unloaded exporter and loaded importer conserve", UnloadedLoadedConserve);
            Run("reverse unloaded/loaded exchange is electric-charge limited", UnloadedLoadedElectricChargeLimited);
            Run("zero local electric charge explains pending exchange", ZeroElectricChargeExplainsPendingExchange);
            Run("no counterpart and SOI isolation mutate nothing", NoCounterpartAndSoiIsolation);
            Run("exchange snapshot publishes SoIs and states", ExchangeSnapshotPublishesStates);
            Run("activity snapshot records settlement interval", ActivitySnapshotRecordsSettlementInterval);
            Run("deferred activity interval spans delayed successful settlements", DeferredActivityIntervalSpansDelayedSettlements);
            Run("hysteresis survives throughput-limited ticks", HysteresisSurvivesThroughputLimitedTicks);
            Run("terminal-only SOI remains visible", TerminalOnlySoiVisible);
            Run("both endpoint invalidation is deduplicated", BothEndpointInvalidation);
            Run("purge failure latches after both endpoint invalidation", PurgeFailureFailsClosed);
            Run("ordinary mutation failure rolls back and invalidates both", OrdinaryMutationFailureIsConservative);
            Run("rollback failure latches and blocks commands", RollbackFailureFailsClosed);
            Run("invalid UT blocks exchange commands", InvalidUtBlocksCommands);
            Run("discovery unavailable preserves baseline", DiscoveryUnavailablePreservesBaseline);
            Run("state serializer migrates and preserves unsupported raw", StateSerializerSafety);
            Run("exchange logging is bounded and precise", ExchangeLoggingIsBounded);
            Run("toolbar selects texture overload", ToolbarSelectsTextureOverload);
            Run("registered deferred backend settles through runtime", RegisteredDeferredBackendSettlesThroughRuntime);
            Run("registered not-ready deferred backend fails closed", RegisteredNotReadyDeferredBackendFailsClosed);
            if (failures != 0) Environment.Exit(1);
            Console.WriteLine("DepotLink runtime tests passed.");
        }

        private static void BackwardUtResets()
        {
            Harness harness = Harness.SingleExporter(100.0, 90.0);
            harness.Service.FlushToNow();
            Equal(90.0, harness.State.LastProcessedUt);
            Near(10.0, harness.Resource("Ore").Amount);
        }

        private static void NoElapsedAccumulation()
        {
            Harness harness = Harness.SingleExporter(0.0, Day);
            harness.Service.FlushToNow();
            Near(10.0, harness.Resource("Ore").Amount);
            harness.Discovery.Terminals.Add(harness.CreateImporter(2, loaded: false));
            harness.Clock.UniversalTime = Day * 2.0;
            harness.Service.FlushToNow();
            Near(0.0, harness.Resource("Ore").Amount);
            Near(10.0, harness.Discovery.Terminals.Single(item => item.Input.Handle.PartPersistentId == 2).Input.ResourcePort.GetInventory("Ore").Amount);
        }

        private static void ExchangeCommandFlushesPreviousRole()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true);
            ResourcePolicyUpdate update = new ResourcePolicyUpdate("Ore", ResourceRole.Import, 1.0);
            ValidationResult result = harness.Service.SetResourcePolicy(harness.ExporterHandle, update);
            True(result.Success);
            Near(0.0, harness.Resource("Ore").Amount);
            Equal(1, harness.PolicyWrites.Count);
            Equal("Ore", harness.PolicyWrites[0].ResourceName);
            Equal(ResourceRole.Import, harness.PolicyWrites[0].Role);
            Equal(1.0, harness.PolicyWrites[0].TargetPercent);
            ValidationResult cleared = harness.Service.ClearResourcePolicy(harness.ExporterHandle, "Ore");
            True(cleared.Success);
            Equal("Ore", harness.LastClearedResource);
        }

        private static void ExchangeCommandsValidateResources()
        {
            Harness harness = Harness.SingleExporter(0.0, 0.0);
            ValidationResult result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore Display", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("resource-not-on-terminal", result.ErrorCode);
            result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("ElectricCharge", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("resource-not-transferable", result.ErrorCode);
            result = harness.Service.SetResourcePolicy(new TerminalHandle(Guid.NewGuid(), 9), new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("stale-terminal", result.ErrorCode);
            result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", (ResourceRole)99, 0.0));
            False(result.Success);
            Equal("invalid-resource-role", result.ErrorCode);
            True(harness.Service.ClearResourcePolicy(harness.ExporterHandle, "Ore").Success);
            Equal("Ore", harness.LastClearedResource);
        }

        private static void PolicyPersistenceIsCanonical()
        {
            var module = new ModuleDepotLinkTerminal();
            module.LoadPolicies(new ConfigNode("MODULE"));
            string error;
            True(module.TrySetResourcePolicy("Ore", ResourceRole.Export, 0.25, out error));
            Equal(ResourceRole.Export, module.Policies.Single().Role);
            Equal(0.25, module.Policies.Single().TargetPercent);

            var saved = new ConfigNode("MODULE");
            ResourcePolicySerializer.Save(saved, module.Policies);
            True(ResourcePolicySerializer.IsCanonical(saved));
            Dictionary<string, ResourcePolicy> loaded = ResourcePolicySerializer.Load(saved);
            Equal(ResourceRole.Export, loaded["Ore"].Role);
            Equal(0.25, loaded["Ore"].TargetPercent);

            var legacy = new ConfigNode("MODULE");
            ConfigNode legacyPolicy = legacy.AddNode("POLICY");
            legacyPolicy.AddValue("resource", "Ore");
            legacyPolicy.AddValue("mode", "ExportSurplus");
            legacyPolicy.AddValue("thresholdKind", "Units");
            legacyPolicy.AddValue("target", "0");
            legacyPolicy.AddValue("deadband", "0");
            legacyPolicy.AddValue("priority", "0");
            module.LoadPolicies(legacy);
            False(module.PoliciesValid);
            Equal(0, module.Policies.Count);
        }

        private static void ResourceDefinitionMapping()
        {
            ResourceDefinition liquidFuel = KspResourceDefinitionFactory.Create("LiquidFuel", 0.005, ResourceTransferMode.PUMP, false);
            Equal("ok", liquidFuel.TransferStatusCode);
            Equal("ok", KspResourceDefinitionFactory.Status(liquidFuel, new ResourceInventory("LiquidFuel", 10, 20), 20));
            Equal("locked", KspResourceDefinitionFactory.Status(liquidFuel, new ResourceInventory("LiquidFuel", 0, 0), 20));
            Equal("no-capacity", KspResourceDefinitionFactory.Status(liquidFuel, new ResourceInventory("LiquidFuel", 0, 0), 0));
            Equal("definition-missing", KspResourceDefinitionFactory.Status(null, new ResourceInventory("LiquidFuel", 10, 20), 20));
            Equal("transfer-disabled", KspResourceDefinitionFactory.Create("SolidFuel", 0.0075, ResourceTransferMode.NONE, false).TransferStatusCode);
        }

        private static void StackedDiscoveryAggregation()
        {
            Guid vesselId = Guid.NewGuid();
            IReadOnlyList<TerminalStackAggregate> aggregates = TerminalStackAggregator.AggregateByVessel(new ITerminalStackCandidate[]
            {
                new StackMember(vesselId, 40, 25.0),
                new StackMember(vesselId, 12, 25.0),
                new StackMember(Guid.NewGuid(), 2, 25.0)
            });

            Equal(2, aggregates.Count);
            TerminalStackAggregate stack = aggregates.Single(item => item.VesselId == vesselId);
            Equal(2, stack.MemberCount);
            Equal((uint)12, stack.RepresentativePartId);
            Near(50.0, stack.ThroughputTonsPerDay);

            TerminalStackAggregate triple = TerminalStackAggregator.Aggregate(new ITerminalStackCandidate[]
            {
                new StackMember(vesselId, 40, 25.0),
                new StackMember(vesselId, 12, 25.0),
                new StackMember(vesselId, 64, 25.0)
            });
            Equal(3, triple.MemberCount);
            Equal((uint)12, triple.RepresentativePartId);
            Near(75.0, triple.ThroughputTonsPerDay);

            TerminalStackAggregate invalid = TerminalStackAggregator.Aggregate(new ITerminalStackCandidate[]
            {
                new StackMember(vesselId, 12, 25.0),
                new StackMember(vesselId, 40, double.NaN)
            });
            True(double.IsNaN(invalid.ThroughputTonsPerDay));
            var input = new ExchangeTerminalTickInput(
                new TerminalHandle(vesselId, invalid.RepresentativePartId), "Mun", "Stack", true,
                NormalizedVesselType.Base, NormalizedSituation.Landed, 0.0, 0.0, true, true,
                invalid.ThroughputTonsPerDay, 0.0,
                new LoadedVesselResourcePort(new IResourceTank[] { new TestTank("Ore", 1.0, 1.0, true) }),
                new ResourcePolicy[0]);
            Equal(EligibilityCode.InvalidThroughput, EligibilityEvaluator.Evaluate(input).Code);
        }

        private static void UnloadedSnapshotAmountMutation()
        {
            PartResourceLibrary previous = PartResourceLibrary.Instance;
            try
            {
                var library = new PartResourceLibrary();
                var definitions = new PartResourceDefinitionList();
                definitions.Add(new PartResourceDefinition("Ore"));
                library.resourceDefinitions = definitions;
                SetPartResourceLibraryInstance(library);

                var node = new ConfigNode("RESOURCE");
                node.AddValue("name", "Ore");
                node.AddValue("amount", "10");
                node.AddValue("maxAmount", "20");
                node.AddValue("flowState", "True");
                var snapshot = new ProtoPartResourceSnapshot(node);
                var tank = new UnloadedResourceTank(snapshot);

                Near(10.0, tank.Amount);
                tank.Amount = 4.0;
                Near(4.0, snapshot.amount);
                Equal("10", node.GetValue("amount"));
                snapshot.Save(node);
                Near(4.0, double.Parse(node.GetValue("amount"), CultureInfo.InvariantCulture));
            }
            finally
            {
                SetPartResourceLibraryInstance(previous);
            }
        }

        private static void SetPartResourceLibraryInstance(PartResourceLibrary value)
        {
            MethodInfo setter = typeof(PartResourceLibrary).GetProperty(nameof(PartResourceLibrary.Instance))?.GetSetMethod(true);
            if (setter == null) throw new InvalidOperationException("PartResourceLibrary.Instance setter is unavailable.");
            setter.Invoke(null, new object[] { value });
        }

        private static void PresentationViewsSanitizeInvalidAggregates()
        {
            ResourceDefinition definition = KspResourceDefinitionFactory.Create("Ore", 1.0, ResourceTransferMode.PUMP, false);
            RuntimeResourceView valid = KspRuntimeResourceViewFactory.Create("Ore", 2.0, 5.0, 4.0, 10.0, definition);
            True(valid.Eligible);
            Equal("ok", valid.StatusCode);
            Equal(2.0, valid.AccessibleAmount);
            Equal(5.0, valid.AccessibleCapacity);
            Equal(4.0, valid.TotalAmount);
            Equal(10.0, valid.TotalCapacity);
            Equal(1.0, valid.DensityTonsPerUnit);

            var invalid = new[]
            {
                KspRuntimeResourceViewFactory.Create("Ore", -1.0, 10.0, 0.0, 10.0, definition),
                KspRuntimeResourceViewFactory.Create("Ore", 11.0, 10.0, 11.0, 10.0, definition),
                KspRuntimeResourceViewFactory.Create("Ore", 1.0, 10.0, 11.0, 10.0, definition),
                KspRuntimeResourceViewFactory.Create("Ore", 1.0, 11.0, 1.0, 10.0, definition),
                KspRuntimeResourceViewFactory.Create("Ore", 9.0, 10.0, 1.0, 10.0, definition),
                KspRuntimeResourceViewFactory.Create("Ore", double.NaN, 10.0, 0.0, 10.0, definition),
                KspRuntimeResourceViewFactory.Create("Ore", 1.0, 10.0, double.PositiveInfinity, 10.0, definition)
            };
            for (int i = 0; i < invalid.Length; i++)
            {
                RuntimeResourceView view = invalid[i];
                False(view.Eligible);
                Equal("invalid-inventory", view.StatusCode);
                True(IsFiniteNonNegative(view.AccessibleAmount));
                True(IsFiniteNonNegative(view.AccessibleCapacity));
                True(IsFiniteNonNegative(view.TotalAmount));
                True(IsFiniteNonNegative(view.TotalCapacity));
                True(view.AccessibleAmount <= view.AccessibleCapacity);
                True(view.AccessibleCapacity <= view.TotalCapacity);
                True(view.AccessibleAmount <= view.TotalAmount);
                True(view.TotalAmount <= view.TotalCapacity);
            }
        }

        private static void RuntimeResourceViewsExposeDensity()
        {
            RuntimeResourceView missing = KspRuntimeResourceViewFactory.Create("Ore", 1.0, 2.0, 1.0, 2.0, null);
            Equal(0.0, missing.DensityTonsPerUnit);
            RuntimeResourceView invalid = KspRuntimeResourceViewFactory.Create("Ore", 1.0, 2.0, 1.0, 2.0, new ResourceDefinition("Ore", double.NaN, true));
            Equal(0.0, invalid.DensityTonsPerUnit);
            RuntimeResourceView unnamed = KspRuntimeResourceViewFactory.Create("Ore", 1.0, 2.0, 1.0, 2.0, new ResourceDefinition(null, 0.005, true));
            Equal(0.0, unnamed.DensityTonsPerUnit);
            RuntimeResourceView eligible = KspRuntimeResourceViewFactory.Create("Ore", 1.0, 2.0, 1.0, 2.0, new ResourceDefinition("Ore", 0.005, true));
            True(eligible.Eligible);
            Equal(0.005, eligible.DensityTonsPerUnit);
        }

        private static void PresentationInvalidResourceRemainsExcluded()
        {
            Harness harness = Harness.SingleExporterWithInvalidPresentation(0.0, Day);
            RuntimeResourceView view = harness.Discovery.Terminals.Single().Resources.Single(item => item.Name == "Ore");
            False(view.Eligible);
            Equal("invalid-inventory", view.StatusCode);
            ValidationResult result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("resource-not-transferable", result.ErrorCode);
            True(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
            Equal(1, harness.Service.GetSnapshot().Terminals.Count);
            Equal("invalid-inventory", harness.Service.GetSnapshot().Terminals.Single().Resources.Single(item => item.ResourceName == "Ore").StatusCode);
        }

        private static void PrelaunchSurfaceGrouping()
        {
            Equal(TerminalLocationKind.Surface, KspTerminalDiscovery.LocationForSituation(Vessel.Situations.PRELAUNCH));
            var input = new ExchangeTerminalTickInput(
                new TerminalHandle(Guid.NewGuid(), 9), "Mun", "Pad", true, NormalizedVesselType.Base, NormalizedSituation.Prelaunch,
                0.0, 0.0, true, true, 1.0, 0.0,
                new LoadedVesselResourcePort(new IResourceTank[] { new TestTank("Ore", 1.0, 1.0, true) }),
                new ResourcePolicy[0]);
            Equal(EligibilityCode.InvalidSituation, EligibilityEvaluator.Evaluate(input).Code);
        }

        private static void DisabledConfiguredPolicyProjection()
        {
            Harness harness = Harness.SingleExporterDisabled(0.0, 0.0);
            harness.Service.FlushToNow();
            TerminalResourceSnapshot resource = harness.Service.GetSnapshot().Terminals.Single().Resources.Single(item => item.ResourceName == "Ore");
            Equal(ResourceRole.Export, resource.Role.Value);
            Equal(0.37, resource.TargetPercent.Value);
            Equal(0.0, resource.OfferedUnits);
            Equal(0.0, resource.RequestedUnits);
            Equal(0.0, resource.MatchedUnits);
            Equal("blocked", resource.ExchangeStateCode);
        }

        private static void StaleHandleFails()
        {
            Harness harness = Harness.SingleExporter(0.0, 0.0);
            ValidationResult result = harness.Service.ClearResourcePolicy(new TerminalHandle(Guid.NewGuid(), 9), "Ore");
            False(result.Success);
            Equal("stale-terminal", result.ErrorCode);
            Equal(0, harness.ClearWrites);
        }

        private static void LoadedUnloadedConserve()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: false);
            harness.Service.FlushToNow();
            Near(0.0, harness.Resource("Ore").Amount);
            Near(10.0, harness.Discovery.Terminals.Single(item => item.Input.Handle.Equals(harness.ImporterHandle)).Input.ResourcePort.GetInventory("Ore").Amount);
        }

        private static void UnloadedLoadedConserve()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: false, loadedImporter: true);
            harness.Service.FlushToNow();
            Near(0.0, harness.Resource("Ore").Amount);
            Near(10.0, harness.Discovery.Terminals.Single(item => item.Input.Handle.Equals(harness.ImporterHandle)).Input.ResourcePort.GetInventory("Ore").Amount);
        }

        private static void UnloadedLoadedElectricChargeLimited()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: false, loadedImporter: true,
                exporterElectricCharge: 100.0, importerElectricCharge: 50.0,
                exporterElectricChargePerTon: 0.0, importerElectricChargePerTon: 1000.0,
                throughputTonsPerDay: 100.0);
            harness.Service.FlushToNow();

            Near(9.95, harness.Resource("Ore").Amount);
            Near(0.05, harness.ImporterResource("Ore").Amount);
            Near(10.0, harness.Resource("Ore").Amount + harness.ImporterResource("Ore").Amount);
            Near(100.0, harness.Discovery.Terminals
                .Single(item => item.Input.Handle.Equals(harness.ExporterHandle))
                .Input.ResourcePort.GetInventory("ElectricCharge").Amount);
            Near(0.0, harness.Discovery.Terminals
                .Single(item => item.Input.Handle.Equals(harness.ImporterHandle))
                .Input.ResourcePort.GetInventory("ElectricCharge").Amount);
            True(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
            False(harness.Service.Diagnostics.Any(item => item.Code.StartsWith("exchange-failure:", StringComparison.Ordinal)));
        }

        private static void ZeroElectricChargeExplainsPendingExchange()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true,
                exporterElectricCharge: 100.0, importerElectricCharge: 0.0,
                exporterElectricChargePerTon: 0.0, importerElectricChargePerTon: 1000.0,
                throughputTonsPerDay: 100.0);
            harness.Service.FlushToNow();

            Near(10.0, harness.Resource("Ore").Amount);
            Near(0.0, harness.ImporterResource("Ore").Amount);
            TerminalResourceSnapshot importerResource = harness.Service.GetSnapshot().Terminals
                .Single(item => item.Handle.Equals(harness.ImporterHandle))
                .Resources.Single(item => item.ResourceName == "Ore");
            Equal("insufficient-electric-charge", importerResource.ExchangeStateCode);
            True(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
        }

        private static void NoCounterpartAndSoiIsolation()
        {
            Harness exporter = Harness.SingleExporter(0.0, Day);
            exporter.Service.FlushToNow();
            Near(10.0, exporter.Resource("Ore").Amount);
            Equal("unfulfilled-offer", exporter.Service.GetSnapshot().Terminals.Single().Resources.Single(item => item.ResourceName == "Ore").ExchangeStateCode);
            exporter.Discovery.Terminals.Add(exporter.CreateImporter(2, loaded: true, bodyName: "Minmus"));
            exporter.Clock.UniversalTime = Day * 2.0;
            exporter.Service.FlushToNow();
            Near(10.0, exporter.Resource("Ore").Amount);

            Harness self = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true, sameHandle: true);
            self.Service.FlushToNow();
            Near(10.0, self.Resource("Ore").Amount);
            False(self.Service.GetSnapshot().Sois.Single().Resources.Single(item => item.ResourceName == "Ore").MatchedUnits > 0.0);
        }

        private static void ExchangeSnapshotPublishesStates()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: false);
            harness.Service.FlushToNow();
            DepotLinkSnapshot snapshot = harness.Service.GetSnapshot();
            Equal(1, snapshot.Sois.Count);
            ExchangeResourceSnapshot market = snapshot.Sois.Single().Resources.Single(item => item.ResourceName == "Ore");
            Near(0.0, market.OfferedUnits);
            Near(0.0, market.RequestedUnits);
            Near(0.0, market.MatchedUnits);
            TerminalSnapshot exporter = snapshot.Terminals.Single(item => item.Handle.Equals(harness.ExporterHandle));
            TerminalSnapshot importer = snapshot.Terminals.Single(item => item.Handle.Equals(harness.ImporterHandle));
            Equal(ResourceRole.Export, exporter.Resources.Single(item => item.ResourceName == "Ore").Role.Value);
            Equal(ResourceRole.Import, importer.Resources.Single(item => item.ResourceName == "Ore").Role.Value);
            Equal("fulfilled", exporter.Resources.Single(item => item.ResourceName == "Ore").ExchangeStateCode);
            Equal("fulfilled", importer.Resources.Single(item => item.ResourceName == "Ore").ExchangeStateCode);
            Equal(1.0, exporter.Resources.Single(item => item.ResourceName == "Ore").DensityTonsPerUnit);
        }

        private static void ActivitySnapshotRecordsSettlementInterval()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true);
            harness.Service.FlushToNow();
            TerminalActivitySnapshot activity = harness.Service.GetSnapshot().Terminals
                .Single(item => item.Handle.Equals(harness.ExporterHandle)).LastActivity;
            True(activity != null);
            Equal(Day, activity.ElapsedUniversalTime);
        }

        private static void DeferredActivityIntervalSpansDelayedSettlements()
        {
            const double tick = 0.02;
            var backend = new FakeDeferredBackend(true);
            Harness harness = Harness.Pair(0.0, tick, loadedExporter: true, loadedImporter: true,
                exporterElectricCharge: 0.0, importerElectricCharge: 0.0,
                exporterElectricChargePerTon: 1.0, importerElectricChargePerTon: 1.0,
                throughputTonsPerDay: 25.0, backend: backend);
            harness.Service.FlushToNow();
            harness.Clock.UniversalTime = tick * 2.0;
            harness.Service.FlushToNow();
            backend.Authorize(backend.Submitted[0].RequestedTonnes, backend.Submitted[0].RequestedTonnes);
            harness.Clock.UniversalTime = tick * 3.0;
            harness.Service.FlushToNow();
            TerminalActivitySnapshot first = harness.Service.GetSnapshot().Terminals
                .Single(item => item.Handle.Equals(harness.ExporterHandle)).LastActivity;
            Near(tick, first.ElapsedUniversalTime);

            harness.Clock.UniversalTime = tick * 4.0;
            harness.Service.FlushToNow();
            harness.Clock.UniversalTime = tick * 5.0;
            harness.Service.FlushToNow();
            backend.Authorize(backend.Submitted[backend.Submitted.Count - 1].RequestedTonnes,
                backend.Submitted[backend.Submitted.Count - 1].RequestedTonnes);
            harness.Clock.UniversalTime = tick * 6.0;
            harness.Service.FlushToNow();
            TerminalActivitySnapshot delayed = harness.Service.GetSnapshot().Terminals
                .Single(item => item.Handle.Equals(harness.ExporterHandle)).LastActivity;
            Near(tick * 3.0, delayed.ElapsedUniversalTime);
        }

        private static void HysteresisSurvivesThroughputLimitedTicks()
        {
            Harness harness = Harness.Pair(0.0, Day / 10.0, loadedExporter: true, loadedImporter: true, policyMargin: 0.20);
            harness.Service.FlushToNow();
            for (int tick = 2; tick <= 9; tick++)
            {
                harness.Clock.UniversalTime = Day * tick / 10.0;
                harness.Service.FlushToNow();
            }

            Near(1.0, harness.Resource("Ore").Amount);
            Near(9.0, harness.ImporterResource("Ore").Amount);
            TerminalSnapshot insideBandExporter = harness.Service.GetSnapshot().Terminals.Single(item => item.Handle.Equals(harness.ExporterHandle));
            Equal("offering", insideBandExporter.Resources.Single(item => item.ResourceName == "Ore").ExchangeStateCode);

            harness.Clock.UniversalTime = Day;
            harness.Service.FlushToNow();
            Near(0.0, harness.Resource("Ore").Amount);
            Near(10.0, harness.ImporterResource("Ore").Amount);
            TerminalSnapshot finalExporter = harness.Service.GetSnapshot().Terminals.Single(item => item.Handle.Equals(harness.ExporterHandle));
            Equal("fulfilled", finalExporter.Resources.Single(item => item.ResourceName == "Ore").ExchangeStateCode);
        }

        private static void TerminalOnlySoiVisible()
        {
            Harness harness = Harness.SingleExporter(50.0, 50.0, policy: null, includePolicy: false);
            harness.Service.FlushToNow();
            Equal(1, harness.Service.GetSnapshot().Sois.Count);
            Equal("inactive", harness.Service.GetSnapshot().Terminals.Single().Resources.Single(item => item.ResourceName == "Ore").ExchangeStateCode);
        }

        private static void BothEndpointInvalidation()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true);
            harness.Service.FlushToNow();
            Equal(2, harness.Invalidator.Calls);
        }

        private static void PurgeFailureFailsClosed()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: false);
            harness.Invalidator.Throw = true;
            harness.Service.FlushToNow();
            Equal(2, harness.Invalidator.Calls);
            False(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
            Equal("resource-cache-purge-failed", harness.Service.GetSnapshot().RuntimeStatus.AdapterStatusCode);
        }

        private static void OrdinaryMutationFailureIsConservative()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true, importerThrows: true);
            harness.Service.FlushToNow();
            Equal(2, harness.Invalidator.Calls);
            True(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
            Near(10.0, harness.Resource("Ore").Amount);
            Near(0.0, harness.ImporterResource("Ore").Amount);
            TerminalResourceSnapshot failedResource = harness.Service.GetSnapshot().Terminals
                .Single(item => item.Handle.Equals(harness.ImporterHandle))
                .Resources.Single(item => item.ResourceName == "Ore");
            Equal("importer-resource-addition-failed", failedResource.ExchangeStateCode);
            RuntimeDiagnosticSnapshot diagnostic = harness.Service.Diagnostics
                .Single(item => item.Code.StartsWith("exchange-failure:", StringComparison.Ordinal));
            True(diagnostic.Message.IndexOf("body=Mun", StringComparison.Ordinal) >= 0);
            True(diagnostic.Message.IndexOf("resource=Ore", StringComparison.Ordinal) >= 0);
            True(diagnostic.Message.IndexOf("exporter=Depot 1", StringComparison.Ordinal) >= 0);
            True(diagnostic.Message.IndexOf("importer=Depot 2", StringComparison.Ordinal) >= 0);
            True(diagnostic.Message.IndexOf("reason=importer-resource-addition-failed", StringComparison.Ordinal) >= 0);
            True(diagnostic.Message.IndexOf("detail=InvalidOperationException: setter", StringComparison.Ordinal) >= 0);

            Harness purge = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true, importerThrows: true);
            purge.Invalidator.Throw = true;
            purge.Service.FlushToNow();
            Equal(2, purge.Invalidator.Calls);
            Equal("resource-cache-purge-failed", purge.Service.GetSnapshot().RuntimeStatus.AdapterStatusCode);
        }

        private static void RollbackFailureFailsClosed()
        {
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true, importerThrows: true, exporterRollbackThrows: true);
            harness.Service.FlushToNow();
            False(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
            Equal("rollback-failed", harness.Service.GetSnapshot().RuntimeStatus.AdapterStatusCode);
            False(harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0)).Success);
            ValidationResult result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("rollback-failed", result.ErrorCode);
        }

        private static void InvalidUtBlocksCommands()
        {
            Harness harness = Harness.SingleExporter(5.0, double.NaN);
            False(harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0)).Success);
            ValidationResult result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("invalid-universal-time", result.ErrorCode);
            Equal(0, harness.PolicyWrites.Count);
        }

        private static void DiscoveryUnavailablePreservesBaseline()
        {
            Harness harness = Harness.SingleExporter(5.0, 100.0);
            harness.Discovery.IsReady = false;
            harness.Service.FlushToNow();
            Equal(5.0, harness.State.LastProcessedUt);
            Equal("discovery-unavailable", harness.Service.GetSnapshot().RuntimeStatus.AdapterStatusCode);
            False(harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0)).Success);
            ValidationResult result = harness.Service.SetResourcePolicy(harness.ExporterHandle, new ResourcePolicyUpdate("Ore", ResourceRole.Export, 0.0));
            False(result.Success);
            Equal("discovery-unavailable", result.ErrorCode);
        }

        private static void StateSerializerSafety()
        {
            var empty = new ConfigNode("SCENARIO");
            empty.AddValue("lastProcessedUT", "12.5");
            ExchangeStateLoadResult emptyResult = ExchangeStateSerializer.Load(empty);
            True(emptyResult.Supported);
            var saved = empty.CreateCopy();
            ExchangeStateSerializer.Save(saved, emptyResult.LastProcessedUt);
            Equal("2", saved.GetValue("version"));
            Equal(0, saved.GetNodes("BODY").Length);
            Equal(0, saved.GetNodes("RESOURCE").Length);

            var legacy = new ConfigNode("SCENARIO");
            ConfigNode body = legacy.AddNode("BODY");
            body.AddValue("name", "Mun");
            ConfigNode resource = body.AddNode("RESOURCE");
            resource.AddValue("name", "Ore");
            resource.AddValue("amount", "2");
            ExchangeStateLoadResult legacyResult = ExchangeStateSerializer.Load(legacy);
            False(legacyResult.Supported);
            Equal("legacy-broker-balance", legacyResult.ErrorCode);
            True(legacyResult.RawNode != null);

            var future = new ConfigNode("SCENARIO");
            future.AddValue("version", "99");
            ExchangeStateLoadResult futureResult = ExchangeStateSerializer.Load(future);
            False(futureResult.Supported);
            Equal("unsupported-schema-version", futureResult.ErrorCode);
        }

        private static void ExchangeLoggingIsBounded()
        {
            var messages = new List<string>();
            Harness harness = Harness.Pair(0.0, Day, loadedExporter: true, loadedImporter: true, info: messages.Add);
            harness.Service.FlushToNow();
            Equal(1, messages.Count);
            True(messages[0].IndexOf("10 t", StringComparison.Ordinal) >= 0);
            harness.Clock.UniversalTime = Day + 1.0;
            harness.WallTime = 1.0;
            ResetPairAmounts(harness);
            harness.Service.FlushToNow();
            Equal(1, messages.Count);
            harness.Clock.UniversalTime = Day + 2.0;
            harness.WallTime = 11.0;
            ResetPairAmounts(harness);
            harness.Service.FlushToNow();
            Equal(2, messages.Count);
            True(messages[1].IndexOf(" t", StringComparison.Ordinal) >= 0);
        }

        private static void ResetPairAmounts(Harness harness)
        {
            harness.Resource("Ore").Amount = 10.0;
            harness.ImporterResource("Ore").Amount = 0.0;
        }

        private static void ToolbarSelectsTextureOverload()
        {
            System.Reflection.MethodInfo method = DepotLinkUiController.SelectLauncherAddMethod(typeof(ApplicationLauncher).GetMethods());
            True(method != null);
            True(method.GetParameters()[7].ParameterType.IsAssignableFrom(typeof(UnityEngine.Texture2D)));
        }

        private static void RegisteredDeferredBackendSettlesThroughRuntime()
        {
            DeferredElectricChargeBackendRegistry.Clear();
            var backend = new FakeDeferredBackend(true);
            True(DeferredElectricChargeBackendRegistry.Register(backend));
            try
            {
                Harness harness = Harness.Pair(0.0, Day, true, true,
                    exporterElectricCharge: 0.0, importerElectricCharge: 0.0,
                    exporterElectricChargePerTon: 1.0, importerElectricChargePerTon: 1.0);
                harness.Service.FlushToNow();
                Near(10.0, harness.Resource("Ore").Amount);
                backend.Authorize(10.0, 10.0);
                harness.Clock.UniversalTime = Day + 1.0;
                harness.Service.FlushToNow();
                Near(0.0, harness.Resource("Ore").Amount);
                Near(10.0, harness.ImporterResource("Ore").Amount);
            }
            finally { DeferredElectricChargeBackendRegistry.Clear(); }
        }

        private static void RegisteredNotReadyDeferredBackendFailsClosed()
        {
            DeferredElectricChargeBackendRegistry.Clear();
            var backend = new FakeDeferredBackend(false);
            True(DeferredElectricChargeBackendRegistry.Register(backend));
            try
            {
                Harness harness = Harness.Pair(0.0, Day, true, true);
                harness.Service.FlushToNow();
                Near(10.0, harness.Resource("Ore").Amount);
                Equal("not-ready", harness.Service.GetSnapshot().RuntimeStatus.BackendStatusCode);
                False(harness.Service.GetSnapshot().RuntimeStatus.MutationsEnabled);
            }
            finally { DeferredElectricChargeBackendRegistry.Clear(); }
        }

        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures++; Console.WriteLine("FAIL " + name + ": " + exception.Message); }
        }

        private static void True(bool value) { if (!value) throw new InvalidOperationException("Expected true."); }
        private static void False(bool value) { if (value) throw new InvalidOperationException("Expected false."); }
        private static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("Expected " + expected + " but was " + actual + "."); }
        private static void Near(double expected, double actual, double tolerance = 1e-9) { if (Math.Abs(expected - actual) > tolerance * Math.Max(1.0, Math.Abs(expected))) throw new InvalidOperationException("Expected " + expected + " but was " + actual + "."); }
        private static bool IsFiniteNonNegative(double value) { return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0; }

        private sealed class FakeDeferredBackend : IDeferredElectricChargeBackend
        {
            private readonly Queue<DeferredElectricChargeAuthorization> completed = new Queue<DeferredElectricChargeAuthorization>();
            internal readonly List<DeferredElectricChargeRequest> Submitted = new List<DeferredElectricChargeRequest>();
            private readonly bool ready;
            internal FakeDeferredBackend(bool ready) { this.ready = ready; }
            public bool Ready { get { return ready; } }
            public SettlementBackendState State { get { return ready ? SettlementBackendState.Ready : SettlementBackendState.NotReady; } }
            public string StatusCode { get { return ready ? "ready" : "not-ready"; } }
            public void Reset() { Submitted.Clear(); completed.Clear(); }
            public bool Submit(DeferredElectricChargeRequest request) { if (!ready) return false; Submitted.Add(request); return true; }
            public IReadOnlyList<DeferredElectricChargeAuthorization> DrainAuthorizations()
            {
                var result = new List<DeferredElectricChargeAuthorization>();
                while (completed.Count > 0) result.Add(completed.Dequeue());
                return result.AsReadOnly();
            }
            internal void Authorize(double exporter, double importer)
            {
                DeferredElectricChargeRequest request = Submitted[Submitted.Count - 1];
                completed.Enqueue(new DeferredElectricChargeAuthorization(request.Token, exporter, importer, DeferredAuthorizationStatus.Fulfilled));
            }
        }

        private sealed class Harness
        {
            private readonly TestTank exporterOre;
            private readonly TestTank importerOre;
            internal readonly State State;
            internal readonly Clock Clock;
            internal readonly Discovery Discovery;
            internal readonly Invalidator Invalidator;
            internal readonly DepotLinkRuntimeService Service;
            internal readonly TerminalHandle ExporterHandle;
            internal readonly TerminalHandle ImporterHandle;
            private readonly Recorder recorder;
            internal List<ResourcePolicyUpdate> PolicyWrites => recorder.PolicyWrites;
            internal string LastClearedResource => recorder.LastClearedResource;
            internal int ClearWrites => recorder.ClearWrites;
            internal double WallTime;

            private Harness(
                RuntimeTerminal exporter,
                RuntimeTerminal importer,
                TestTank exporterOre,
                TestTank importerOre,
                double lastUt,
                double now,
                ResourceCacheAdapterState adapterState,
                bool invalidatorThrows,
                Action<string> info,
                Recorder recorder,
                IDeferredElectricChargeBackend backend)
            {
                this.exporterOre = exporterOre;
                this.importerOre = importerOre;
                this.recorder = recorder;
                ExporterHandle = exporter.Input.Handle;
                ImporterHandle = importer == null ? default(TerminalHandle) : importer.Input.Handle;
                State = new State { LastProcessedUt = lastUt };
                Clock = new Clock { UniversalTime = now };
                Invalidator = new Invalidator { Throw = invalidatorThrows };
                Discovery = new Discovery(new[] { exporter }.Concat(importer == null ? new RuntimeTerminal[0] : new[] { importer }));
                Service = new DepotLinkRuntimeService(
                    Clock,
                    new StateProvider(State),
                    Discovery,
                    Invalidator,
                    adapterState,
                    adapterState == ResourceCacheAdapterState.BindingFailed ? "binding-failed" : "not-present",
                    info ?? (_ => { }),
                    _ => { },
                    _ => { },
                    () => WallTime,
                    new RuntimeSessionSafety(),
                    backend);
            }

            internal static Harness SingleExporter(double lastUt, double now, ResourcePolicy policy = null, bool includePolicy = true)
            {
                var ore = new TestTank("Ore", 10.0, 10.0, true);
                return Create(ore, null, lastUt, now, includePolicy ? policy ?? ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) : null, null, true, true, false, false, null);
            }

            internal static Harness SingleExporterDisabled(double lastUt, double now)
            {
                var ore = new TestTank("Ore", 10.0, 10.0, true);
                return Create(ore, null, lastUt, now, ResourcePolicy.Create("Ore", ResourceRole.Export, 0.37), null, true, true, false, false, null, null, false);
            }

            internal static Harness SingleExporterWithInvalidPresentation(double lastUt, double now)
            {
                var ore = new TestTank("Ore", -1.0, 10.0, true);
                RuntimeResourceView view = KspRuntimeResourceViewFactory.Create("Ore", -1.0, 10.0, -1.0, 10.0,
                    KspResourceDefinitionFactory.Create("Ore", 1.0, ResourceTransferMode.PUMP, false));
                return Create(ore, null, lastUt, now, ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), null, true, true, false, false, null, view);
            }

            internal static Harness Pair(double lastUt, double now, bool loadedExporter, bool loadedImporter, bool sameHandle = false, bool importerThrows = false, bool exporterRollbackThrows = false, Action<string> info = null, double policyMargin = ResourcePolicy.DefaultMarginPercent, double exporterElectricCharge = 100.0, double importerElectricCharge = 100.0, double exporterElectricChargePerTon = 0.0, double importerElectricChargePerTon = 0.0, double throughputTonsPerDay = 10.0, IDeferredElectricChargeBackend backend = null)
            {
                var exporterOre = new TestTank("Ore", 10.0, 10.0, true);
                var importerOre = new TestTank("Ore", 0.0, 10.0, true) { ThrowsRemaining = importerThrows ? 1 : 0 };
                if (exporterRollbackThrows)
                {
                    exporterOre.ThrowOnValue = 10.0;
                    exporterOre.ThrowOnValueRemaining = 1;
                }
                return Create(exporterOre, importerOre, lastUt, now,
                    ResourcePolicy.Create("Ore", ResourceRole.Export, ResourcePolicy.ExportDefaultTargetPercent, policyMargin),
                    ResourcePolicy.Create("Ore", ResourceRole.Import, ResourcePolicy.ImportDefaultTargetPercent, policyMargin),
                    loadedExporter, loadedImporter, sameHandle, false, info, null, true,
                    exporterElectricCharge, importerElectricCharge,
                    exporterElectricChargePerTon, importerElectricChargePerTon, throughputTonsPerDay, backend);
            }

            private static Harness Create(TestTank exporterOre, TestTank importerOre, double lastUt, double now, ResourcePolicy exporterPolicy, ResourcePolicy importerPolicy, bool loadedExporter, bool loadedImporter, bool sameHandle, bool invalidatorThrows, Action<string> info, RuntimeResourceView exporterOreView = null, bool exporterEnabled = true, double exporterElectricCharge = 100.0, double importerElectricCharge = 100.0, double exporterElectricChargePerTon = 0.0, double importerElectricChargePerTon = 0.0, double throughputTonsPerDay = 10.0, IDeferredElectricChargeBackend backend = null)
            {
                TerminalHandle exporterHandle = Handle(1);
                TerminalHandle importerHandle = sameHandle ? exporterHandle : Handle(2);
                var exporterEc = new TestTank("ElectricCharge", exporterElectricCharge, 100.0, true);
                var importerEc = new TestTank("ElectricCharge", importerElectricCharge, 100.0, true);
                var recorder = new Recorder();
                RuntimeTerminal exporter = Terminal(exporterHandle, "Mun", exporterOre, exporterEc, exporterPolicy, loadedExporter, new object(), recorder, exporterOreView, exporterEnabled, exporterElectricChargePerTon, throughputTonsPerDay);
                RuntimeTerminal importer = importerOre == null ? null : Terminal(importerHandle, "Mun", importerOre, importerEc, importerPolicy, loadedImporter, new object(), recorder, null, true, importerElectricChargePerTon, throughputTonsPerDay);
                return new Harness(exporter, importer, exporterOre, importerOre, lastUt, now, ResourceCacheAdapterState.NotPresent, invalidatorThrows, info, recorder, backend);
            }

            private static RuntimeTerminal Terminal(TerminalHandle handle, string body, TestTank resource, TestTank ec, ResourcePolicy policy, bool loaded, object key, Recorder recorder, RuntimeResourceView resourceView = null, bool terminalEnabled = true, double electricChargePerTon = 0.0, double throughputTonsPerDay = 10.0)
            {
                var tanks = new List<IResourceTank> { resource, ec };
                IVesselResourcePort port = loaded ? (IVesselResourcePort)new LoadedVesselResourcePort(tanks) : new UnloadedVesselResourcePort(tanks);
                var policies = policy == null ? new ResourcePolicy[0] : new[] { policy };
                var input = new ExchangeTerminalTickInput(handle, body, "Depot " + handle.PartPersistentId, terminalEnabled, NormalizedVesselType.Base, NormalizedSituation.Landed, 0.0, 0.0, true, true, throughputTonsPerDay, electricChargePerTon, port, policies);
                var views = new[]
                {
                    resourceView ?? new RuntimeResourceView("Ore", resource.FlowState ? resource.Amount : 0.0, resource.FlowState ? resource.MaxAmount : 0.0, resource.Amount, resource.MaxAmount, 1.0, resource.FlowState, resource.FlowState ? "ok" : "locked"),
                    new RuntimeResourceView("ElectricCharge", ec.Amount, ec.MaxAmount, ec.Amount, ec.MaxAmount, false, "blacklisted")
                };
                return new RuntimeTerminal(input, TerminalLocationKind.Surface, "landed", views, key,
                    update => { recorder.PolicyWrites.Add(update); return ValidationResult.Ok(); },
                    resourceName => { recorder.ClearWrites++; recorder.LastClearedResource = resourceName; return ValidationResult.Ok(); },
                    invalidator => { if (loaded) invalidator.Invalidate((Vessel)null); else invalidator.Invalidate((ProtoVessel)null); });
            }

            internal RuntimeTerminal CreateImporter(int id, bool loaded, string bodyName = "Mun")
            {
                var ore = new TestTank("Ore", 0.0, 10.0, true);
                var ec = new TestTank("ElectricCharge", 100.0, 100.0, true);
                return Terminal(Handle(id), bodyName, ore, ec, ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), loaded, new object(), new Recorder());
            }

            private sealed class Recorder
            {
                internal readonly List<ResourcePolicyUpdate> PolicyWrites = new List<ResourcePolicyUpdate>();
                internal string LastClearedResource;
                internal int ClearWrites;
            }

            internal TestTank Resource(string resourceName) { return exporterOre; }
            internal TestTank ImporterResource(string resourceName) { return importerOre; }

            private static TerminalHandle Handle(int id)
            {
                byte[] bytes = new byte[16];
                BitConverter.GetBytes(id).CopyTo(bytes, 0);
                return new TerminalHandle(new Guid(bytes), (uint)id);
            }
        }

        private sealed class State : IRuntimeState
        {
            public double LastProcessedUt { get; set; }
            public bool MutationEnabled { get; set; } = true;
            public bool IsLoaded { get; set; } = true;
            public string StateErrorCode { get; set; }
        }

        private sealed class StateProvider : IRuntimeStateProvider
        {
            private readonly State state;
            internal StateProvider(State state) { this.state = state; }
            public IRuntimeState Current => state;
        }

        private sealed class Clock : IClock
        {
            public double UniversalTime { get; set; }
        }

        private sealed class Discovery : ITerminalDiscovery
        {
            internal Discovery(IEnumerable<RuntimeTerminal> terminals) { Terminals = new List<RuntimeTerminal>(terminals); }
            public bool IsReady { get; set; } = true;
            public List<RuntimeTerminal> Terminals { get; }
            public IReadOnlyList<RuntimeTerminal> Discover() => Terminals.AsReadOnly();
            public IReadOnlyList<ResourceDefinition> ResourceDefinitions { get; } = new[]
            {
                new ResourceDefinition("Ore", 1.0, true),
                new ResourceDefinition("Water", 1.0, true),
                new ResourceDefinition("ElectricCharge", 0.0, false)
            };
        }

        private sealed class Invalidator : IResourceCacheInvalidator
        {
            public int Calls;
            public bool Throw;
            public void Invalidate(Vessel vessel) { Calls++; if (Throw) throw new InvalidOperationException("purge"); }
            public void Invalidate(ProtoVessel vessel) { Calls++; if (Throw) throw new InvalidOperationException("purge"); }
        }

        private sealed class TestTank : IResourceTank
        {
            private double amount;
            internal TestTank(string resourceName, double amount, double maxAmount, bool flowState) { ResourceName = resourceName; this.amount = amount; MaxAmount = maxAmount; FlowState = flowState; }
            public string ResourceName { get; }
            public double Amount
            {
                get { return amount; }
                set
                {
                    if (ThrowsRemaining > 0) { ThrowsRemaining--; throw new InvalidOperationException("setter"); }
                    if (ThrowOnValueRemaining > 0 && Math.Abs(value - ThrowOnValue) < 1e-9) { ThrowOnValueRemaining--; throw new InvalidOperationException("rollback"); }
                    amount = value;
                }
            }
            public double MaxAmount { get; }
            public bool FlowState { get; }
            internal int ThrowsRemaining { get; set; }
            internal double ThrowOnValue { get; set; }
            internal int ThrowOnValueRemaining { get; set; }
        }

        private sealed class StackMember : ITerminalStackCandidate
        {
            internal StackMember(Guid vesselId, uint partId, double throughputTonsPerDay)
            {
                VesselId = vesselId;
                PartId = partId;
                ThroughputTonsPerDay = throughputTonsPerDay;
            }

            public Guid VesselId { get; }
            public uint PartId { get; }
            public double ThroughputTonsPerDay { get; }
        }
    }
}

namespace KERBALISM
{
    public static class ResourceCache
    {
        public static void Purge(Vessel vessel) { }
        public static void Purge(ProtoVessel vessel) { }
    }
}
