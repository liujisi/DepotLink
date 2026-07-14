using DepotLink.Configuration;
using DepotLink.Infrastructure;
using DepotLink.Api;
using DepotLink.Runtime;
using DepotLink.UI;
using System.Collections;
using UnityEngine;

namespace DepotLink.Persistence
{
    [KSPScenario(
        ScenarioCreationOptions.AddToAllGames | ScenarioCreationOptions.AddToExistingGames,
        new[] { GameScenes.SPACECENTER, GameScenes.TRACKSTATION, GameScenes.FLIGHT })]
    public sealed class DepotLinkScenario : ScenarioModule, IRuntimeState
    {
        private ConfigNode unsupportedRawState;
        private DepotLinkRuntimeService runtimeService;
        private Coroutine scheduler;
        private object runtimeGameIdentity;

        public static DepotLinkScenario Current { get; private set; }

        public double LastProcessedUt { get; internal set; }
        public bool MutationEnabled { get; private set; } = true;
        public bool StateLoaded { get; private set; }
        public string StateErrorCode { get; private set; }

        double IRuntimeState.LastProcessedUt { get => LastProcessedUt; set => LastProcessedUt = value; }
        bool IRuntimeState.MutationEnabled => MutationEnabled;
        bool IRuntimeState.IsLoaded => StateLoaded;
        string IRuntimeState.StateErrorCode => StateErrorCode;

        public override void OnAwake()
        {
            base.OnAwake();
            Current = this;
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            StateLoaded = false;
            DepotLinkSettings.EnsureLoaded();

            ExchangeStateLoadResult state = ExchangeStateSerializer.Load(node, DepotLinkLog.Warning);
            if (!state.Supported)
            {
                LastProcessedUt = state.HasLastProcessedUt ? state.LastProcessedUt : CurrentUniversalTime();
                MutationEnabled = false;
                unsupportedRawState = state.RawNode;
                StateErrorCode = state.ErrorCode ?? "unsupported-exchange-state";
                DepotLinkLog.Warning("Exchange state is read-only: " + StateErrorCode + ".");
            }
            else
            {
                LastProcessedUt = state.HasLastProcessedUt ? state.LastProcessedUt : CurrentUniversalTime();
                MutationEnabled = true;
                StateErrorCode = null;
                unsupportedRawState = null;
            }
            StateLoaded = true;
            StartRuntime();
        }

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            if (runtimeService != null) runtimeService.FlushLogs();
            if (!MutationEnabled && unsupportedRawState != null)
            {
                ExchangeStateSerializer.SaveRaw(node, unsupportedRawState);
                return;
            }

            ExchangeStateSerializer.Save(node, LastProcessedUt);
        }

        private IEnumerator Scheduler()
        {
            while (true)
            {
                yield return new WaitForFixedUpdate();
                if (HighLogic.LoadedScene == GameScenes.FLIGHT || HighLogic.LoadedScene == GameScenes.TRACKSTATION || HighLogic.LoadedScene == GameScenes.SPACECENTER)
                    runtimeService.FlushToNow();
            }
        }

        private void StartRuntime()
        {
            object currentGameIdentity = HighLogic.CurrentGame;
            if (runtimeService == null || (currentGameIdentity != null && !ReferenceEquals(runtimeGameIdentity, currentGameIdentity)))
            {
                var adapter = KerbalismResourceCacheAdapter.Bind();
                runtimeGameIdentity = currentGameIdentity;
                runtimeService = new DepotLinkRuntimeService(
                    new KspClock(),
                    new KspRuntimeStateProvider(this),
                    new KspTerminalDiscovery(),
                    adapter,
                    adapter.State,
                    adapter.StatusCode,
                    wallClock: () => Time.realtimeSinceStartup,
                    sessionSafety: KspRuntimeSessionSafetyRegistry.ForCampaign(HighLogic.SaveFolder),
                    deferredBackend: DeferredElectricChargeBackendRegistry.Current);
                DepotLinkLog.Info("Resource cache adapter: " + adapter.StatusCode + ".");
                if (scheduler == null) scheduler = StartCoroutine(Scheduler());
            }
            runtimeService.ResetForLoad(CurrentUniversalTime());
            DepotLinkUiService.SetCurrent(this, runtimeService);
        }

        private void OnDestroy()
        {
            if (scheduler != null) StopCoroutine(scheduler);
            if (runtimeService != null) runtimeService.FlushLogs();
            DepotLinkUiService.ClearCurrent(this);
            StateLoaded = false;
            if (Current == this) Current = null;
        }

        private static double CurrentUniversalTime()
        {
            double now = Planetarium.GetUniversalTime();
            return !double.IsNaN(now) && !double.IsInfinity(now) && now >= 0.0 ? now : 0.0;
        }
    }
}
