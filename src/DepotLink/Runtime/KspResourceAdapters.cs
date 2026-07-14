using DepotLink.Resources;

namespace DepotLink.Runtime
{
    internal sealed class LoadedResourceTank : IResourceTank
    {
        private readonly PartResource resource;
        internal LoadedResourceTank(PartResource resource) { this.resource = resource; }
        public string ResourceName => resource.resourceName;
        public double Amount { get => resource.amount; set => resource.amount = value; }
        public double MaxAmount => resource.maxAmount;
        public bool FlowState => resource.flowState;
    }

    internal sealed class UnloadedResourceTank : IResourceTank
    {
        private readonly ProtoPartResourceSnapshot resource;
        internal UnloadedResourceTank(ProtoPartResourceSnapshot resource) { this.resource = resource; }
        public string ResourceName => resource.resourceName;
        public double Amount { get => resource.amount; set => resource.amount = value; }
        public double MaxAmount => resource.maxAmount;
        public bool FlowState => resource.flowState;
    }
}
