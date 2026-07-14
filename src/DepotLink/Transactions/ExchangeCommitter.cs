using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DepotLink.Api;
using DepotLink.Resources;

namespace DepotLink.Transactions
{
    public sealed class ExchangeCommitter
    {
        private const double Epsilon = 1e-9;
        private const double MutationToleranceFraction = 1e-6;
        private const int FailureDetailMaximumLength = 256;

        public ExchangeTickResult Commit(ExchangePlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));

            var usage = new Dictionary<TerminalHandle, Usage>();
            var terminalPlans = new Dictionary<TerminalHandle, ExchangeTerminalPlan>();
            foreach (ExchangeTerminalPlan terminal in plan.Terminals)
            {
                if (!usage.ContainsKey(terminal.Terminal.Handle)) usage.Add(terminal.Terminal.Handle, new Usage());
                if (!terminalPlans.ContainsKey(terminal.Terminal.Handle)) terminalPlans.Add(terminal.Terminal.Handle, terminal);
            }

            var settled = new List<SettledExchange>();
            bool abort = false;
            foreach (PlannedExchange exchange in plan.Exchanges
                .OrderBy(item => item.BodyName, StringComparer.Ordinal)
                .ThenBy(item => item.ResourceName, StringComparer.Ordinal)
                .ThenBy(item => item.ExporterHandle.VesselId)
                .ThenBy(item => item.ExporterHandle.PartPersistentId)
                .ThenBy(item => item.ImporterHandle.VesselId)
                .ThenBy(item => item.ImporterHandle.PartPersistentId))
            {
                if (abort || !plan.IsMutable)
                {
                    settled.Add(new SettledExchange(
                        exchange,
                        0.0,
                        0.0,
                        0.0,
                        "aborted-after-rollback-failure",
                        ExchangeCommitFailureKind.AbortedAfterRollbackFailure));
                    continue;
                }

                ExchangeTerminalPlan exporterPlan;
                ExchangeTerminalPlan importerPlan;
                Usage exporterUsage;
                Usage importerUsage;
                if (!terminalPlans.TryGetValue(exchange.ExporterHandle, out exporterPlan)
                    || !terminalPlans.TryGetValue(exchange.ImporterHandle, out importerPlan)
                    || !usage.TryGetValue(exchange.ExporterHandle, out exporterUsage)
                    || !usage.TryGetValue(exchange.ImporterHandle, out importerUsage))
                {
                    settled.Add(Failed(exchange, "commit-revalidation", ExchangeCommitFailureKind.MutationFailed));
                    continue;
                }

                double units;
                string revalidationReason;
                if (!TryRevalidate(exchange, exporterPlan, importerPlan, exporterUsage, importerUsage, out units, out revalidationReason))
                {
                    settled.Add(Failed(exchange, revalidationReason, ExchangeCommitFailureKind.None));
                    continue;
                }

                SettledExchange result = Settle(exchange, units);
                settled.Add(result);
                if (IsRollbackFailure(result.FailureKind)) abort = true;
                if (result.FailureKind == ExchangeCommitFailureKind.None && result.ActualUnits > Epsilon)
                {
                    double mass = result.ActualTonnes;
                    exporterUsage.UsedMass += mass;
                    importerUsage.UsedMass += mass;
                    exporterUsage.ExportedMass += mass;
                    importerUsage.ImportedMass += mass;
                    exporterUsage.ExporterEc += result.ExporterElectricChargeUsed;
                    importerUsage.ImporterEc += result.ImporterElectricChargeUsed;
                }
            }

            var terminalResults = new List<ExchangeTerminalResult>();
            foreach (ExchangeTerminalPlan terminal in plan.Terminals)
            {
                Usage item = usage[terminal.Terminal.Handle];
                terminalResults.Add(new ExchangeTerminalResult(
                    terminal,
                    item.ExportedMass,
                    item.ImportedMass,
                    item.ExporterEc,
                    item.ImporterEc));
            }

            var actualByMarket = settled
                .Where(item => item.ActualUnits > Epsilon)
                .GroupBy(item => Key(item.Plan.BodyName, item.Plan.ResourceName), StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Sum(item => item.ActualUnits), StringComparer.Ordinal);
            var markets = new List<ExchangeMarketResult>();
            foreach (ExchangeMarketResult planned in plan.Markets)
            {
                double actual;
                actualByMarket.TryGetValue(Key(planned.BodyName, planned.ResourceName), out actual);
                markets.Add(new ExchangeMarketResult(
                    planned.BodyName,
                    planned.ResourceName,
                    planned.OfferedUnits,
                    planned.RequestedUnits,
                    actual));
            }

            return new ExchangeTickResult(settled, terminalResults, markets, abort);
        }

        private static SettledExchange Settle(PlannedExchange exchange, double units)
        {
            IVesselResourcePort exporterPort = exchange.ExporterTerminal.ResourcePort;
            IVesselResourcePort importerPort = exchange.ImporterTerminal.ResourcePort;
            IResourcePortCheckpoint exporterCheckpoint = null;
            IResourcePortCheckpoint importerCheckpoint = null;
            double exporterEc = units * exchange.Density * exchange.ExporterTerminal.ElectricChargePerTon;
            double importerEc = units * exchange.Density * exchange.ImporterTerminal.ElectricChargePerTon;
            string failureReason = ExchangeStateCodes.CheckpointCaptureFailed;

            try
            {
                exporterCheckpoint = exporterPort.Capture(new[] { exchange.ResourceName, "ElectricCharge" });
                importerCheckpoint = importerPort.Capture(new[] { exchange.ResourceName, "ElectricCharge" });
                if (exporterCheckpoint == null || importerCheckpoint == null)
                    throw new InvalidOperationException("Resource checkpoint was not provided.");

                failureReason = ExchangeStateCodes.ExporterResourceRemovalFailed;
                RequireClose(units, exporterPort.Remove(exchange.ResourceName, units), "Exporter resource removal did not match the planned amount.");
                failureReason = ExchangeStateCodes.ExporterElectricChargeRemovalFailed;
                RequireClose(exporterEc, exporterPort.Remove("ElectricCharge", exporterEc), "Exporter ElectricCharge removal did not match the planned cost.");
                failureReason = ExchangeStateCodes.ImporterResourceAdditionFailed;
                RequireClose(units, importerPort.Add(exchange.ResourceName, units), "Importer resource addition did not match the planned amount.");
                failureReason = ExchangeStateCodes.ImporterElectricChargeRemovalFailed;
                RequireClose(importerEc, importerPort.Remove("ElectricCharge", importerEc), "Importer ElectricCharge removal did not match the planned cost.");
                return new SettledExchange(exchange, units, exporterEc, importerEc, "none", ExchangeCommitFailureKind.None);
            }
            catch (Exception exception)
            {
                bool exporterRollbackFailed = !TryRollback(exporterCheckpoint);
                bool importerRollbackFailed = !TryRollback(importerCheckpoint);
                ExchangeCommitFailureKind failureKind = exporterRollbackFailed && importerRollbackFailed
                    ? ExchangeCommitFailureKind.BothRollbackFailed
                    : exporterRollbackFailed
                        ? ExchangeCommitFailureKind.ExporterRollbackFailed
                        : importerRollbackFailed
                            ? ExchangeCommitFailureKind.ImporterRollbackFailed
                            : ExchangeCommitFailureKind.MutationFailed;
                return Failed(exchange, failureReason, failureKind, FailureDetail(exception));
            }
        }

        private static bool TryRevalidate(
            PlannedExchange exchange,
            ExchangeTerminalPlan exporterPlan,
            ExchangeTerminalPlan importerPlan,
            Usage exporterUsage,
            Usage importerUsage,
            out double units,
            out string reason)
        {
            units = 0.0;
            reason = "commit-revalidation";
            if (exchange.ExporterHandle.Equals(exchange.ImporterHandle)
                || !string.Equals(exchange.ExporterTerminal.BodyName, exchange.ImporterTerminal.BodyName, StringComparison.Ordinal)
                || !string.Equals(exchange.ExporterTerminal.BodyName, exchange.BodyName, StringComparison.Ordinal)
                || !string.Equals(exchange.ImporterTerminal.BodyName, exchange.BodyName, StringComparison.Ordinal)
                || !string.Equals(exchange.Exporter.ResourceName, exchange.ResourceName, StringComparison.Ordinal)
                || !string.Equals(exchange.Importer.ResourceName, exchange.ResourceName, StringComparison.Ordinal)
                || !IsFinitePositive(exchange.Density)
                || !IsFinitePositive(exchange.PlannedUnits))
                return false;

            ResourceInventory exporterInventory = exchange.ExporterTerminal.ResourcePort.GetInventory(exchange.ResourceName);
            ResourceInventory importerInventory = exchange.ImporterTerminal.ResourcePort.GetInventory(exchange.ResourceName);
            ResourceInventory exporterEc = exchange.ExporterTerminal.ResourcePort.GetInventory("ElectricCharge");
            ResourceInventory importerEc = exchange.ImporterTerminal.ResourcePort.GetInventory("ElectricCharge");
            if (exporterInventory == null || importerInventory == null || exporterEc == null || importerEc == null
                || !exporterInventory.IsValid || !importerInventory.IsValid || !exporterEc.IsValid || !importerEc.IsValid)
                return false;

            double exportAvailable = Math.Max(0.0, exporterInventory.Amount - exchange.ExportBoundaryAmount);
            double importAvailable = Math.Min(
                Math.Max(0.0, importerInventory.Capacity - importerInventory.Amount),
                Math.Max(0.0, exchange.ImportBoundaryAmount - importerInventory.Amount));
            double mass = exchange.PlannedUnits * exchange.Density;
            double exporterBudget = Math.Max(0.0, exporterPlan.BudgetTons - exporterUsage.UsedMass);
            double importerBudget = Math.Max(0.0, importerPlan.BudgetTons - importerUsage.UsedMass);
            double exportEcBudget = RemainingElectricMass(exchange.ExporterTerminal.ElectricChargePerTon, exporterEc.Amount);
            double importEcBudget = RemainingElectricMass(exchange.ImporterTerminal.ElectricChargePerTon, importerEc.Amount);
            mass = Math.Min(mass, exportAvailable * exchange.Density);
            mass = Math.Min(mass, importAvailable * exchange.Density);
            mass = Math.Min(mass, exporterBudget);
            mass = Math.Min(mass, importerBudget);
            mass = Math.Min(mass, exportEcBudget);
            mass = Math.Min(mass, importEcBudget);
            if (!IsFinite(mass) || mass <= Epsilon) return false;
            units = mass / exchange.Density;
            return IsFinitePositive(units);
        }

        private static double RemainingElectricMass(double electricChargePerTon, double availableElectricCharge)
        {
            if (!IsFinite(electricChargePerTon) || electricChargePerTon < 0.0) return 0.0;
            if (electricChargePerTon <= 0.0) return double.PositiveInfinity;
            return Math.Max(0.0, availableElectricCharge) / electricChargePerTon;
        }

        private static SettledExchange Failed(PlannedExchange exchange, string reason, ExchangeCommitFailureKind failureKind, string failureDetail = null)
        {
            return new SettledExchange(exchange, 0.0, 0.0, 0.0, reason, failureKind, failureDetail);
        }

        private static string FailureDetail(Exception exception)
        {
            if (exception == null) return null;
            Exception baseException = exception.GetBaseException();
            string detail = baseException.GetType().Name + ": " + (baseException.Message ?? string.Empty);
            detail = detail.Replace("\r", " ").Replace("\n", " ");
            if (detail.Length <= FailureDetailMaximumLength) return detail;
            return detail.Substring(0, FailureDetailMaximumLength - 3) + "...";
        }

        private static bool IsRollbackFailure(ExchangeCommitFailureKind kind)
        {
            return kind == ExchangeCommitFailureKind.ExporterRollbackFailed
                || kind == ExchangeCommitFailureKind.ImporterRollbackFailed
                || kind == ExchangeCommitFailureKind.BothRollbackFailed;
        }

        private static bool TryRollback(IResourcePortCheckpoint checkpoint)
        {
            if (checkpoint == null) return true;
            try
            {
                checkpoint.Rollback();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RequireClose(double expected, double actual, string message)
        {
            double tolerance = MutationTolerance(Math.Abs(expected));
            if (!IsFinite(actual) || Math.Abs(expected - actual) > tolerance)
                throw new InvalidOperationException(message
                    + " expected=" + expected.ToString("R", CultureInfo.InvariantCulture)
                    + ", actual=" + actual.ToString("R", CultureInfo.InvariantCulture) + ".");
        }

        private static double MutationTolerance(double requested)
        {
            if (!IsFinite(requested) || requested <= 0.0) return 0.0;
            double tolerance = requested * MutationToleranceFraction;
            return tolerance < requested ? tolerance : 0.0;
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0.0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string Key(string bodyName, string resourceName)
        {
            return (bodyName ?? string.Empty) + "\0" + (resourceName ?? string.Empty);
        }

        private sealed class Usage
        {
            internal double UsedMass;
            internal double ExportedMass;
            internal double ImportedMass;
            internal double ExporterEc;
            internal double ImporterEc;
        }
    }
}
