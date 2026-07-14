using System;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Resources;

namespace DepotLink.Transactions
{
    public sealed class ResourcePolicyEvaluation
    {
        internal ResourcePolicyEvaluation(
            bool valid,
            string errorCode,
            ResourceRole role,
            double requestedUnits,
            double boundaryAmount,
            string stateCode,
            bool isActive)
        {
            Valid = valid;
            ErrorCode = errorCode;
            Role = role;
            RequestedUnits = requestedUnits;
            BoundaryAmount = boundaryAmount;
            StateCode = stateCode;
            IsActive = isActive;
        }

        public bool Valid { get; }
        public string ErrorCode { get; }
        public ResourceRole Role { get; }
        public double RequestedUnits { get; }
        public double BoundaryAmount { get; }
        public string StateCode { get; }
        public bool IsActive { get; }
        public bool Fulfilled => Valid && RequestedUnits <= 0.0;
    }

    public static class ResourcePolicyEvaluator
    {
        private const double AbsoluteAmountTolerance = 1e-12;
        private const double RelativeAmountTolerance = 1e-12;

        public static ResourcePolicyEvaluation Evaluate(ResourcePolicy policy, ResourceInventory inventory)
        {
            return Evaluate(policy, inventory, false);
        }

        public static ResourcePolicyEvaluation Evaluate(ResourcePolicy policy, ResourceInventory inventory, bool wasActive)
        {
            if (policy == null) return Invalid("invalid-policy");
            if (inventory == null || !inventory.IsValid) return Invalid("invalid-resource");
            if (!string.Equals(policy.ResourceName, inventory.ResourceName, StringComparison.Ordinal))
                return Invalid("resource-name-mismatch");

            double targetAmount = policy.TargetPercent * inventory.Capacity;
            if (!IsFinite(targetAmount) || targetAmount < 0.0 || targetAmount > inventory.Capacity)
                return Invalid("invalid-target-percent");

            double marginAmount = policy.MarginPercent * inventory.Capacity;
            if (!IsFinite(marginAmount) || marginAmount < 0.0)
                return Invalid("invalid-margin-percent");

            double triggerAmount;
            bool active;
            if (policy.Role == ResourceRole.Import)
            {
                triggerAmount = Math.Max(0.0, targetAmount - marginAmount);
                active = wasActive || inventory.Amount < triggerAmount;
            }
            else if (policy.Role == ResourceRole.Export)
            {
                triggerAmount = Math.Min(inventory.Capacity, targetAmount + marginAmount);
                active = wasActive || inventory.Amount > triggerAmount;
            }
            else
                return Invalid("invalid-resource-role");

            double requestedUnits = policy.Role == ResourceRole.Import
                ? (active ? Math.Max(0.0, targetAmount - inventory.Amount) : 0.0)
                : (active ? Math.Max(0.0, inventory.Amount - targetAmount) : 0.0);
            double amountTolerance = Math.Max(AbsoluteAmountTolerance, inventory.Capacity * RelativeAmountTolerance);
            if (requestedUnits <= amountTolerance) requestedUnits = 0.0;
            if (requestedUnits <= 0.0) active = false;

            string stateCode = requestedUnits > 0.0
                ? policy.Role == ResourceRole.Import ? ExchangeStateCodes.Requesting : ExchangeStateCodes.Offering
                : ExchangeStateCodes.Fulfilled;
            return new ResourcePolicyEvaluation(true, null, policy.Role, requestedUnits, targetAmount, stateCode, active);
        }

        private static ResourcePolicyEvaluation Invalid(string code)
        {
            return new ResourcePolicyEvaluation(false, code, ResourceRole.Import, 0.0, 0.0, ExchangeStateCodes.Blocked, false);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
