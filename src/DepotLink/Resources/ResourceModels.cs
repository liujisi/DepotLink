using System;
using System.Collections.Generic;

namespace DepotLink.Resources
{
    public sealed class ResourceDefinition
    {
        public ResourceDefinition(string name, double density, bool stockTransferable, bool blacklisted = false)
        {
            Name = name;
            Density = density;
            StockTransferable = stockTransferable;
            Blacklisted = blacklisted;
        }

        public string Name { get; }
        public double Density { get; }
        public bool StockTransferable { get; }
        public bool Blacklisted { get; }

        public string TransferStatusCode
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Name)) return "definition-missing";
                if (Blacklisted || string.Equals(Name, "ElectricCharge", StringComparison.Ordinal)) return "blacklisted";
                if (!IsFinite(Density) || Density <= 0.0) return "invalid-density";
                if (!StockTransferable) return "transfer-disabled";
                return "ok";
            }
        }

        public bool IsTransferEligible => string.Equals(TransferStatusCode, "ok", StringComparison.Ordinal);

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    public sealed class ResourceInventory
    {
        public ResourceInventory(string resourceName, double amount, double capacity)
        {
            ResourceName = resourceName;
            Amount = amount;
            Capacity = capacity;
        }

        public string ResourceName { get; }
        public double Amount { get; }
        public double Capacity { get; }
        public double FreeCapacity => Math.Max(0.0, Capacity - Amount);
        public bool IsValid => IsFinite(Amount) && IsFinite(Capacity) && Amount >= 0.0 && Capacity >= Amount;

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    public interface IResourceTank
    {
        string ResourceName { get; }
        double Amount { get; set; }
        double MaxAmount { get; }
        bool FlowState { get; }
    }

    public interface IResourcePortCheckpoint
    {
        void Rollback();
    }

    public interface IVesselResourcePort
    {
        ResourceInventory GetInventory(string resourceName);
        double Add(string resourceName, double requestedUnits);
        double Remove(string resourceName, double requestedUnits);
        IResourcePortCheckpoint Capture(IEnumerable<string> resourceNames);
    }
}
