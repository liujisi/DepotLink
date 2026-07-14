using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DepotLink.Api;

namespace DepotLink.Runtime
{
    internal sealed class KerbalismResourceCacheAdapter : IResourceCacheInvalidator
    {
        private readonly Action<Vessel> purgeVessel;
        private readonly Action<ProtoVessel> purgeProtoVessel;

        private KerbalismResourceCacheAdapter(ResourceCacheAdapterState state, string statusCode, Action<Vessel> purgeVessel, Action<ProtoVessel> purgeProtoVessel)
        {
            State = state; StatusCode = statusCode; this.purgeVessel = purgeVessel; this.purgeProtoVessel = purgeProtoVessel;
        }

        internal ResourceCacheAdapterState State { get; }
        internal string StatusCode { get; }

        internal static KerbalismResourceCacheAdapter Bind(IEnumerable<Assembly> assemblies = null)
        {
            Assembly assembly = (assemblies ?? AppDomain.CurrentDomain.GetAssemblies()).FirstOrDefault(item => string.Equals(item.GetName().Name, "Kerbalism", StringComparison.OrdinalIgnoreCase));
            if (assembly == null) return new KerbalismResourceCacheAdapter(ResourceCacheAdapterState.NotPresent, "not-present", null, null);
            return BindAssembly(assembly);
        }

        internal static KerbalismResourceCacheAdapter BindAssembly(Assembly assembly)
        {
            if (assembly == null) return Failed();
            try
            {
                Type cache = assembly.GetType("KERBALISM.ResourceCache", false);
                if (cache == null) return Failed();
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                MethodInfo vesselMethod = cache.GetMethod("Purge", flags, null, new[] { typeof(Vessel) }, null);
                MethodInfo protoMethod = cache.GetMethod("Purge", flags, null, new[] { typeof(ProtoVessel) }, null);
                if (vesselMethod == null || protoMethod == null) return Failed();
                return new KerbalismResourceCacheAdapter(ResourceCacheAdapterState.Ready, "ready", (Action<Vessel>)Delegate.CreateDelegate(typeof(Action<Vessel>), vesselMethod), (Action<ProtoVessel>)Delegate.CreateDelegate(typeof(Action<ProtoVessel>), protoMethod));
            }
            catch { return Failed(); }
        }

        public void Invalidate(Vessel vessel)
        {
            if (vessel == null) throw new ArgumentNullException(nameof(vessel));
            if (State == ResourceCacheAdapterState.Ready) purgeVessel(vessel);
        }

        public void Invalidate(ProtoVessel vessel)
        {
            if (vessel == null) throw new ArgumentNullException(nameof(vessel));
            if (State != ResourceCacheAdapterState.Ready) return;
            if (vessel.vesselRef != null) purgeVessel(vessel.vesselRef);
            else purgeProtoVessel(vessel);
        }

        private static KerbalismResourceCacheAdapter Failed() => new KerbalismResourceCacheAdapter(ResourceCacheAdapterState.BindingFailed, "binding-failed", null, null);
    }
}
