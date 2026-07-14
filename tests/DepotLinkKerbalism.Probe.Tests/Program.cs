using System;
using DepotLinkKerbalism;

namespace DepotLinkKerbalism.Tests
{
    internal static class Program
    {
        private static int failures;

        private static void Main()
        {
            ThroughputRateDemand();
            FulfillmentValidation();
            ReceiptDefinitionValidation();
            DemandSelectionExcludesResolvedEndpoint();
            TelemetrySamplingIsBounded();
            if (failures != 0) throw new InvalidOperationException("DepotLinkKerbalism production tests failed: " + failures);
            Console.WriteLine("DepotLinkKerbalism production tests passed.");
        }

        private static void ThroughputRateDemand()
        {
            double rate;
            double requested;
            Check(ProbeMath.TryComputeRateDemand(25.0, 1000.0, 1.0, out rate, out requested), "valid one-second demand");
            CheckEqual(25.0 * 1000.0 / ProbeMath.KerbinDaySeconds, rate, "25 t/day at 1000 EC/t has exact EC/s rate");
            CheckEqual(rate, requested, "one-second demand equals rate");

            Check(ProbeMath.TryComputeRateDemand(25.0, 1000.0, 2160000.0, out rate, out requested), "high-warp-sized elapsed demand");
            CheckEqual(2500000.0, requested, "demand scales with elapsed seconds");
            Check(ProbeMath.TryComputeRateDemand(25.0, 1000.0, 0.0, out rate, out requested), "zero elapsed keeps rate valid");
            CheckEqual(0.0, requested, "zero elapsed does not request EC");

            ProbeMath.TerminalRateMember[] stacked =
            {
                new ProbeMath.TerminalRateMember(20, 25.0, 7.0),
                new ProbeMath.TerminalRateMember(10, 25.0, 1000.0)
            };
            double throughput;
            double representativeEc;
            uint representativePart;
            int memberCount;
            string error;
            Check(ProbeMath.TryComputeTerminalRate(
                stacked,
                out throughput,
                out representativeEc,
                out representativePart,
                out memberCount,
                out rate,
                out error), "stacked terminal rate");
            CheckEqual(50.0, throughput, "stacked throughput doubles");
            CheckEqual(1000.0, representativeEc, "lowest part ID supplies EC/t");
            CheckEqual(10.0, representativePart, "lowest part ID is representative");
            CheckEqual(2.0, memberCount, "stack member count");
            CheckEqual(50.0 * 1000.0 / ProbeMath.KerbinDaySeconds, rate, "stacked EC/s rate");

            Check(!ProbeMath.TryComputeRateDemand(0.0, 1000.0, 1.0, out rate, out requested), "zero throughput rejected");
            Check(!ProbeMath.TryComputeRateDemand(25.0, 0.0, 1.0, out rate, out requested), "zero EC/t rejected");
            Check(!ProbeMath.TryComputeRateDemand(-1.0, 1000.0, 1.0, out rate, out requested), "negative throughput rejected");
            Check(!ProbeMath.TryComputeRateDemand(25.0, -1.0, 1.0, out rate, out requested), "negative EC/t rejected");
            Check(!ProbeMath.TryComputeRateDemand(25.0, 1000.0, -1.0, out rate, out requested), "negative elapsed rejected");
            Check(!ProbeMath.TryComputeRateDemand(double.NaN, 1000.0, 1.0, out rate, out requested), "nonfinite throughput rejected");
            Check(!ProbeMath.TryComputeRateDemand(25.0, double.PositiveInfinity, 1.0, out rate, out requested), "nonfinite EC/t rejected");
            Check(!ProbeMath.TryComputeRateDemand(double.MaxValue, 2.0, 1.0, out rate, out requested), "rate overflow rejected");
            Check(!ProbeMath.TryComputeRateDemand(25.0, 1000.0, double.MaxValue, out rate, out requested), "demand overflow rejected");

            Check(!ProbeMath.TryComputeTerminalRate(null, out throughput, out representativeEc, out representativePart, out memberCount, out rate, out error), "missing stack rejected");
            Check(!ProbeMath.TryComputeTerminalRate(
                new[] { new ProbeMath.TerminalRateMember(0, 25.0, 1000.0) },
                out throughput, out representativeEc, out representativePart, out memberCount, out rate, out error), "zero part ID rejected");
            Check(!ProbeMath.TryComputeTerminalRate(
                new[] { new ProbeMath.TerminalRateMember(1, 25.0, 1000.0), new ProbeMath.TerminalRateMember(1, 25.0, 1000.0) },
                out throughput, out representativeEc, out representativePart, out memberCount, out rate, out error), "duplicate part ID rejected");
            Check(!ProbeMath.TryComputeTerminalRate(
                new[] { new ProbeMath.TerminalRateMember(1, double.NaN, 1000.0) },
                out throughput, out representativeEc, out representativePart, out memberCount, out rate, out error), "invalid stack throughput rejected");
            Check(!ProbeMath.TryComputeTerminalRate(
                new[] { new ProbeMath.TerminalRateMember(1, 25.0, -1.0) },
                out throughput, out representativeEc, out representativePart, out memberCount, out rate, out error), "invalid stack EC/t rejected");
            Check(!ProbeMath.TryComputeTerminalRate(
                new[] { new ProbeMath.TerminalRateMember(1, double.MaxValue, 1.0), new ProbeMath.TerminalRateMember(2, double.MaxValue, 1.0) },
                out throughput, out representativeEc, out representativePart, out memberCount, out rate, out error), "stack throughput overflow rejected");
        }

        private static void FulfillmentValidation()
        {
            double fulfilled;
            double normalizedLeft;
            string error;
            Check(ProbeMath.TryResolveFulfillment(25.0, 1.0, out fulfilled, out normalizedLeft, out error), "left=1 accepted");
            CheckEqual(0.0, fulfilled, "left=1 is zero fulfillment");
            Check(ProbeMath.TryResolveFulfillment(25.0, 0.0, out fulfilled, out normalizedLeft, out error), "left=0 accepted");
            CheckEqual(25.0, fulfilled, "left=0 is full fulfillment");
            Check(ProbeMath.TryResolveFulfillment(25.0, 1.0 + 0.5 * ProbeMath.LeftTolerance, out fulfilled, out normalizedLeft, out error), "tiny residual clamped");
            Check(!ProbeMath.TryResolveFulfillment(25.0, 1.0001, out fulfilled, out normalizedLeft, out error), "left above range rejected");
            Check(!ProbeMath.TryResolveFulfillment(25.0, double.NaN, out fulfilled, out normalizedLeft, out error), "nonfinite left rejected");
            Check(!ProbeMath.TryResolveFulfillment(-1.0, 0.0, out fulfilled, out normalizedLeft, out error), "negative request rejected");
        }

        private static void ReceiptDefinitionValidation()
        {
            string error;
            Check(ProbeMath.TryValidateReceiptDefinition(
                "_DepotLinkReceipt",
                "_DepotLinkReceipt",
                0.0,
                false,
                new[] { "ElectricCharge", "_DepotLinkReceipt" },
                out error), "massless hidden receipt accepted");
            Check(!ProbeMath.TryValidateReceiptDefinition(
                "_DepotLinkReceipt",
                "_DepotLinkReceipt",
                0.0,
                false,
                new[] { "_DepotLinkReceipt", "_DepotLinkReceipt" },
                out error), "duplicate receipt rejected");
            Check(!ProbeMath.TryValidateReceiptDefinition(
                "_DepotLinkReceipt",
                "_DepotLinkReceipt",
                1.0,
                false,
                new[] { "_DepotLinkReceipt" },
                out error), "nonzero receipt density rejected");
            Check(!ProbeMath.TryValidateReceiptDefinition(
                "_DepotLinkReceipt",
                "_DepotLinkReceipt",
                0.0,
                true,
                new[] { "_DepotLinkReceipt" },
                out error), "visible receipt rejected");
            Check(!ProbeMath.TryValidateReceiptDefinition(
                "_DepotLinkReceipt",
                "OtherReceipt",
                0.0,
                false,
                new[] { "OtherReceipt" },
                out error), "unresolved receipt rejected");
        }

        private static void DemandSelectionExcludesResolvedEndpoint()
        {
            Check(ProductionSettlementSelection.IsImmediatelyResolved(10.0, 0.0), "zero-EC endpoint resolves immediately");
            Check(ProductionSettlementSelection.IsImmediatelyResolved(0.0, 0.0), "zero/zero request resolves immediately");
            Check(!ProductionSettlementSelection.IsImmediatelyResolved(10.0, 1.0), "positive-EC endpoint remains pending");
            Check(!ProductionSettlementSelection.IsImmediatelyResolved(double.MaxValue, double.MaxValue), "large finite request does not overflow into immediate resolution");
            Check(!ProductionSettlementSelection.RequiresDemand(true, 0.0), "zero-EC endpoint is already resolved");
            Check(!ProductionSettlementSelection.RequiresDemand(true, 5.0), "resolved endpoint is excluded even with positive EC");
            Check(ProductionSettlementSelection.RequiresDemand(false, 5.0), "pending positive endpoint requests demand");
            Check(!ProductionSettlementSelection.RequiresDemand(false, 0.0), "zero-EC pending endpoint does not request demand");
            Check(!ProductionSettlementSelection.RequiresDemand(false, double.NaN), "NaN EC demand is rejected");
            Check(!ProductionSettlementSelection.RequiresDemand(false, double.PositiveInfinity), "infinite EC demand is rejected");
        }

        private static void TelemetrySamplingIsBounded()
        {
            var sampler = new ProductionTelemetrySampler();
            Check(sampler.ShouldLogSuccess(0.0), "first success is sampled");
            Check(!sampler.ShouldLogSuccess(0.5), "successes inside one real second are suppressed");
            Check(sampler.ShouldLogSuccess(1.0), "success at the one-second boundary is sampled");
            Check(!sampler.ShouldLogSuccess(double.NaN), "NaN realtime is rejected");
            Check(!sampler.ShouldLogSuccess(double.PositiveInfinity), "infinite realtime is rejected");
            sampler.Reset();
            Check(sampler.ShouldLogSuccess(0.1), "reset permits a new sample");
        }

        private static void Check(bool condition, string name)
        {
            if (condition) return;
            failures++;
            Console.Error.WriteLine("FAIL: " + name);
        }

        private static void CheckEqual(double expected, double actual, string name)
        {
            Check(Math.Abs(expected - actual) <= 1.0e-12, name + " expected=" + expected + " actual=" + actual);
        }
    }
}
