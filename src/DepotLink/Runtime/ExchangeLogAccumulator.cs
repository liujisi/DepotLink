using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DepotLink.Transactions;

namespace DepotLink.Runtime
{
    internal sealed class ExchangeLogAccumulator
    {
        private const double EmitIntervalSeconds = 10.0;
        private readonly Dictionary<string, Summary> summaries = new Dictionary<string, Summary>(StringComparer.Ordinal);
        private double lastEmitWallTime = double.NegativeInfinity;

        internal void Add(IEnumerable<SettledExchange> exchanges, double wallTime, Action<string> log)
        {
            if (exchanges == null) return;
            foreach (SettledExchange exchange in exchanges)
            {
                if (exchange == null || exchange.ActualUnits <= 0.0) continue;
                string key = exchange.Plan.BodyName + "\0" + exchange.Plan.ResourceName;
                Summary summary;
                if (!summaries.TryGetValue(key, out summary))
                {
                    summary = new Summary(exchange.Plan.BodyName, exchange.Plan.ResourceName);
                    summaries.Add(key, summary);
                }

                summary.Units += exchange.ActualUnits;
                summary.Tonnes += exchange.ActualTonnes;
                summary.Count++;
                summary.Exporters.Add(exchange.Plan.ExporterTerminal.VesselName ?? "<unnamed>");
                summary.Importers.Add(exchange.Plan.ImporterTerminal.VesselName ?? "<unnamed>");
            }
            EmitIfDue(wallTime, log, false);
        }

        internal void Flush(double wallTime, Action<string> log)
        {
            EmitIfDue(wallTime, log, true);
        }

        internal void Clear()
        {
            summaries.Clear();
            lastEmitWallTime = double.NegativeInfinity;
        }

        private void EmitIfDue(double wallTime, Action<string> log, bool force)
        {
            if (summaries.Count == 0 || log == null) return;
            double safeWallTime = IsFiniteNonNegative(wallTime) ? wallTime : 0.0;
            if (!force && !double.IsNegativeInfinity(lastEmitWallTime) && safeWallTime - lastEmitWallTime < EmitIntervalSeconds) return;

            foreach (Summary summary in summaries.Values.OrderBy(item => item.BodyName, StringComparer.Ordinal).ThenBy(item => item.ResourceName, StringComparer.Ordinal))
            {
                string exporters = string.Join(", ", summary.Exporters.OrderBy(item => item, StringComparer.Ordinal).Take(3));
                string importers = string.Join(", ", summary.Importers.OrderBy(item => item, StringComparer.Ordinal).Take(3));
                log("Exchange " + summary.BodyName + "/" + summary.ResourceName
                    + " moved " + Format(summary.Tonnes) + " t (" + Format(summary.Units) + " units) in "
                    + summary.Count.ToString(CultureInfo.InvariantCulture) + " match(es); exporters=" + exporters
                    + "; importers=" + importers + ".");
            }
            summaries.Clear();
            lastEmitWallTime = safeWallTime;
        }

        private static string Format(double value)
        {
            if (value == 0.0) return "0";
            if (Math.Abs(value) < 0.001) return value.ToString("0.######E+0", CultureInfo.InvariantCulture);
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }

        private sealed class Summary
        {
            internal Summary(string bodyName, string resourceName)
            {
                BodyName = bodyName;
                ResourceName = resourceName;
                Exporters = new HashSet<string>(StringComparer.Ordinal);
                Importers = new HashSet<string>(StringComparer.Ordinal);
            }

            internal string BodyName { get; }
            internal string ResourceName { get; }
            internal double Units;
            internal double Tonnes;
            internal int Count;
            internal HashSet<string> Exporters { get; }
            internal HashSet<string> Importers { get; }
        }
    }
}
