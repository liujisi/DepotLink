namespace DepotLinkKerbalism
{
    /// <summary>Pure demand-selection rule shared by the production adapter and tests.</summary>
    internal static class ProductionSettlementSelection
    {
        internal static bool IsImmediatelyResolved(double requestedTonnes, double electricChargePerTon)
        {
            return requestedTonnes <= 0.0 || electricChargePerTon <= 0.0;
        }

        internal static bool RequiresDemand(bool endpointResolved, double requestedElectricCharge)
        {
            return !endpointResolved
                && !double.IsNaN(requestedElectricCharge)
                && !double.IsInfinity(requestedElectricCharge)
                && requestedElectricCharge > 0.0;
        }
    }
}
