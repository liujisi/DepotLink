using System;
using System.Collections.Generic;
using System.Reflection;
using DepotLink.Api;
using DepotLink.Infrastructure;
using KSP.Localization;
using KSP.UI.Screens;
using UnityEngine;

namespace DepotLink.UI
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public sealed class DepotLinkUiController : MonoBehaviour
    {
        private const string InputLockName = "DepotLinkManagementWindow";
        private const float RefreshIntervalSeconds = 1.0f;
        private const ApplicationLauncher.AppScenes VisibleScenes =
            ApplicationLauncher.AppScenes.SPACECENTER |
            ApplicationLauncher.AppScenes.TRACKSTATION |
            ApplicationLauncher.AppScenes.FLIGHT;

        private static DepotLinkUiController instance;
        private readonly DepotLinkManagementWindow window = new DepotLinkManagementWindow();
        private readonly IUiPresentationResolver presentationResolver = new KspUiPresentationResolver();
        private ApplicationLauncherButton button;
        private Texture2D icon;
        private IDepotLinkService service;
        private ManagementViewModel viewModel;
        private readonly Queue<Action> pendingCommands = new Queue<Action>();
        private Rect windowRect = new Rect(0f, 0f, 0f, 0f);
        private Rect launcherRect = new Rect(0f, 0f, 0f, 0f);
        private Rect hoverBridgeRect = new Rect(0f, 0f, 0f, 0f);
        private float nextRefresh;
        private bool visible;
        private bool hoverBridgeActive;
        private bool inputLocked;
        private bool launcherRegistrationStarted;
        private int switchSaveVersion;

        public static void OpenManagementWindow()
        {
            if (instance != null) instance.OpenFromPaw();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            BindCurrentService();
            GameEvents.onGUIApplicationLauncherReady.Add(OnLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(OnLauncherDestroyed);
            GameEvents.onGameSceneLoadRequested.Add(OnSceneLoadRequested);
        }

        private void Start()
        {
            if (ApplicationLauncher.Ready) OnLauncherReady();
        }

        private void Update()
        {
            while (pendingCommands.Count > 0)
            {
                Action command = pendingCommands.Dequeue();
                command();
                Refresh();
            }

            if (!visible || Time.realtimeSinceStartup < nextRefresh) return;
            Refresh();
        }

        private void OnGUI()
        {
            if (!IsManagementScene())
            {
                if (visible) Hide();
                ReleaseInputLock();
                return;
            }

            launcherRect = GetLauncherRect();
            UpdateVisibility();
            if (!visible)
            {
                ReleaseInputLock();
                return;
            }

            bool launcherAtTop = ApplicationLauncher.Instance != null && ApplicationLauncher.Instance.IsPositionedAtTop;
            Rect previousRect = windowRect;
            Rect renderedRect = window.Render(viewModel, QueueCommand, RequestRefresh,
                RequestVesselSwitch, launcherAtTop, UiMetrics.Value(40f), launcherRect);
            if (!visible)
            {
                ReleaseInputLock();
                return;
            }

            Vector2 mousePosition = Mouse.screenPos;
            if (WindowInteraction.ShouldStartHoverBridge(previousRect, renderedRect, mousePosition))
            {
                hoverBridgeRect = previousRect;
                hoverBridgeActive = true;
            }
            else if (hoverBridgeActive
                && !WindowInteraction.IsHoverBridgeActive(renderedRect, hoverBridgeRect, mousePosition))
            {
                hoverBridgeRect = new Rect(0f, 0f, 0f, 0f);
                hoverBridgeActive = false;
            }
            windowRect = renderedRect;

            bool mouseOver = IsPanelHovered();
            if (!mouseOver && Event.current.type == EventType.MouseDown) window.ClearKeyboardFocusInGui();
            bool shouldLock = WindowInteraction.ShouldHoldInputLock(visible, mouseOver, window.HasTextFieldFocus);
            if (shouldLock && !inputLocked)
            {
                InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, InputLockName);
                inputLocked = true;
            }
            else if (!shouldLock)
            {
                ReleaseInputLock();
            }
        }

        private void OnDestroy()
        {
            Hide();
            GameEvents.onGUIApplicationLauncherReady.Remove(OnLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(OnLauncherDestroyed);
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneLoadRequested);
            RemoveButton();
            if (icon != null) Destroy(icon);
            if (instance == this) instance = null;
        }

        private void OnLauncherReady()
        {
            // KSP can raise launcher callbacks recursively while AddModApplication is
            // still running. Guard before invoking it, not after it returns.
            if (!ShouldStartLauncherRegistration(ApplicationLauncher.Ready, launcherRegistrationStarted)
                || button != null) return;
            launcherRegistrationStarted = true;
            if (icon == null) icon = ToolbarIcon.Create();
            MethodInfo addMethod = SelectLauncherAddMethod(typeof(ApplicationLauncher).GetMethods());
            if (addMethod == null)
            {
                launcherRegistrationStarted = false;
                DepotLinkLog.Error("Stock application launcher API was not found.");
                return;
            }

            // AddModApplication exposes Unity's optional Animator type in its signature.
            // Invoke it dynamically so the core assembly keeps the foundation reference set.
            try
            {
                button = (ApplicationLauncherButton)addMethod.Invoke(
                    ApplicationLauncher.Instance,
                    new object[] { null, null, null, null, null, null, VisibleScenes, icon });
            }
            catch (Exception exception)
            {
                launcherRegistrationStarted = false;
                DepotLinkLog.Error("Stock application launcher registration failed: " + exception.GetBaseException().Message);
            }
        }

        internal static bool ShouldStartLauncherRegistration(bool launcherReady, bool registrationStarted)
        {
            return launcherReady && !registrationStarted;
        }

        internal static MethodInfo SelectLauncherAddMethod(MethodInfo[] methods)
        {
            if (methods == null) return null;
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name != "AddModApplication") continue;
                ParameterInfo[] parameters = methods[i].GetParameters();
                if (parameters.Length == 8 && parameters[7].ParameterType.IsAssignableFrom(typeof(Texture2D))) return methods[i];
            }
            return null;
        }

        private void OnLauncherDestroyed()
        {
            button = null;
            launcherRegistrationStarted = false;
            Hide(false);
        }

        private void OnSceneLoadRequested(GameScenes scene)
        {
            Hide();
        }

        private void Show()
        {
            if (!IsManagementScene()) return;
            visible = true;
            if (viewModel != null) viewModel.BeginPanelSession();
            Refresh();
        }

        private void OpenFromPaw()
        {
            if (!IsManagementScene()) return;
            SetToolbarToggle(true);
            Show();
        }

        private void Hide()
        {
            Hide(true);
        }

        private void Hide(bool resetToolbarToggle)
        {
            visible = false;
            if (viewModel != null) viewModel.EndPanelSession();
            pendingCommands.Clear();
            window.ClearKeyboardFocus();
            windowRect = new Rect(0f, 0f, 0f, 0f);
            launcherRect = new Rect(0f, 0f, 0f, 0f);
            hoverBridgeRect = new Rect(0f, 0f, 0f, 0f);
            hoverBridgeActive = false;
            ReleaseInputLock();
            if (resetToolbarToggle) SetToolbarToggle(false);
        }

        private void QueueCommand(Action command)
        {
            if (command != null) pendingCommands.Enqueue(command);
        }

        private void RequestRefresh()
        {
            nextRefresh = 0f;
        }

        private void Refresh()
        {
            BindCurrentService();
            viewModel.Refresh(GetCurrentBodyName(), Time.realtimeSinceStartup);
            nextRefresh = Time.realtimeSinceStartup + RefreshIntervalSeconds;
        }

        private void RequestVesselSwitch(TerminalRow terminal)
        {
            if (terminal == null) return;
            string vesselName = string.IsNullOrWhiteSpace(terminal.VesselName)
                ? terminal.Handle.VesselId.ToString()
                : terminal.VesselName;
            string title = Localizer.Format("#LOC_DepotLink_UI_SwitchVesselTitle");
            string message = Localizer.Format("#LOC_DepotLink_UI_SwitchVesselConfirm", vesselName);
            PopupDialog.SpawnPopupDialog(
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new MultiOptionDialog(
                    "DepotLinkSwitchVessel",
                    message,
                    title,
                    HighLogic.UISkin,
                    new DialogGUIButton(Localizer.Format("#LOC_DepotLink_UI_Yes"),
                        () => SwitchToVessel(terminal.Handle)),
                    new DialogGUIButton(Localizer.Format("#LOC_DepotLink_UI_Cancel"), () => { })),
                false,
                HighLogic.UISkin,
                true,
                string.Empty);
        }

        private void SwitchToVessel(TerminalHandle handle)
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.flightState == null)
            {
                DepotLinkLog.Warning("Cannot switch vessels because the current flight state is unavailable.");
                return;
            }

            int protoIndex = HighLogic.CurrentGame.flightState.protoVessels.FindLastIndex(
                item => item != null && item.vesselID == handle.VesselId);
            if (protoIndex < 0)
            {
                DepotLinkLog.Warning("Cannot switch vessels because the selected vessel no longer exists.");
                return;
            }

            string saveName = "DepotLink_Goto_" + switchSaveVersion.ToString();
            switchSaveVersion = (switchSaveVersion + 1) % 4;
            string saveGame = GamePersistence.SaveGame(saveName, HighLogic.SaveFolder, SaveMode.OVERWRITE);
            if (HighLogic.LoadedSceneIsFlight)
            {
                Vessel vessel = FindVessel(handle.VesselId);
                if (vessel == null || !FlightGlobals.SetActiveVessel(vessel))
                    DepotLinkLog.Warning("KSP could not activate the selected vessel.");
                return;
            }
            FlightDriver.StartAndFocusVessel(saveGame, protoIndex);
        }

        private static Vessel FindVessel(Guid vesselId)
        {
            if (FlightGlobals.Vessels == null) return null;
            for (int i = 0; i < FlightGlobals.Vessels.Count; i++)
                if (FlightGlobals.Vessels[i] != null && FlightGlobals.Vessels[i].id == vesselId)
                    return FlightGlobals.Vessels[i];
            return null;
        }

        private Rect GetLauncherRect()
        {
            if (button == null) return Rect.zero;
            try
            {
                FieldInfo toggleField = button.GetType().GetField("toggleButton",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Component component = toggleField == null ? null : toggleField.GetValue(button) as Component;
                RectTransform transform = component == null ? null : component.transform as RectTransform;
                if (transform == null) return Rect.zero;
                var corners = new Vector3[4];
                transform.GetWorldCorners(corners);
                var screenPoints = new Vector2[corners.Length];
                Canvas canvas = transform.GetComponentInParent<Canvas>();
                Camera camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay
                    ? null
                    : canvas.worldCamera;
                for (int i = 0; i < corners.Length; i++)
                    screenPoints[i] = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                return ScreenPointsToOnGuiRect(screenPoints, Screen.height);
            }
            catch (Exception exception)
            {
                DepotLinkLog.Warning("Could not read the toolbar button position: "
                    + exception.GetBaseException().Message);
                return Rect.zero;
            }
        }

        internal static Rect ScreenPointsToOnGuiRect(Vector2[] screenPoints, float screenHeight)
        {
            if (screenPoints == null || screenPoints.Length == 0) return Rect.zero;

            float xMin = float.PositiveInfinity;
            float xMax = float.NegativeInfinity;
            float yMin = float.PositiveInfinity;
            float yMax = float.NegativeInfinity;
            for (int i = 0; i < screenPoints.Length; i++)
            {
                Vector2 point = screenPoints[i];
                float guiY = screenHeight - point.y;
                xMin = Mathf.Min(xMin, point.x);
                xMax = Mathf.Max(xMax, point.x);
                yMin = Mathf.Min(yMin, guiY);
                yMax = Mathf.Max(yMax, guiY);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private void UpdateVisibility()
        {
            if (!IsManagementScene())
            {
                if (visible) Hide();
                return;
            }

            bool panelHover = IsPanelHovered();
            bool launcherHover = button != null && button.IsHovering;
            bool launcherToggle = IsToolbarToggleActive();
            bool shouldShow = button != null
                && WindowInteraction.ShouldShowPanel(launcherToggle, launcherHover, panelHover);
            if (shouldShow)
            {
                if (!visible) Show();
            }
            else if (visible)
            {
                Hide();
            }
        }

        private bool IsPanelHovered()
        {
            if (!visible || windowRect.width <= 0f || windowRect.height <= 0f) return false;
            Vector2 mousePosition = Mouse.screenPos;
            if (windowRect.Contains(mousePosition))
            {
                hoverBridgeRect = new Rect(0f, 0f, 0f, 0f);
                hoverBridgeActive = false;
                return true;
            }

            Rect toolbarCorridor = WindowInteraction.ComputeToolbarHoverCorridor(
                windowRect, launcherRect, UiMetrics.Value(2f));
            if (toolbarCorridor.Contains(mousePosition)) return true;

            if (!hoverBridgeActive) return false;
            if (WindowInteraction.IsHoverBridgeActive(windowRect, hoverBridgeRect, mousePosition)) return true;
            hoverBridgeRect = new Rect(0f, 0f, 0f, 0f);
            hoverBridgeActive = false;
            return false;
        }

        private bool IsToolbarToggleActive()
        {
            if (button == null) return false;
            try
            {
                FieldInfo toggleField = button.GetType().GetField("toggleButton",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                object toggleButton = toggleField == null ? null : toggleField.GetValue(button);
                if (toggleButton == null) return false;
                PropertyInfo valueProperty = toggleButton.GetType().GetProperty("Value",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return valueProperty != null && (bool)valueProperty.GetValue(toggleButton, null);
            }
            catch (Exception exception)
            {
                DepotLinkLog.Warning("Could not read the toolbar toggle state: " + exception.GetBaseException().Message);
                return false;
            }
        }

        private void SetToolbarToggle(bool active)
        {
            if (button == null) return;
            if (IsToolbarToggleActive() == active) return;
            MethodInfo method = button.GetType().GetMethod(active ? "SetTrue" : "SetFalse",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(bool) }, null);
            if (method == null)
            {
                DepotLinkLog.Warning("Could not find the toolbar toggle method for " + (active ? "open" : "close") + ".");
                return;
            }

            try
            {
                // Match Kerbalism's polled launcher lifecycle: synchronize only the stock
                // toggle value and let OnGUI decide whether the panel should be visible.
                method.Invoke(button, new object[] { false });
            }
            catch (Exception exception)
            {
                DepotLinkLog.Warning("Could not set the toolbar toggle: " + exception.GetBaseException().Message);
            }
        }

        private void BindCurrentService()
        {
            IDepotLinkService current = DepotLinkUiService.Current;
            if (ReferenceEquals(current, service)) return;
            service = current;
            viewModel = new ManagementViewModel(service, presentationResolver);
            if (visible) viewModel.BeginPanelSession();
        }

        private static string GetCurrentBodyName()
        {
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.currentMainBody != null)
                return FlightGlobals.currentMainBody.bodyName;
            CelestialBody home = FlightGlobals.GetHomeBody();
            return home == null ? null : home.bodyName;
        }

        private static bool IsManagementScene()
        {
            return HighLogic.LoadedScene == GameScenes.SPACECENTER
                || HighLogic.LoadedScene == GameScenes.TRACKSTATION
                || HighLogic.LoadedScene == GameScenes.FLIGHT;
        }

        private void ReleaseInputLock()
        {
            if (!inputLocked) return;
            InputLockManager.RemoveControlLock(InputLockName);
            inputLocked = false;
        }

        private void RemoveButton()
        {
            if (button != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(button);
            button = null;
            launcherRegistrationStarted = false;
        }
    }
}
