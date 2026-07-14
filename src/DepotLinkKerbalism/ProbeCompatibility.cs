using System;
using System.Reflection;
using KBroker = KERBALISM.ResourceBroker;
using KInfo = KERBALISM.ResourceInfo;
using KRecipe = KERBALISM.ResourceRecipe;
using KResources = KERBALISM.VesselResources;
using KData = KERBALISM.VesselData;

namespace DepotLinkKerbalism
{
    internal sealed class ProbeCompatibilityReport
    {
        internal ProbeCompatibilityReport(bool compatible, string status, MethodInfo syncMethod)
        {
            Compatible = compatible;
            Status = status;
            SyncMethod = syncMethod;
        }

        internal bool Compatible { get; private set; }
        internal string Status { get; private set; }
        internal MethodInfo SyncMethod { get; private set; }
    }

    internal static class ProbeCompatibility
    {
        internal const string RequiredMvid = "f80c8e03-54b3-4123-a091-6faa04638581";
        internal const string RequiredVersion = "3.32.0.0";

        internal static ProbeCompatibilityReport Check()
        {
            Assembly assembly = typeof(KResources).Assembly;
            Version version = assembly.GetName().Version;
            if (!string.Equals(version == null ? string.Empty : version.ToString(), RequiredVersion, StringComparison.Ordinal))
                return Fail("version=" + (version == null ? "<null>" : version.ToString()) + "; expected=" + RequiredVersion);

            Guid mvid = assembly.ManifestModule.ModuleVersionId;
            if (!string.Equals(mvid.ToString("D"), RequiredMvid, StringComparison.OrdinalIgnoreCase))
                return Fail("mvid=" + mvid.ToString("D") + "; expected=" + RequiredMvid);

            Type[] syncParameters = { typeof(Vessel), typeof(KData), typeof(double) };
            MethodInfo sync = typeof(KResources).GetMethod(
                "Sync",
                BindingFlags.Instance | BindingFlags.Public,
                null,
                syncParameters,
                null);
            if (sync == null || sync.ReturnType != typeof(void))
                return Fail("VesselResources.Sync signature missing or changed");

            if (FindMethod(typeof(KResources), "AddRecipe", typeof(KRecipe)) == null
                || FindMethod(typeof(KResources), "GetResource", typeof(Vessel), typeof(string)) == null)
                return Fail("VesselResources recipe/resource methods missing");

            if (typeof(KRecipe).GetConstructor(new[] { typeof(KBroker) }) == null
                || FindMethod(typeof(KRecipe), "AddInput", typeof(string), typeof(double)) == null
                || FindMethod(typeof(KRecipe), "AddOutput", typeof(string), typeof(double), typeof(bool)) == null
                || typeof(KRecipe).GetField("left", BindingFlags.Instance | BindingFlags.Public) == null)
                return Fail("ResourceRecipe constructor, methods, or public left field missing");

            if (typeof(KInfo).GetProperty("Amount", BindingFlags.Instance | BindingFlags.Public) == null
                || typeof(KInfo).GetProperty("Capacity", BindingFlags.Instance | BindingFlags.Public) == null
                || typeof(KInfo).GetProperty("Deferred", BindingFlags.Instance | BindingFlags.Public) == null)
                return Fail("ResourceInfo Amount/Capacity/Deferred properties missing");

            return new ProbeCompatibilityReport(true, "compatible; version=" + RequiredVersion + "; mvid=" + RequiredMvid, sync);
        }

        private static MethodInfo FindMethod(Type type, string name, params Type[] parameters)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public, null, parameters, null);
        }

        private static ProbeCompatibilityReport Fail(string detail)
        {
            return new ProbeCompatibilityReport(false, "incompatible; " + detail, null);
        }
    }
}
