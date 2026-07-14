using System;
using System.Collections.Generic;
using DepotLink.Domain;

namespace DepotLink.Api
{
    public sealed class ResourcePolicyUpdate
    {
        public ResourcePolicyUpdate(string resourceName, ResourceRole role)
            : this(resourceName, role, ResourcePolicy.DefaultTargetPercent(role))
        {
        }

        public ResourcePolicyUpdate(string resourceName, ResourceRole role, double targetPercent)
            : this(resourceName, role, targetPercent, ResourcePolicy.DefaultMarginPercent)
        {
        }

        public ResourcePolicyUpdate(string resourceName, ResourceRole role, double targetPercent, double marginPercent)
        {
            ResourceName = resourceName;
            Role = role;
            TargetPercent = targetPercent;
            MarginPercent = marginPercent;
        }

        public string ResourceName { get; }
        public ResourceRole Role { get; }
        public double TargetPercent { get; }
        public double MarginPercent { get; }
    }

    public sealed class SoiExchangeSnapshot
    {
        public SoiExchangeSnapshot(string bodyName, IReadOnlyList<ExchangeResourceSnapshot> resources)
        {
            SnapshotValidation.Identifier(bodyName, nameof(bodyName));
            SnapshotValidation.Members(resources, nameof(resources));

            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < resources.Count; i++)
            {
                if (!names.Add(resources[i].ResourceName))
                    throw new ArgumentException("Exchange resources must be unique.", nameof(resources));
            }

            BodyName = bodyName;
            Resources = new List<ExchangeResourceSnapshot>(resources).AsReadOnly();
        }

        public string BodyName { get; }
        public IReadOnlyList<ExchangeResourceSnapshot> Resources { get; }
    }

    public sealed class ExchangeResourceSnapshot
    {
        public ExchangeResourceSnapshot(
            string resourceName,
            double offeredUnits,
            double requestedUnits,
            double matchedUnits)
            : this(
                resourceName,
                offeredUnits,
                requestedUnits,
                matchedUnits,
                offeredUnits - matchedUnits,
                requestedUnits - matchedUnits)
        {
        }

        public ExchangeResourceSnapshot(
            string resourceName,
            double offeredUnits,
            double requestedUnits,
            double matchedUnits,
            double unfulfilledOfferUnits,
            double unfulfilledRequestUnits)
        {
            SnapshotValidation.Identifier(resourceName, nameof(resourceName));
            SnapshotValidation.FiniteNonNegative(offeredUnits, nameof(offeredUnits));
            SnapshotValidation.FiniteNonNegative(requestedUnits, nameof(requestedUnits));
            SnapshotValidation.FiniteNonNegative(matchedUnits, nameof(matchedUnits));
            SnapshotValidation.FiniteNonNegative(unfulfilledOfferUnits, nameof(unfulfilledOfferUnits));
            SnapshotValidation.FiniteNonNegative(unfulfilledRequestUnits, nameof(unfulfilledRequestUnits));
            if (matchedUnits > offeredUnits) throw new ArgumentOutOfRangeException(nameof(matchedUnits));
            if (matchedUnits > requestedUnits) throw new ArgumentOutOfRangeException(nameof(matchedUnits));
            if (!SnapshotValidation.NearlyEqual(unfulfilledOfferUnits, offeredUnits - matchedUnits))
                throw new ArgumentException("Unfulfilled offer must equal offered units minus matched units.", nameof(unfulfilledOfferUnits));
            if (!SnapshotValidation.NearlyEqual(unfulfilledRequestUnits, requestedUnits - matchedUnits))
                throw new ArgumentException("Unfulfilled request must equal requested units minus matched units.", nameof(unfulfilledRequestUnits));

            ResourceName = resourceName;
            OfferedUnits = offeredUnits;
            RequestedUnits = requestedUnits;
            MatchedUnits = matchedUnits;
            UnfulfilledOfferUnits = unfulfilledOfferUnits;
            UnfulfilledRequestUnits = unfulfilledRequestUnits;
        }

        public string ResourceName { get; }
        public double OfferedUnits { get; }
        public double RequestedUnits { get; }
        public double MatchedUnits { get; }
        public double UnfulfilledOfferUnits { get; }
        public double UnfulfilledRequestUnits { get; }
    }
}
