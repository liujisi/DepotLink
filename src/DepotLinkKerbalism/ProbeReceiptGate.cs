using System;
using System.Collections.Generic;

namespace DepotLinkKerbalism
{
    internal static class ProbeReceiptGate
    {
        internal static bool Validate(Vessel vessel, out string status)
        {
            status = null;
            PartResourceLibrary library = PartResourceLibrary.Instance;
            if (library == null || library.resourceDefinitions == null)
            {
                status = "receipt-definition-library-missing";
                return false;
            }

            PartResourceDefinition definition = library.GetDefinition(ProductionSettlementBackend.ReceiptResource);
            if (definition == null)
            {
                status = "receipt-definition-missing-or-duplicate";
                return false;
            }

            var names = new List<string>();
            foreach (PartResourceDefinition candidate in library.resourceDefinitions)
                names.Add(candidate == null ? null : candidate.name);

            string definitionError;
            if (!ProbeMath.TryValidateReceiptDefinition(
                ProductionSettlementBackend.ReceiptResource,
                definition.name,
                definition.density,
                definition.isVisible,
                names,
                out definitionError))
            {
                status = definitionError;
                return false;
            }

            bool physicalTank = false;
            bool protoTank = false;
            if (vessel != null && vessel.parts != null)
            {
                foreach (Part part in vessel.parts)
                {
                    if (part == null || part.Resources == null) continue;
                    foreach (PartResource resource in part.Resources)
                    {
                        if (resource != null && string.Equals(resource.resourceName, ProductionSettlementBackend.ReceiptResource, StringComparison.Ordinal))
                        {
                            physicalTank = true;
                            break;
                        }
                    }
                    if (physicalTank) break;
                }
            }

            ProtoVessel proto = vessel == null ? null : vessel.protoVessel;
            if (proto != null && proto.protoPartSnapshots != null)
            {
                foreach (ProtoPartSnapshot part in proto.protoPartSnapshots)
                {
                    if (part == null || part.resources == null) continue;
                    foreach (ProtoPartResourceSnapshot resource in part.resources)
                    {
                        if (resource != null && string.Equals(resource.resourceName, ProductionSettlementBackend.ReceiptResource, StringComparison.Ordinal))
                        {
                            protoTank = true;
                            break;
                        }
                    }
                    if (protoTank) break;
                }
            }

            if (physicalTank && protoTank)
            {
                status = "receipt-physical-and-proto-tank";
                return false;
            }
            if (physicalTank)
            {
                status = "receipt-physical-tank";
                return false;
            }
            if (protoTank)
            {
                status = "receipt-proto-tank";
                return false;
            }
            return true;
        }
    }
}
