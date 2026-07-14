using System;
using System.Collections.Generic;

namespace DepotLink.Resources
{
    public abstract class VesselResourcePort : IVesselResourcePort
    {
        private const double RollbackTolerance = 1e-12;
        private const double RemainderToleranceFraction = 1e-6;
        private readonly List<IResourceTank> tanks;

        protected VesselResourcePort(IEnumerable<IResourceTank> tanks)
        {
            if (tanks == null) throw new ArgumentNullException(nameof(tanks));
            this.tanks = new List<IResourceTank>(tanks);
        }

        public ResourceInventory GetInventory(string resourceName)
        {
            double amount = 0.0;
            double capacity = 0.0;
            if (string.IsNullOrWhiteSpace(resourceName)) return new ResourceInventory(resourceName, amount, capacity);

            foreach (IResourceTank tank in tanks)
            {
                if (!IsAccessible(tank, resourceName)) continue;
                if (!IsFinite(tank.Amount) || !IsFinite(tank.MaxAmount) || tank.MaxAmount < 0.0 || tank.Amount < 0.0 || tank.Amount > tank.MaxAmount)
                    return new ResourceInventory(resourceName, double.NaN, double.NaN);
                amount += tank.Amount;
                capacity += tank.MaxAmount;
            }

            return new ResourceInventory(resourceName, amount, capacity);
        }

        public double Add(string resourceName, double requestedUnits)
        {
            if (!IsFinitePositive(requestedUnits)) return 0.0;
            var eligible = FindAccessible(resourceName);
            double totalFree = 0.0;
            foreach (IResourceTank tank in eligible) totalFree += Math.Max(0.0, tank.MaxAmount - tank.Amount);
            double target = Math.Min(requestedUnits, totalFree);
            if (target <= 0.0) return 0.0;

            double remaining = target;
            double observed = 0.0;
            double remainderTolerance = target * RemainderToleranceFraction;
            for (int index = 0; index < eligible.Count; index++)
            {
                if (remaining <= remainderTolerance) break;
                IResourceTank tank = eligible[index];
                double free = Math.Max(0.0, tank.MaxAmount - tank.Amount);
                if (free <= 0.0) continue;
                double delta = index == eligible.Count - 1
                    ? Math.Min(free, remaining)
                    : Math.Min(free, target * free / totalFree);
                double before = tank.Amount;
                SetClamped(tank, tank.Amount + delta);
                double actual = tank.Amount - before;
                observed += actual;
                remaining -= Math.Max(0.0, actual);
            }

            if (remaining > remainderTolerance)
            {
                foreach (IResourceTank tank in eligible)
                {
                    if (remaining <= remainderTolerance) break;
                    double delta = Math.Min(Math.Max(0.0, tank.MaxAmount - tank.Amount), remaining);
                    if (delta <= 0.0) continue;
                    double before = tank.Amount;
                    SetClamped(tank, tank.Amount + delta);
                    double actual = tank.Amount - before;
                    observed += actual;
                    remaining -= Math.Max(0.0, actual);
                }
            }

            return observed;
        }

        public double Remove(string resourceName, double requestedUnits)
        {
            if (!IsFinitePositive(requestedUnits)) return 0.0;
            var eligible = FindAccessible(resourceName);
            double totalAmount = 0.0;
            foreach (IResourceTank tank in eligible) totalAmount += Math.Max(0.0, tank.Amount);
            double target = Math.Min(requestedUnits, totalAmount);
            if (target <= 0.0) return 0.0;

            double remaining = target;
            double observed = 0.0;
            double remainderTolerance = target * RemainderToleranceFraction;
            for (int index = 0; index < eligible.Count; index++)
            {
                if (remaining <= remainderTolerance) break;
                IResourceTank tank = eligible[index];
                double available = Math.Max(0.0, tank.Amount);
                if (available <= 0.0) continue;
                double delta = index == eligible.Count - 1
                    ? Math.Min(available, remaining)
                    : Math.Min(available, target * available / totalAmount);
                double before = tank.Amount;
                SetClamped(tank, tank.Amount - delta);
                double actual = before - tank.Amount;
                observed += actual;
                remaining -= Math.Max(0.0, actual);
            }

            if (remaining > remainderTolerance)
            {
                foreach (IResourceTank tank in eligible)
                {
                    if (remaining <= remainderTolerance) break;
                    double delta = Math.Min(Math.Max(0.0, tank.Amount), remaining);
                    if (delta <= 0.0) continue;
                    double before = tank.Amount;
                    SetClamped(tank, tank.Amount - delta);
                    double actual = before - tank.Amount;
                    observed += actual;
                    remaining -= Math.Max(0.0, actual);
                }
            }

            return observed;
        }

        public IResourcePortCheckpoint Capture(IEnumerable<string> resourceNames)
        {
            if (resourceNames == null) throw new ArgumentNullException(nameof(resourceNames));
            var names = new HashSet<string>(resourceNames, StringComparer.Ordinal);
            var captured = new List<TankValue>();
            foreach (IResourceTank tank in tanks)
            {
                if (tank != null && tank.FlowState && names.Contains(tank.ResourceName)) captured.Add(new TankValue(tank, tank.Amount));
            }
            return new Checkpoint(captured);
        }

        private List<IResourceTank> FindAccessible(string resourceName)
        {
            var result = new List<IResourceTank>();
            foreach (IResourceTank tank in tanks)
            {
                if (!IsAccessible(tank, resourceName)) continue;
                if (!IsFinite(tank.Amount) || !IsFinite(tank.MaxAmount) || tank.MaxAmount < 0.0 || tank.Amount < 0.0 || tank.Amount > tank.MaxAmount)
                    continue;
                result.Add(tank);
            }
            return result;
        }

        private static bool IsAccessible(IResourceTank tank, string resourceName)
        {
            return tank != null && tank.FlowState && string.Equals(tank.ResourceName, resourceName, StringComparison.Ordinal);
        }

        private static void SetClamped(IResourceTank tank, double amount)
        {
            tank.Amount = Math.Max(0.0, Math.Min(tank.MaxAmount, amount));
            if (!IsFinite(tank.Amount) || tank.Amount < 0.0 || tank.Amount > tank.MaxAmount)
                throw new InvalidOperationException("Resource tank setter produced an invalid amount.");
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0.0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private sealed class TankValue
        {
            internal TankValue(IResourceTank tank, double amount)
            {
                Tank = tank;
                Amount = amount;
            }

            internal IResourceTank Tank { get; }
            internal double Amount { get; }
        }

        private sealed class Checkpoint : IResourcePortCheckpoint
        {
            private readonly IReadOnlyList<TankValue> values;

            internal Checkpoint(IReadOnlyList<TankValue> values)
            {
                this.values = values;
            }

            public void Rollback()
            {
                Exception failure = null;
                foreach (TankValue value in values)
                {
                    try
                    {
                        value.Tank.Amount = value.Amount;
                        if (!IsFinite(value.Tank.Amount) || Math.Abs(value.Tank.Amount - value.Amount) > RollbackTolerance)
                            throw new InvalidOperationException("Resource tank rollback was not accepted.");
                    }
                    catch (Exception exception) { failure = failure ?? exception; }
                }
                if (failure != null) throw new InvalidOperationException("Resource rollback failed.", failure);
            }
        }
    }

    // Runtime adapters supply loaded PartResource-backed tanks.
    public sealed class LoadedVesselResourcePort : VesselResourcePort
    {
        public LoadedVesselResourcePort(IEnumerable<IResourceTank> tanks) : base(tanks) { }
    }

    // Runtime adapters supply unloaded ProtoPartResourceSnapshot-backed tanks.
    public sealed class UnloadedVesselResourcePort : VesselResourcePort
    {
        public UnloadedVesselResourcePort(IEnumerable<IResourceTank> tanks) : base(tanks) { }
    }
}
