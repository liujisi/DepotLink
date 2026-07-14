namespace DepotLinkKerbalism
{
    /// <summary>At-most-once-per-real-second sampler for successful authorization telemetry.</summary>
    internal sealed class ProductionTelemetrySampler
    {
        private const double SampleIntervalSeconds = 1.0;
        private bool hasLastSample;
        private double lastSampleRealtime;

        internal bool ShouldLogSuccess(double realtimeSeconds)
        {
            if (double.IsNaN(realtimeSeconds) || double.IsInfinity(realtimeSeconds)) return false;
            if (hasLastSample && realtimeSeconds >= lastSampleRealtime
                && realtimeSeconds - lastSampleRealtime < SampleIntervalSeconds)
                return false;
            hasLastSample = true;
            lastSampleRealtime = realtimeSeconds;
            return true;
        }

        internal void Reset()
        {
            hasLastSample = false;
            lastSampleRealtime = 0.0;
        }
    }
}
