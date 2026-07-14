using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Resources;
using DepotLink.Transactions;

namespace DepotLink.Core.Tests
{
    internal static class Program
    {
        private const double Day = 21600.0;
        private static int failures;

        private static int Main()
        {
            Run("elapsed guards prevent exchange", ElapsedGuardsPreventExchange);
            Run("eligibility and transaction codes", EligibilityAndTransactionCodes);
            Run("exchange policy boundaries", ExchangePolicyBoundaries);
            Run("exchange paired conservation", ExchangePairedConservation);
            Run("exchange no counterpart is unfulfilled", ExchangeNoCounterpartIsUnfulfilled);
            Run("exchange proportional fairness and determinism", ExchangeProportionalFairnessAndDeterminism);
            Run("exchange SOI and self match isolation", ExchangeSoiAndSelfMatchIsolation);
            Run("exchange shared budget and unmatched resource", ExchangeSharedBudgetAndUnmatchedResource);
            Run("exchange multiple resources share terminal budget", TerminalBudgetAndElectricChargeAreShared);
            Run("exchange shared electric-charge budget across resources", ExchangeSharedElectricChargeBudgetAcrossResources);
            Run("exchange smaller offer is bounded", ExchangeSmallerOfferIsBounded);
            Run("exchange eligibility and resource guards", ExchangeEligibilityAndResourceGuards);
            Run("exchange throughput and electric charge ceilings", ExchangeThroughputAndElectricChargeCeilings);
            Run("stacked terminal throughput scales linearly", StackedTerminalThroughputScalesLinearly);
            Run("exchange exporter mutation failure rolls both back", ExchangeExporterMutationFailureRollsBothBack);
            Run("resource port returns observed delta", ResourcePortReturnsObservedDelta);
            Run("resource port stops within-tolerance residual mutations", ResourcePortStopsWithinToleranceResidualMutations);
            Run("exchange rejects unobservable extreme mutation", ExchangeRejectsUnobservableExtremeMutation);
            Run("exchange mutation failure reasons", ExchangeMutationFailureReasons);
            Run("exchange mutation rollback classifications", ExchangeMutationRollbackClassifications);
            Run("exchange aborts after rollback failure", ExchangeAbortsAfterRollbackFailure);
            Run("exchange randomized conservation", ExchangeRandomizedConservation);
            Run("deferred planner ignores stored electric charge cap", DeferredPlannerIgnoresStoredElectricChargeCap);
            Run("deferred settlement waits then commits authorized payload", DeferredSettlementWaitsThenCommits);
            Run("deferred settlement accrues delayed throughput and caps current cargo", DeferredSettlementAccruesDelayedThroughput);
            Run("deferred partial authorization curtails payload and reports EC", DeferredPartialAuthorizationCurtailsPayload);
            Run("deferred reset discards pending work", DeferredResetDiscardsPending);
            Run("deferred endpoint relocation uses current handles", DeferredEndpointRelocationUsesCurrentHandles);
            Run("deferred missing endpoint identity does not commit", DeferredMissingEndpointIdentityDoesNotCommit);
            Run("deferred ambiguous endpoint identity does not commit", DeferredAmbiguousEndpointIdentityDoesNotCommit);
            Run("deferred multi-resource rotation avoids starvation", DeferredMultiResourceRotationAvoidsStarvation);
            Run("deferred rollback failure aborts pending work", DeferredRollbackFailureAbortsPendingWork);

            Console.WriteLine(failures == 0 ? "DepotLink core tests passed." : failures + " DepotLink core test(s) failed.");
            return failures == 0 ? 0 : 1;
        }

        private static void ElapsedGuardsPreventExchange()
        {
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0));
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), Tank("Ore", 0.0, 10.0));
            foreach (ExchangeTickInput input in new[]
            {
                new ExchangeTickInput(false, Day, new[] { exporter, importer }, Definitions()),
                new ExchangeTickInput(true, 0.0, new[] { exporter, importer }, Definitions()),
                new ExchangeTickInput(true, -1.0, new[] { exporter, importer }, Definitions()),
                new ExchangeTickInput(true, double.NaN, new[] { exporter, importer }, Definitions()),
                new ExchangeTickInput(true, double.PositiveInfinity, new[] { exporter, importer }, Definitions())
            })
            {
                ExchangePlan plan = new ExchangePlanner().Plan(input);
                Equal(0, plan.Exchanges.Count);
            }

            ExchangePlan valid = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions()));
            Equal(1, valid.Exchanges.Count);
        }

        private static void EligibilityAndTransactionCodes()
        {
            var codes = new Dictionary<EligibilityCode, string>
            {
                { EligibilityCode.Eligible, "eligible" },
                { EligibilityCode.TerminalDisabled, "terminal-disabled" },
                { EligibilityCode.DuplicateTerminalHandle, "duplicate-terminal-handle" },
                { EligibilityCode.InvalidVesselType, "invalid-vessel-type" },
                { EligibilityCode.InvalidSituation, "invalid-situation" },
                { EligibilityCode.UnstableOrbit, "unstable-orbit" },
                { EligibilityCode.BodyDisabled, "body-disabled" },
                { EligibilityCode.InvalidPolicy, "invalid-policy" },
                { EligibilityCode.InvalidThroughput, "invalid-throughput" },
                { EligibilityCode.MissingResourcePort, "missing-resource-port" }
            };
            Equal(Enum.GetValues(typeof(EligibilityCode)).Length, codes.Count);
            foreach (KeyValuePair<EligibilityCode, string> item in codes)
                Equal(item.Value, TransactionCode.Eligibility(item.Key));

            ExchangeTerminalTickInput disabled = Terminal(1, "Mun", true, ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0));
            True(EligibilityEvaluator.Evaluate(disabled).Eligible);
            ExchangeTerminalTickInput invalid = Terminal(2, "Mun", false, ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0));
            Equal(EligibilityCode.TerminalDisabled, EligibilityEvaluator.Evaluate(invalid).Code);
        }

        private static void ExchangePolicyBoundaries()
        {
            ResourceDefinition valid = new ResourceDefinition("Ore", 0.01, true);
            Equal("ok", valid.TransferStatusCode);
            True(valid.IsTransferEligible);
            Equal("invalid-density", new ResourceDefinition("Ore", 0.0, true).TransferStatusCode);
            Equal("transfer-disabled", new ResourceDefinition("Ore", 0.01, false).TransferStatusCode);
            Equal("blacklisted", new ResourceDefinition("ElectricCharge", 1.0, true).TransferStatusCode);
            False(EligibilityEvaluator.IsResourceEligible(valid, new ResourceInventory("Ore", 1.0, 0.0)));

            ResourcePolicyEvaluation import = ResourcePolicyEvaluator.Evaluate(ResourcePolicy.Create("Ore", ResourceRole.Import, 0.5), new ResourceInventory("Ore", 20.0, 100.0));
            ResourcePolicyEvaluation export = ResourcePolicyEvaluator.Evaluate(ResourcePolicy.Create("Ore", ResourceRole.Export, 0.5), new ResourceInventory("Ore", 80.0, 100.0));
            Equal(30.0, import.RequestedUnits);
            Equal(30.0, export.RequestedUnits);
            Equal("requesting", import.StateCode);
            Equal("offering", export.StateCode);
            Equal("fulfilled", ResourcePolicyEvaluator.Evaluate(ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), new ResourceInventory("Ore", 100.0, 100.0)).StateCode);

            const double aggregateCapacity = 82944.0;
            ResourcePolicyEvaluation roundedImport = ResourcePolicyEvaluator.Evaluate(
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Import),
                new ResourceInventory("Ore", 82943.999999999985, aggregateCapacity),
                true);
            Equal(0.0, roundedImport.RequestedUnits);
            Equal("fulfilled", roundedImport.StateCode);
            False(roundedImport.IsActive);
            ResourcePolicyEvaluation roundedExport = ResourcePolicyEvaluator.Evaluate(
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Export),
                new ResourceInventory("Ore", 1e-11, aggregateCapacity),
                true);
            Equal(0.0, roundedExport.RequestedUnits);
            False(roundedExport.IsActive);
            True(ResourcePolicyEvaluator.Evaluate(
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Import),
                new ResourceInventory("Ore", aggregateCapacity - 0.001, aggregateCapacity),
                true).RequestedUnits > 0.0);

            ResourcePolicy marginImport = ResourcePolicy.Create("Ore", ResourceRole.Import, 0.5, 0.1);
            ResourcePolicyEvaluation insideImport = ResourcePolicyEvaluator.Evaluate(marginImport, new ResourceInventory("Ore", 45.0, 100.0));
            Equal(0.0, insideImport.RequestedUnits);
            False(insideImport.IsActive);
            ResourcePolicyEvaluation wakeImport = ResourcePolicyEvaluator.Evaluate(marginImport, new ResourceInventory("Ore", 39.0, 100.0));
            Equal(11.0, wakeImport.RequestedUnits);
            True(wakeImport.IsActive);
            ResourcePolicyEvaluation activeImport = ResourcePolicyEvaluator.Evaluate(marginImport, new ResourceInventory("Ore", 45.0, 100.0), true);
            Equal(5.0, activeImport.RequestedUnits);
            True(activeImport.IsActive);
            False(ResourcePolicyEvaluator.Evaluate(marginImport, new ResourceInventory("Ore", 50.0, 100.0), true).IsActive);

            ResourcePolicy marginExport = ResourcePolicy.Create("Ore", ResourceRole.Export, 0.5, 0.1);
            False(ResourcePolicyEvaluator.Evaluate(marginExport, new ResourceInventory("Ore", 55.0, 100.0)).IsActive);
            ResourcePolicyEvaluation wakeExport = ResourcePolicyEvaluator.Evaluate(marginExport, new ResourceInventory("Ore", 61.0, 100.0));
            Equal(11.0, wakeExport.RequestedUnits);
            True(wakeExport.IsActive);
            Equal(5.0, ResourcePolicyEvaluator.Evaluate(marginExport, new ResourceInventory("Ore", 55.0, 100.0), true).RequestedUnits);
            False(ResourcePolicyEvaluator.Evaluate(marginExport, new ResourceInventory("Ore", 50.0, 100.0), true).IsActive);

            ResourcePolicy zeroMargin = ResourcePolicy.Create("Ore", ResourceRole.Import, 0.5, 0.0);
            False(ResourcePolicyEvaluator.Evaluate(zeroMargin, new ResourceInventory("Ore", 50.0, 100.0)).IsActive);
            True(ResourcePolicyEvaluator.Evaluate(zeroMargin, new ResourceInventory("Ore", 49.0, 100.0)).IsActive);
        }

        private static void ExchangePairedConservation()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importerOre);
            ExchangePlan plan = Plan(Day, exporter, importer);
            Near(10.0, plan.Exchanges.Sum(item => item.PlannedUnits));
            ExchangeTickResult result = new ExchangeCommitter().Commit(plan);
            Near(10.0, result.Exchanges.Sum(item => item.ActualUnits));
            Near(0.0, exporterOre.Amount);
            Near(10.0, importerOre.Amount);
            Near(10.0, exporterOre.Amount + importerOre.Amount);
        }

        private static void ExchangeNoCounterpartIsUnfulfilled()
        {
            TestTank offer = Tank("Ore", 10.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), offer);
            ExchangePlan unmatched = Plan(Day, exporter);
            Equal(0, unmatched.Exchanges.Count);
            Near(10.0, offer.Amount);

            TestTank importTank = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Minmus", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importTank);
            ExchangePlan isolated = Plan(Day, exporter, importer);
            Equal(0, isolated.Exchanges.Count);
            Near(10.0, offer.Amount);

            ExchangeTerminalTickInput self = Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importTank);
            Equal(0, Plan(Day, exporter, self).Exchanges.Count);
        }

        private static void ExchangeProportionalFairnessAndDeterminism()
        {
            ExchangeTerminalTickInput first = Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0), throughput: 10.0);
            ExchangeTerminalTickInput second = Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0), throughput: 10.0);
            ExchangeTerminalTickInput importer = Terminal(3, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), Tank("Ore", 0.0, 10.0), throughput: 10.0);
            ExchangePlan forward = Plan(Day, first, second, importer);
            ExchangePlan reverse = Plan(Day, importer, second, first);
            Near(10.0, forward.Exchanges.Sum(item => item.PlannedUnits));
            Equal(Signature(forward), Signature(reverse));
        }

        private static void ExchangeSoiAndSelfMatchIsolation()
        {
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(Tank("Ore", 10.0, 10.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) });
            ExchangeTerminalTickInput otherBodyImporter = Terminal(2, "Minmus", Port(Tank("Ore", 0.0, 10.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) });
            Equal(0, Plan(Day, exporter, otherBodyImporter).Exchanges.Count);

            TerminalHandle sharedHandle = Handle(20);
            ExchangeTerminalTickInput selfExporter = Terminal(sharedHandle, "Mun", "Self export",
                Port(Tank("Ore", 10.0, 10.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) });
            ExchangeTerminalTickInput selfImporter = Terminal(sharedHandle, "Mun", "Self import",
                Port(Tank("Ore", 0.0, 10.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) });
            ExchangePlan self = Plan(Day, selfExporter, selfImporter);
            Equal(0, self.Exchanges.Count);
            True(self.Terminals.All(item => item.Eligibility.Code == EligibilityCode.DuplicateTerminalHandle));
        }

        private static void ExchangeSharedBudgetAndUnmatchedResource()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank exporterWater = Tank("Water", 10.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", new[]
            {
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Export),
                ResourcePolicy.CreateDefault("Water", ResourceRole.Export)
            }, exporterOre, exporterWater, Tank("ElectricCharge", 100.0, 100.0), throughput: 10.0);
            ExchangeTerminalTickInput waterImporter = Terminal(2, "Mun", Port(Tank("Water", 0.0, 10.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Water", ResourceRole.Import) }, throughput: 10.0);
            ExchangePlan plan = Plan(Day, new[] { new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("Water", 1.0, true) }, exporter, waterImporter);
            Near(10.0, plan.Markets.Single(item => item.ResourceName == "Water").MatchedUnits);
            Near(0.0, plan.Markets.Single(item => item.ResourceName == "Ore").MatchedUnits);
            Near(10.0, plan.Intents.Where(item => item.Handle.Equals(exporter.Handle)).Sum(item => item.PlannedTonnes));
            Near(10.0, plan.Intents.Single(item => item.ResourceName == "Ore").RequestedUnits);
        }

        private static void ExchangeSharedElectricChargeBudgetAcrossResources()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank exporterWater = Tank("Water", 10.0, 10.0);
            TestTank exporterEc = Tank("ElectricCharge", 10.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, exporterWater, exporterEc), new[]
            {
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Export),
                ResourcePolicy.CreateDefault("Water", ResourceRole.Export)
            }, throughput: 20.0, electricChargePerTon: 1.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            TestTank importerWater = Tank("Water", 0.0, 10.0);
            ExchangeTerminalTickInput oreImporter = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, throughput: 20.0);
            ExchangeTerminalTickInput waterImporter = Terminal(3, "Mun", Port(importerWater, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Water", ResourceRole.Import) }, throughput: 20.0);
            ExchangePlan plan = Plan(Day, new[] { new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("Water", 1.0, true) }, exporter, oreImporter, waterImporter);
            Equal(2, plan.Exchanges.Count);
            Near(5.0, plan.Exchanges.Sum(item => item.ResourceName == "Ore" ? item.PlannedTonnes : 0.0));
            Near(5.0, plan.Exchanges.Sum(item => item.ResourceName == "Water" ? item.PlannedTonnes : 0.0));
            ExchangeTickResult result = new ExchangeCommitter().Commit(plan);
            Near(5.0, importerOre.Amount);
            Near(5.0, importerWater.Amount);
            Near(0.0, exporterEc.Amount);
            Near(10.0, result.Exchanges.Sum(item => item.ActualTonnes));
            Near(10.0, result.Terminals.Single(item => item.Plan.Terminal.Handle.Equals(exporter.Handle)).ExporterElectricChargeUsed);
            True(result.Terminals.Single(item => item.Plan.Terminal.Handle.Equals(exporter.Handle)).BudgetUsedTons <= 20.0 + 1e-9);
        }

        private static void ExchangeSmallerOfferIsBounded()
        {
            TestTank exporterOre = Tank("Ore", 5.0, 5.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) });
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) });
            ExchangePlan plan = Plan(Day, exporter, importer);
            Near(5.0, plan.Exchanges.Single().PlannedUnits);
            ExchangeTickResult result = new ExchangeCommitter().Commit(plan);
            Near(5.0, result.Exchanges.Single().ActualUnits);
            Near(0.0, exporterOre.Amount);
            Near(5.0, importerOre.Amount);
        }

        private static void TerminalBudgetAndElectricChargeAreShared()
        {
            TestTank ore = Tank("Ore", 10.0, 10.0);
            TestTank water = Tank("Water", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            TestTank importerWater = Tank("Water", 0.0, 10.0);
            TestTank ec = Tank("ElectricCharge", 5.0, 5.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", new[]
            {
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Export),
                ResourcePolicy.CreateDefault("Water", ResourceRole.Export)
            }, ore, water, ec, throughput: 10.0, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", new[]
            {
                ResourcePolicy.CreateDefault("Ore", ResourceRole.Import),
                ResourcePolicy.CreateDefault("Water", ResourceRole.Import)
            }, importerOre, importerWater, Tank("ElectricCharge", 5.0, 5.0), throughput: 10.0, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions(
                new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("Water", 2.0, true))));
            Near(5.0, plan.Exchanges.Sum(item => item.PlannedTonnes));
            True(plan.Exchanges.Sum(item => item.PlannedTonnes) <= 10.0 + 1e-9);
        }

        private static void ExchangeEligibilityAndResourceGuards()
        {
            ExchangeTerminalTickInput disabled = Terminal(1, "Mun", false, ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0));
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), Tank("Ore", 0.0, 10.0));
            ExchangePlan disabledPlan = Plan(Day, disabled, importer);
            Equal(0, disabledPlan.Exchanges.Count);
            Equal(EligibilityCode.TerminalDisabled, disabledPlan.Terminals.First().Eligibility.Code);

            ExchangeTerminalTickInput invalidDensityExporter = Terminal(3, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0));
            ExchangePlan invalidDefinition = Plan(Day, new[] { new ResourceDefinition("Ore", 0.0, true) }, invalidDensityExporter, importer);
            Equal(0, invalidDefinition.Exchanges.Count);

            ExchangeTerminalTickInput lockedExporter = Terminal(4, "Mun", Port(Tank("Ore", 10.0, 10.0, false), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) });
            Equal(0, Plan(Day, lockedExporter, importer).Exchanges.Count);
        }

        private static void ExchangeThroughputAndElectricChargeCeilings()
        {
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(Tank("Ore", 100.0, 100.0), Tank("ElectricCharge", 4.0, 4.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, throughput: 3.0, electricChargePerTon: 2.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(Tank("Ore", 0.0, 100.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, throughput: 3.0, electricChargePerTon: 1.0);
            ExchangePlan plan = Plan(Day, exporter, importer);
            Near(2.0, plan.Exchanges.Single().PlannedUnits);
            ExchangeTickResult result = new ExchangeCommitter().Commit(plan);
            Near(2.0, result.Exchanges.Single().ActualUnits);
            Near(0.0, exporter.ResourcePort.GetInventory("ElectricCharge").Amount);
            Near(98.0, importer.ResourcePort.GetInventory("ElectricCharge").Amount);
            True(result.Terminals.All(item => item.BudgetUsedTons <= item.Plan.BudgetTons + 1e-9));
        }

        private static void StackedTerminalThroughputScalesLinearly()
        {
            ExchangeTerminalTickInput importer = Terminal(2, "Mun",
                Port(Tank("Ore", 0.0, 100.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, throughput: 100.0);
            ExchangeTerminalTickInput single = Terminal(1, "Mun",
                Port(Tank("Ore", 100.0, 100.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, throughput: 25.0);
            ExchangeTerminalTickInput stacked = Terminal(3, "Mun",
                Port(Tank("Ore", 100.0, 100.0), Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, throughput: 50.0);

            ExchangePlan singlePlan = Plan(Day, single, importer);
            ExchangePlan stackedPlan = Plan(Day, stacked, importer);
            Near(25.0, singlePlan.Terminals.Single(item => item.Terminal.Handle.PartPersistentId == 1).BudgetTons);
            Near(25.0, singlePlan.Exchanges.Sum(item => item.PlannedTonnes));
            Near(50.0, stackedPlan.Terminals.Single(item => item.Terminal.Handle.PartPersistentId == 3).BudgetTons);
            Near(50.0, stackedPlan.Exchanges.Sum(item => item.PlannedTonnes));
        }

        private static void ExchangeExporterMutationFailureRollsBothBack()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            exporterOre.ThrowsRemaining = 1;
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTickResult result = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importerOre)));
            Equal(ExchangeCommitFailureKind.MutationFailed, result.Exchanges.Single().FailureKind);
            Equal("exporter-resource-removal-failed", result.Exchanges.Single().Reason);
            Near(10.0, exporterOre.Amount);
            Near(0.0, importerOre.Amount);
        }

        private static void ResourcePortReturnsObservedDelta()
        {
            const double before = 17436.474410543167;
            const double requested = 0.000246913578;
            TestTank tank = Tank("LH2", before, before);
            double removed = new LoadedVesselResourcePort(new[] { tank }).Remove("LH2", requested);
            double after = tank.Amount;
            double actual = before - after;
            Near(requested, removed);
            Equal(actual, removed);
            True(after < before);
            True(actual - requested > 1e-12);
        }

        private static void ResourcePortStopsWithinToleranceResidualMutations()
        {
            const double requested = 0.001;
            const double tolerance = requested * 1e-6;

            TestTank addFirst = Tank("Ore", 0.0, 1.0);
            TestTank addSecond = Tank("Ore", 1.0, 1.0000000000000002);
            double added = new LoadedVesselResourcePort(new[] { addFirst, addSecond }).Add("Ore", requested);
            double addObserved = addFirst.Amount;
            double addRemainder = requested - addObserved;
            Near(requested, added);
            Equal(addObserved, added);
            Equal(1, addFirst.SetterCalls);
            Equal(0, addSecond.SetterCalls);
            True(addRemainder > 0.0);
            True(addRemainder <= tolerance);

            const double removeBefore = 0.01;
            TestTank removeFirst = Tank("Ore", removeBefore, removeBefore);
            TestTank removeSecond = Tank("Ore", 0.000000000000000002, 1.0);
            double removed = new LoadedVesselResourcePort(new[] { removeFirst, removeSecond }).Remove("Ore", requested);
            double removeObserved = removeBefore - removeFirst.Amount;
            double removeRemainder = requested - removeObserved;
            Near(requested, removed);
            Equal(removeObserved, removed);
            Equal(1, removeFirst.SetterCalls);
            Equal(0, removeSecond.SetterCalls);
            True(removeRemainder > 0.0);
            True(removeRemainder <= tolerance);
        }

        private static void ExchangeRejectsUnobservableExtremeMutation()
        {
            const double before = 1e20;
            True(before - 1.0 == before);
            TestTank exporterOre = Tank("Ore", before, before);
            TestTank exporterEc = Tank("ElectricCharge", 100.0, 100.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            TestTank importerEc = Tank("ElectricCharge", 100.0, 100.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, exporterEc),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, throughput: 1.0, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, importerEc),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, throughput: 1.0, electricChargePerTon: 1.0);

            ExchangePlan plan = Plan(Day, exporter, importer);
            Equal(1, plan.Exchanges.Count);
            ExchangeTickResult result = new ExchangeCommitter().Commit(plan);
            SettledExchange exchange = result.Exchanges.Single();
            Equal(ExchangeCommitFailureKind.MutationFailed, exchange.FailureKind);
            Equal("exporter-resource-removal-failed", exchange.Reason);
            Equal(0.0, exchange.ActualUnits);
            Equal(before, exporterOre.Amount);
            Equal(100.0, exporterEc.Amount);
            Equal(0.0, importerOre.Amount);
            Equal(100.0, importerEc.Amount);
        }

        private static void ExchangeMutationFailureReasons()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank exporterEc = Tank("ElectricCharge", 100.0, 100.0);
            exporterEc.ThrowsRemaining = 1;
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            TestTank importerEc = Tank("ElectricCharge", 100.0, 100.0);
            ExchangeTickResult exporterEcFailure = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", Port(exporterOre, exporterEc), new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0),
                Terminal(2, "Mun", Port(importerOre, importerEc), new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) })));
            Equal(ExchangeCommitFailureKind.MutationFailed, exporterEcFailure.Exchanges.Single().FailureKind);
            Equal("exporter-electric-charge-removal-failed", exporterEcFailure.Exchanges.Single().Reason);

            exporterOre = Tank("Ore", 10.0, 10.0);
            importerOre = Tank("Ore", 0.0, 10.0);
            importerOre.ThrowsRemaining = 1;
            ExchangeTickResult importerResourceFailure = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importerOre)));
            Equal(ExchangeCommitFailureKind.MutationFailed, importerResourceFailure.Exchanges.Single().FailureKind);
            Equal("importer-resource-addition-failed", importerResourceFailure.Exchanges.Single().Reason);

            exporterOre = Tank("Ore", 10.0, 10.0);
            importerOre = Tank("Ore", 0.0, 10.0);
            importerEc = Tank("ElectricCharge", 100.0, 100.0);
            importerEc.ThrowsRemaining = 1;
            ExchangeTickResult importerEcFailure = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", Port(importerOre, importerEc), new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0)));
            Equal(ExchangeCommitFailureKind.MutationFailed, importerEcFailure.Exchanges.Single().FailureKind);
            Equal("importer-electric-charge-removal-failed", importerEcFailure.Exchanges.Single().Reason);
        }

        private static void RollbackFailureIsClassified()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            exporterOre.ThrowOnValue = 10.0;
            exporterOre.ThrowOnValueRemaining = 1;
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            importerOre.ThrowsRemaining = 1;
            ExchangeTickResult result = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importerOre)));
            Equal(ExchangeCommitFailureKind.ExporterRollbackFailed, result.Exchanges.Single().FailureKind);
            True(result.Aborted);
        }

        private static void ExchangeMutationRollbackClassifications()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            importerOre.ThrowsRemaining = 1;
            ExchangeTickResult importerFailure = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importerOre)));
            Equal(ExchangeCommitFailureKind.MutationFailed, importerFailure.Exchanges.Single().FailureKind);
            Equal("importer-resource-addition-failed", importerFailure.Exchanges.Single().Reason);

            exporterOre = Tank("Ore", 10.0, 10.0);
            importerOre = Tank("Ore", 0.0, 10.0);
            importerOre.ThrowsRemaining = 1;
            exporterOre.ThrowOnValue = 10.0;
            exporterOre.ThrowOnValueRemaining = 1;
            ExchangeTickResult exporterRollback = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), importerOre)));
            Equal(ExchangeCommitFailureKind.ExporterRollbackFailed, exporterRollback.Exchanges.Single().FailureKind);
            Equal("importer-resource-addition-failed", exporterRollback.Exchanges.Single().Reason);

            exporterOre = Tank("Ore", 10.0, 10.0);
            importerOre = Tank("Ore", 0.0, 10.0);
            importerOre.ThrowOnValue = 0.0;
            importerOre.ThrowOnValueRemaining = 1;
            TestTank importerEc = Tank("ElectricCharge", 100.0, 100.0);
            importerEc.ThrowsRemaining = 1;
            ExchangeTickResult importerRollback = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", Port(importerOre, importerEc), new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0)));
            Equal(ExchangeCommitFailureKind.ImporterRollbackFailed, importerRollback.Exchanges.Single().FailureKind);
            Equal("importer-electric-charge-removal-failed", importerRollback.Exchanges.Single().Reason);

            exporterOre = Tank("Ore", 10.0, 10.0);
            importerOre = Tank("Ore", 0.0, 10.0);
            exporterOre.ThrowOnValue = 10.0;
            exporterOre.ThrowOnValueRemaining = 1;
            importerOre.ThrowOnValue = 0.0;
            importerOre.ThrowOnValueRemaining = 1;
            importerEc = Tank("ElectricCharge", 100.0, 100.0);
            importerEc.ThrowsRemaining = 1;
            ExchangeTickResult bothRollback = new ExchangeCommitter().Commit(Plan(Day,
                Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), exporterOre),
                Terminal(2, "Mun", Port(importerOre, importerEc), new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0)));
            Equal(ExchangeCommitFailureKind.BothRollbackFailed, bothRollback.Exchanges.Single().FailureKind);
            Equal("importer-electric-charge-removal-failed", bothRollback.Exchanges.Single().Reason);
        }

        private static void ExchangeAbortsAfterRollbackFailure()
        {
            TestTank firstExporterOre = Tank("Ore", 10.0, 10.0);
            firstExporterOre.ThrowOnValue = 10.0;
            firstExporterOre.ThrowOnValueRemaining = 1;
            TestTank firstImporterOre = Tank("Ore", 0.0, 10.0);
            firstImporterOre.ThrowsRemaining = 1;
            TestTank secondExporterWater = Tank("Water", 10.0, 10.0);
            TestTank secondImporterWater = Tank("Water", 0.0, 10.0);
            ExchangeTerminalTickInput firstExporter = Terminal(1, "Mun", Port(firstExporterOre, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) });
            ExchangeTerminalTickInput firstImporter = Terminal(2, "Mun", Port(firstImporterOre, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) });
            ExchangeTerminalTickInput secondExporter = Terminal(3, "Mun", Port(secondExporterWater, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Water", ResourceRole.Export) });
            ExchangeTerminalTickInput secondImporter = Terminal(4, "Mun", Port(secondImporterWater, Tank("ElectricCharge", 100.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Water", ResourceRole.Import) });
            ExchangePlan plan = Plan(Day, new[] { new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("Water", 1.0, true) },
                firstExporter, firstImporter, secondExporter, secondImporter);
            ExchangeTickResult result = new ExchangeCommitter().Commit(plan);
            Equal(2, result.Exchanges.Count);
            Equal(ExchangeCommitFailureKind.ExporterRollbackFailed, result.Exchanges[0].FailureKind);
            Equal(ExchangeCommitFailureKind.AbortedAfterRollbackFailure, result.Exchanges[1].FailureKind);
            Near(10.0, secondExporterWater.Amount);
            Near(0.0, secondImporterWater.Amount);
        }

        private static void ExchangeRandomizedConservation()
        {
            var random = new Random(1917);
            for (int iteration = 0; iteration < 50; iteration++)
            {
                double exporterAmount = 1.0 + random.NextDouble() * 100.0;
                double importerCapacity = 1.0 + random.NextDouble() * 100.0;
                double importerAmount = random.NextDouble() * importerCapacity;
                double exporterEcAmount = random.NextDouble() * 200.0;
                double importerEcAmount = random.NextDouble() * 200.0;
                double throughput = 0.1 + random.NextDouble() * 30.0;
                double exporterEcPerTon = random.NextDouble() * 3.0;
                double importerEcPerTon = random.NextDouble() * 3.0;
                TestTank exporterOre = Tank("Ore", exporterAmount, exporterAmount);
                TestTank importerOre = Tank("Ore", importerAmount, importerCapacity);
                TestTank exporterEc = Tank("ElectricCharge", exporterEcAmount, Math.Max(1.0, exporterEcAmount));
                TestTank importerEc = Tank("ElectricCharge", importerEcAmount, Math.Max(1.0, importerEcAmount));
                ExchangeTerminalTickInput exporter = Terminal(iteration * 2 + 1, "Mun", Port(exporterOre, exporterEc),
                    new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, throughput, exporterEcPerTon);
                ExchangeTerminalTickInput importer = Terminal(iteration * 2 + 2, "Mun", Port(importerOre, importerEc),
                    new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, throughput, importerEcPerTon);
                double totalBefore = exporterAmount + importerAmount;
                ExchangeTickResult result = new ExchangeCommitter().Commit(Plan(random.NextDouble() * Day * 2.0, exporter, importer));
                Near(totalBefore, exporterOre.Amount + importerOre.Amount, 1e-7);
                True(exporterOre.Amount >= -1e-8 && exporterOre.Amount <= exporterOre.MaxAmount + 1e-8);
                True(importerOre.Amount >= -1e-8 && importerOre.Amount <= importerOre.MaxAmount + 1e-8);
                True(result.Terminals.All(item => item.BudgetUsedTons <= item.Plan.BudgetTons + 1e-7));
            }
        }

        private static void DeferredPlannerIgnoresStoredElectricChargeCap()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 10.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 10.0);
            ExchangePlan direct = Plan(Day, exporter, importer);
            ExchangePlan deferred = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day,
                new[] { exporter, importer }, Definitions(), null, true));
            Equal(0, direct.Exchanges.Count);
            Equal(1, deferred.Exchanges.Count);
            Near(10.0, deferred.Exchanges[0].PlannedUnits);
        }

        private static void DeferredSettlementWaitsThenCommits()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions(), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            ExchangeTickResult first = coordinator.Process(plan, new[] { exporter, importer });
            Equal(0, first.Exchanges.Count);
            Near(10.0, exporterOre.Amount);
            backend.Authorize(10.0, 10.0);
            ExchangeTickResult second = coordinator.Process(plan, new[] { exporter, importer });
            Near(10.0, second.Exchanges.Sum(item => item.ActualUnits));
            Near(0.0, exporterOre.Amount);
            Near(10.0, importerOre.Amount);
        }

        private static void DeferredSettlementAccruesDelayedThroughput()
        {
            const double tick = 0.02;
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, throughput: 25.0, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, throughput: 25.0, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, tick,
                new[] { exporter, importer }, Definitions(), null, true));
            double oneTick = plan.Exchanges.Single().PlannedUnits;
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);

            coordinator.Process(plan, new[] { exporter, importer });
            Near(oneTick, backend.Submitted[0].RequestedTonnes);
            for (int i = 0; i < 4; i++) coordinator.Process(plan, new[] { exporter, importer });

            backend.AuthorizeAt(0, backend.Submitted[0].RequestedTonnes, backend.Submitted[0].RequestedTonnes);
            ExchangeTickResult first = coordinator.Process(plan, new[] { exporter, importer });
            Near(oneTick, first.Exchanges.Sum(item => item.ActualUnits));
            Equal(2, backend.Submitted.Count);
            Near(oneTick * 5.0, backend.Submitted[1].RequestedTonnes);

            backend.AuthorizeAt(1, backend.Submitted[1].RequestedTonnes, backend.Submitted[1].RequestedTonnes);
            ExchangeTickResult second = coordinator.Process(plan, new[] { exporter, importer });
            Equal(3, backend.Submitted.Count);
            backend.AuthorizeAt(2, backend.Submitted[2].RequestedTonnes, backend.Submitted[2].RequestedTonnes);
            ExchangeTickResult third = coordinator.Process(plan, new[] { exporter, importer });
            Near(oneTick * 7.0, first.Exchanges.Sum(item => item.ActualUnits)
                + second.Exchanges.Sum(item => item.ActualUnits)
                + third.Exchanges.Sum(item => item.ActualUnits));
            Near(oneTick * 7.0, importerOre.Amount);

            coordinator.Reset();
            exporterOre.Amount = oneTick * 0.5;
            importerOre.Amount = 0.0;
            coordinator.Process(plan, new[] { exporter, importer });
            Near(oneTick * 0.5, backend.Submitted.Single().RequestedTonnes);
        }

        private static void DeferredPartialAuthorizationCurtailsPayload()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions(), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(plan, new[] { exporter, importer });
            backend.Authorize(2.0, 5.0);
            ExchangeTickResult result = coordinator.Process(plan, new[] { exporter, importer });
            Near(2.0, result.Exchanges.Sum(item => item.ActualUnits));
            Near(7.0, result.Terminals.Sum(item => item.ElectricChargeUsed));
            Equal("none", result.Exchanges[0].Reason);
        }

        private static void DeferredResetDiscardsPending()
        {
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), Tank("Ore", 10.0, 10.0));
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), Tank("Ore", 0.0, 10.0));
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions(), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(plan, new[] { exporter, importer });
            coordinator.Reset();
            ExchangeTickResult result = coordinator.Process(plan, new[] { exporter, importer });
            Equal(0, result.Exchanges.Count);
        }

        private static void DeferredEndpointRelocationUsesCurrentHandles()
        {
            TestTank oldExporterOre = Tank("Ore", 10.0, 10.0);
            TestTank oldImporterOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput oldExporter = Terminal(HandleWithGuid(101, 1), "Mun", "Old exporter", Port(oldExporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput oldImporter = Terminal(HandleWithGuid(102, 2), "Mun", "Old importer", Port(oldImporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan oldPlan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { oldExporter, oldImporter }, Definitions(), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(oldPlan, new[] { oldExporter, oldImporter });

            TestTank currentExporterOre = Tank("Ore", 10.0, 10.0);
            TestTank currentImporterOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput currentExporter = Terminal(HandleWithGuid(201, 1), "Mun", "Current exporter", Port(currentExporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput currentImporter = Terminal(HandleWithGuid(202, 2), "Mun", "Current importer", Port(currentImporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan currentPlan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { currentExporter, currentImporter }, Definitions(), null, true));
            backend.Authorize(10.0, 10.0);
            ExchangeTickResult result = coordinator.Process(currentPlan, new[] { currentExporter, currentImporter });

            Equal(1, result.Exchanges.Count);
            Equal(currentExporter.Handle, result.Exchanges[0].Plan.ExporterHandle);
            Equal(currentImporter.Handle, result.Exchanges[0].Plan.ImporterHandle);
            Near(10.0, oldExporterOre.Amount);
            Near(0.0, oldImporterOre.Amount);
            Near(0.0, currentExporterOre.Amount);
            Near(10.0, currentImporterOre.Amount);
        }

        private static void DeferredMissingEndpointIdentityDoesNotCommit()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions(), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(plan, new[] { exporter, importer });
            backend.Authorize(10.0, 10.0);
            ExchangeTickResult result = coordinator.Process(plan, new[] { importer });

            Equal(1, result.Exchanges.Count);
            Equal("stale-deferred-endpoint", result.Exchanges[0].Reason);
            Near(10.0, exporterOre.Amount);
            Near(0.0, importerOre.Amount);
        }

        private static void DeferredAmbiguousEndpointIdentityDoesNotCommit()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, Definitions(), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(plan, new[] { exporter, importer });
            backend.Authorize(10.0, 10.0);

            TestTank duplicateExporterOre = Tank("Ore", 10.0, 10.0);
            ExchangeTerminalTickInput duplicateExporter = Terminal(HandleWithGuid(301, 1), "Mun", "Duplicate exporter", Port(duplicateExporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTickResult result = coordinator.Process(plan, new[] { duplicateExporter, exporter, importer });

            Equal(1, result.Exchanges.Count);
            Equal("ambiguous-deferred-endpoint", result.Exchanges[0].Reason);
            Near(10.0, exporterOre.Amount);
            Near(0.0, importerOre.Amount);
            Near(10.0, duplicateExporterOre.Amount);
        }

        private static void DeferredMultiResourceRotationAvoidsStarvation()
        {
            TestTank exporterOre = Tank("Ore", 10.0, 10.0);
            TestTank exporterWater = Tank("Water", 10.0, 10.0);
            TestTank importerOre = Tank("Ore", 0.0, 10.0);
            TestTank importerWater = Tank("Water", 0.0, 10.0);
            ExchangeTerminalTickInput exporter = Terminal(1, "Mun", Port(exporterOre, exporterWater, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export), ResourcePolicy.CreateDefault("Water", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput importer = Terminal(2, "Mun", Port(importerOre, importerWater, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import), ResourcePolicy.CreateDefault("Water", ResourceRole.Import) }, electricChargePerTon: 1.0);
            IReadOnlyList<ResourceDefinition> definitions = Definitions(new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("Water", 1.0, true));
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day, new[] { exporter, importer }, definitions, null, true));
            Equal(2, plan.Exchanges.Count);
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(plan, new[] { exporter, importer });
            Equal(1, backend.Submitted.Count);
            string firstResource = backend.Submitted[0].ResourceName;
            backend.Authorize(backend.Submitted[0].RequestedTonnes, backend.Submitted[0].RequestedTonnes);
            ExchangeTickResult firstResult = coordinator.Process(plan, new[] { exporter, importer });
            Equal(1, firstResult.Exchanges.Count);
            Equal("none", firstResult.Exchanges[0].Reason);
            Equal(2, backend.Submitted.Count);
            string secondResource = backend.Submitted[1].ResourceName;
            False(string.Equals(firstResource, secondResource, StringComparison.Ordinal));
        }

        private static void DeferredRollbackFailureAbortsPendingWork()
        {
            TestTank firstExporterOre = Tank("Ore", 10.0, 10.0);
            firstExporterOre.ThrowOnValue = 10.0;
            firstExporterOre.ThrowOnValueRemaining = 1;
            TestTank firstImporterOre = Tank("Ore", 0.0, 10.0);
            firstImporterOre.ThrowsRemaining = 1;
            TestTank secondExporterWater = Tank("Water", 10.0, 10.0);
            TestTank secondImporterWater = Tank("Water", 0.0, 10.0);
            ExchangeTerminalTickInput firstExporter = Terminal(1, "Mun", Port(firstExporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput firstImporter = Terminal(2, "Mun", Port(firstImporterOre, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Ore", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput secondExporter = Terminal(3, "Mun", Port(secondExporterWater, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Water", ResourceRole.Export) }, electricChargePerTon: 1.0);
            ExchangeTerminalTickInput secondImporter = Terminal(4, "Mun", Port(secondImporterWater, Tank("ElectricCharge", 0.0, 100.0)),
                new[] { ResourcePolicy.CreateDefault("Water", ResourceRole.Import) }, electricChargePerTon: 1.0);
            ExchangePlan plan = new ExchangePlanner().Plan(new ExchangeTickInput(true, Day,
                new[] { firstExporter, firstImporter, secondExporter, secondImporter },
                Definitions(new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("Water", 1.0, true)), null, true));
            var backend = new FakeDeferredBackend();
            var coordinator = new DeferredSettlementCoordinator(backend);
            coordinator.Process(plan, new[] { firstExporter, firstImporter, secondExporter, secondImporter });
            Equal(2, backend.Submitted.Count);
            backend.AuthorizeAt(0, 100.0, 100.0);
            backend.AuthorizeAt(1, 100.0, 100.0);
            ExchangeTickResult result = coordinator.Process(plan, new[] { firstExporter, firstImporter, secondExporter, secondImporter });

            True(result.Aborted);
            Equal(1, result.Exchanges.Count);
            Equal(ExchangeCommitFailureKind.ExporterRollbackFailed, result.Exchanges[0].FailureKind);
            Equal(0, coordinator.PendingCount);
            Equal(1, backend.ResetCount);
            Equal(2, backend.SubmitCount);
            Near(10.0, secondExporterWater.Amount);
            Near(0.0, secondImporterWater.Amount);
        }

        private static ExchangePlan Plan(double elapsed, params ExchangeTerminalTickInput[] terminals)
        {
            return new ExchangePlanner().Plan(new ExchangeTickInput(true, elapsed, terminals, Definitions()));
        }

        private static ExchangePlan Plan(double elapsed, IEnumerable<ResourceDefinition> definitions, params ExchangeTerminalTickInput[] terminals)
        {
            return new ExchangePlanner().Plan(new ExchangeTickInput(true, elapsed, terminals, definitions));
        }

        private static IReadOnlyList<ResourceDefinition> Definitions(params ResourceDefinition[] definitions)
        {
            return (definitions == null || definitions.Length == 0)
                ? new[] { new ResourceDefinition("Ore", 1.0, true), new ResourceDefinition("ElectricCharge", 0.0, false) }
                : definitions.Concat(new[] { new ResourceDefinition("ElectricCharge", 0.0, false) }).ToArray();
        }

        private static ExchangeTerminalTickInput Terminal(int id, string body, ResourcePolicy policy, TestTank resource, double throughput = 10.0, double electricChargePerTon = 0.0)
        {
            return Terminal(id, body, true, new[] { policy }, new[] { resource }, throughput, electricChargePerTon);
        }

        private static ExchangeTerminalTickInput Terminal(int id, string body, ResourcePolicy[] policies, TestTank resource, TestTank second = null, TestTank third = null, double throughput = 10.0, double electricChargePerTon = 0.0)
        {
            var tanks = new List<TestTank> { resource };
            if (second != null) tanks.Add(second);
            if (third != null) tanks.Add(third);
            return Terminal(id, body, true, policies, tanks, throughput, electricChargePerTon);
        }

        private static ExchangeTerminalTickInput Terminal(int id, string body, IVesselResourcePort port, IEnumerable<ResourcePolicy> policies, double throughput = 10.0, double electricChargePerTon = 0.0, bool enabled = true)
        {
            return Terminal(Handle(id), body, "Vessel " + id, port, policies, throughput, electricChargePerTon, enabled);
        }

        private static ExchangeTerminalTickInput Terminal(TerminalHandle handle, string body, string vesselName, IVesselResourcePort port, IEnumerable<ResourcePolicy> policies, double throughput = 10.0, double electricChargePerTon = 0.0, bool enabled = true)
        {
            return new ExchangeTerminalTickInput(handle, body, vesselName, enabled, NormalizedVesselType.Station, NormalizedSituation.Landed,
                0.0, 0.0, true, true, throughput, electricChargePerTon, port, policies);
        }

        private static ExchangeTerminalTickInput Terminal(int id, string body, bool enabled, ResourcePolicy policy, TestTank resource)
        {
            return Terminal(id, body, enabled, new[] { policy }, new[] { resource }, 10.0, 0.0);
        }

        private static ExchangeTerminalTickInput Terminal(int id, string body, bool enabled, ResourcePolicy[] policies, IEnumerable<TestTank> tanks, double throughput, double electricChargePerTon)
        {
            var inputTanks = new List<IResourceTank>(tanks ?? new TestTank[0]);
            if (!inputTanks.Any(item => string.Equals(item.ResourceName, "ElectricCharge", StringComparison.Ordinal)))
                inputTanks.Add(Tank("ElectricCharge", 100.0, 100.0));
            IVesselResourcePort port = new LoadedVesselResourcePort(inputTanks);
            return new ExchangeTerminalTickInput(
                Handle(id), body, "Vessel " + id, enabled, NormalizedVesselType.Base, NormalizedSituation.Landed,
                0.0, 0.0, true, true, throughput, electricChargePerTon, port, policies);
        }

        private static string Signature(ExchangePlan plan)
        {
            return string.Join("|", plan.Exchanges.Select(item => item.ExporterHandle.PartPersistentId + ":" + item.ImporterHandle.PartPersistentId + ":" + item.ResourceName + ":" + item.PlannedUnits.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        }

        private static TerminalHandle Handle(int id)
        {
            byte[] bytes = new byte[16];
            BitConverter.GetBytes(id).CopyTo(bytes, 0);
            return new TerminalHandle(new Guid(bytes), (uint)id);
        }

        private static TerminalHandle HandleWithGuid(int guidSeed, uint partPersistentId)
        {
            byte[] bytes = new byte[16];
            BitConverter.GetBytes(guidSeed).CopyTo(bytes, 0);
            return new TerminalHandle(new Guid(bytes), partPersistentId);
        }

        private static TestTank Tank(string name, double amount, double capacity, bool flowState = true)
        {
            return new TestTank(name, amount, capacity, flowState);
        }

        private static IVesselResourcePort Port(params TestTank[] tanks)
        {
            return new LoadedVesselResourcePort(tanks);
        }

        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures++; Console.WriteLine("FAIL " + name + ": " + exception.Message); }
        }

        private sealed class FakeDeferredBackend : IDeferredElectricChargeBackend
        {
            private readonly Queue<DeferredElectricChargeAuthorization> completed = new Queue<DeferredElectricChargeAuthorization>();
            internal readonly List<DeferredElectricChargeRequest> Submitted = new List<DeferredElectricChargeRequest>();
            internal int SubmitCount { get; private set; }
            internal int ResetCount { get; private set; }
            public bool Ready { get { return true; } }
            public SettlementBackendState State { get { return SettlementBackendState.Ready; } }
            public string StatusCode { get { return "ready"; } }
            public void Reset() { ResetCount++; Submitted.Clear(); completed.Clear(); }
            public bool Submit(DeferredElectricChargeRequest request) { SubmitCount++; Submitted.Add(request); return true; }
            public IReadOnlyList<DeferredElectricChargeAuthorization> DrainAuthorizations()
            {
                var values = new List<DeferredElectricChargeAuthorization>();
                while (completed.Count > 0) values.Add(completed.Dequeue());
                return values.AsReadOnly();
            }
            internal void Authorize(double exporter, double importer)
            {
                AuthorizeAt(Submitted.Count - 1, exporter, importer);
            }
            internal void AuthorizeAt(int index, double exporter, double importer)
            {
                DeferredElectricChargeRequest request = Submitted[index];
                completed.Enqueue(new DeferredElectricChargeAuthorization(request.Token, exporter, importer, DeferredAuthorizationStatus.Fulfilled));
            }
        }

        private static void True(bool value) { if (!value) throw new InvalidOperationException("Expected true."); }
        private static void False(bool value) { if (value) throw new InvalidOperationException("Expected false."); }
        private static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("Expected " + expected + " but was " + actual + ".");
        }

        private static void Near(double expected, double actual, double tolerance = 1e-8)
        {
            if (Math.Abs(expected - actual) > tolerance * Math.Max(1.0, Math.Abs(expected)))
                throw new InvalidOperationException("Expected " + expected + " but was " + actual + ".");
        }

        private sealed class TestTank : IResourceTank
        {
            private double amount;

            internal TestTank(string resourceName, double amount, double maxAmount, bool flowState)
            {
                ResourceName = resourceName;
                this.amount = amount;
                MaxAmount = maxAmount;
                FlowState = flowState;
            }

            public string ResourceName { get; }
            public double Amount
            {
                get { return amount; }
                set
                {
                    SetterCalls++;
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
            internal int SetterCalls { get; private set; }
        }
    }
}
