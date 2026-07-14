using System;
using System.Reflection;
using DepotLink.Api;
using HarmonyLib;
using UnityEngine;

namespace DepotLinkKerbalism
{
    internal static class ProductionBootstrap
    {
        private const string HarmonyId = "DepotLinkKerbalism.DeferredElectricCharge";
        private static bool checkedOnce;
        private static bool installed;
        private static readonly ProductionSettlementBackend backend = new ProductionSettlementBackend();

        internal static ProductionSettlementBackend Backend { get { return backend; } }
        internal static bool IsInstalled { get { return installed; } }

        internal static void EnsureInstalled()
        {
            if (checkedOnce) return;
            checkedOnce = true;
            // Register before compatibility work so core fails closed whenever
            // this companion is present but its exact seam is unavailable.
            if (!DeferredElectricChargeBackendRegistry.Register(backend))
            {
                backend.SetCompatibility(false, "duplicate-deferred-backend-registration");
                ProductionLog.Warning("deferred backend registration failed; core remains fail-closed");
                return;
            }

            ProbeCompatibilityReport report;
            try { report = ProbeCompatibility.Check(); }
            catch (Exception exception)
            {
                backend.SetCompatibility(false, "compatibility-check-failed");
                ProductionLog.Warning("compatibility check threw " + ProductionLog.ExceptionValue(exception));
                return;
            }
            if (!report.Compatible)
            {
                backend.SetCompatibility(false, "compatibility-failed");
                ProductionLog.Warning(report.Status + "; deferred backend is not ready");
                return;
            }

            Harmony harmony = null;
            try
            {
                harmony = new Harmony(HarmonyId);
                MethodInfo prefix = typeof(ProductionSettlementPatch).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo postfix = typeof(ProductionSettlementPatch).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo finalizer = typeof(ProductionSettlementPatch).GetMethod("Finalizer", BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(report.SyncMethod,
                    new HarmonyMethod(prefix) { priority = Priority.Last },
                    new HarmonyMethod(postfix),
                    null,
                    new HarmonyMethod(finalizer));
                Patches patches = Harmony.GetPatchInfo(report.SyncMethod);
                installed = true;
                backend.SetCompatibility(true, "ready");
                ProductionLog.Info(report.Status + "; deferred settlement Harmony patch installed method=KERBALISM.VesselResources.Sync"
                    + " harmony_id=" + HarmonyId
                    + " inventory=" + Inventory(patches));
            }
            catch (Exception exception)
            {
                if (harmony != null)
                    try { harmony.Unpatch(report.SyncMethod, HarmonyPatchType.All, HarmonyId); } catch { }
                installed = false;
                backend.SetCompatibility(false, "harmony-patch-failed");
                ProductionLog.Warning("compatible but Harmony patch installation failed: " + ProductionLog.ExceptionValue(exception));
            }
        }

        internal static void CancelAll(string reason)
        {
            backend.CancelAll(reason);
        }

        private static string Inventory(Patches patches)
        {
            if (patches == null) return "prefixes=0;postfixes=0;finalizers=0";
            return "prefixes=" + (patches.Prefixes == null ? 0 : patches.Prefixes.Count)
                + ";postfixes=" + (patches.Postfixes == null ? 0 : patches.Postfixes.Count)
                + ";finalizers=" + (patches.Finalizers == null ? 0 : patches.Finalizers.Count);
        }
    }

    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class ProductionBootstrapAddon : MonoBehaviour
    {
        private static ProductionBootstrapAddon instance;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(this); return; }
            instance = this;
            GameEvents.onGameStateLoad.Add(OnGameStateLoad);
            ProductionBootstrap.EnsureInstalled();
        }

        private void Update()
        {
            ProductionBootstrap.Backend.Update();
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            GameEvents.onGameStateLoad.Remove(OnGameStateLoad);
            ProductionBootstrap.CancelAll("bootstrap-destroyed");
            ProductionBootstrap.Backend.Reset();
        }

        private void OnGameStateLoad(ConfigNode state)
        {
            ProductionBootstrap.CancelAll("game-state-load");
            ProductionBootstrap.Backend.Reset();
        }
    }
}
