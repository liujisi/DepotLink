using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using DepotLink.Domain;
using DepotLink.Testing;
using DepotLink.UI;

namespace DepotLink.UI.Tests
{
    internal static class Program
    {
        private static int failures;

        private static int Main()
        {
            Run("empty SOIs are omitted and localized order is stable", EmptySoisAndLocalizedOrder);
            Run("collapse state survives navigation and refresh", CollapseStateSurvivesNavigation);
            Run("situation icon maps orbit surface and prelaunch", SituationIconMapping);
            Run("resource actions use exact names and defaults", ResourceActionsUseExactNames);
            Run("blocked terminal resource remains actionable for recovery", BlockedTerminalResourceRecovery);
            Run("same role clears and opposite role switches", SameRoleClearsAndOppositeSwitches);
            Run("settings is conditional on a role", SettingsIsConditional);
            Run("target normalization clamps and snaps", TargetNormalization);
            Run("navigation only moves one level", NavigationMovesOneLevel);
            Run("refresh failures retain last good presentation", RefreshFailureRetainsPresentation);
            Run("view refresh flushes runtime before reading", RefreshFlushesRuntime);
            Run("fixed panel measurement and lock helpers", FixedPanelHelpers);
            Run("zero chrome sizing and aggregate job precedence", ZeroChromeSizingAndAggregateJobPrecedence);
            Run("launcher visibility and toolbar anchoring", LauncherVisibilityAndAnchoring);
            Run("launcher screen points convert to an OnGUI rect", LauncherScreenPointRectConversion);
            Run("hover bridge only spans an eligible rect transition", HoverBridgeEligibility);
            Run("fixed row text and icon rects are centered and pixel snapped", PixelSnappedVisualGeometry);
            Run("right-click ownership treats empty focus as unowned", RightClickOwnership);
            Run("tooltips clamp above or below the hovered anchor", TooltipPlacement);
            Run("screen tooltips stay near the cursor and remain contained", ScreenTooltipPlacement);
            Run("icon paths use extensionless GameDatabase keys", IconDatabasePaths);
            Run("global rows use fixed rect subdivision", GlobalRowsUseFixedGeometry);
            Run("SOI rows reserve only the warning slot", SoiRowsUseWarningGeometry);
            Run("resource rows reserve fixed action slots", ResourceRowsUseFixedGeometry);
            Run("resource settings rows share fixed columns", ResourceSettingsRowsUseFixedGeometry);
            Run("resource filtering and observed job ETA presentation", ResourceFilteringAndJobState);
            Run("recent activity remains running until its bounded window expires", RecentActivityWindow);
            Run("balance signs sample slowly and hide zero change", BalanceSamplingAndZeroChange);
            Run("resource priority is frozen for one panel session", ResourcePriorityFreezesPerPanelSession);
            Run("job duration formatting is compact and bounded", JobDurationFormatting);
            Run("eligible inactive terminals do not warn", EligibleTerminalWarningClassification);
            Run("pending exchange states do not warn", PendingExchangeStatesDoNotWarn);
            Run("exchange and situation mappings are bounded", MappingFallbacks);

            Console.WriteLine(failures == 0 ? "DepotLink fixed-panel UI tests passed." : failures + " fixed-panel UI test(s) failed.");
            return failures == 0 ? 0 : 1;
        }

        private static void EmptySoisAndLocalizedOrder()
        {
            var model = new ManagementViewModel(new FakeDepotLinkService(CreateSnapshot()), new PrefixResolver());
            model.Refresh();
            Equal(2, model.Sois.Count);
            Equal("Mun", model.Sois[0].BodyName);
            Equal("Kerbin", model.Sois[1].BodyName);
            True(model.Sois[0].Terminals.Count > 0);
            False(ContainsSoi(model, "Duna"));
        }

        private static void CollapseStateSurvivesNavigation()
        {
            var fake = new FakeDepotLinkService(CreateSnapshot());
            var model = new ManagementViewModel(fake);
            model.Refresh();
            True(model.IsSoiExpanded("Mun"));
            model.ToggleSoi("Mun");
            False(model.IsSoiExpanded("Mun"));
            TerminalRow terminal = model.Sois[0].Terminals[0];
            True(model.OpenTerminal(terminal.Handle));
            model.NavigateUp();
            False(model.IsSoiExpanded("Mun"));
            model.Refresh();
            False(model.IsSoiExpanded("Mun"));
        }

        private static void SituationIconMapping()
        {
            var model = new ManagementViewModel(new FakeDepotLinkService(CreateSnapshot()));
            model.Refresh();
            TerminalRow orbital = FindTerminal(model, "Orbital Zeta");
            TerminalRow prelaunch = FindTerminal(model, "Prelaunch Alpha");
            Equal(SituationIcon.Orbit, orbital.SituationIcon);
            Equal(SituationIcon.Surface, prelaunch.SituationIcon);
            Equal("prelaunch", prelaunch.SituationCode);
        }

        private static void ResourceActionsUseExactNames()
        {
            var fake = new FakeDepotLinkService(CreateSnapshot());
            var model = new ManagementViewModel(fake);
            model.Refresh();
            TerminalRow terminal = FindTerminal(model, "Orbital Zeta");
            ValidationResult result = model.ApplyResourceRole(terminal.Handle, "Ore", ResourceRole.Import);
            True(result.Success);
            Equal("Ore", fake.ResourcePolicyUpdates[0].ResourceName);
            Equal(ResourceRole.Import, fake.ResourcePolicyUpdates[0].Role);
            Equal(1.0, fake.ResourcePolicyUpdates[0].TargetPercent);
            Equal(ResourcePolicy.DefaultMarginPercent, fake.ResourcePolicyUpdates[0].MarginPercent);
        }

        private static void BlockedTerminalResourceRecovery()
        {
            var handle = new TerminalHandle(Guid.NewGuid(), 77);
            var resource = new TerminalResourceSnapshot(
                "Ore", 20.0, 100.0, 20.0, 100.0, true, "ok",
                null, null, 0.0, 0.0, 0.0, "blocked");
            var terminal = new TerminalSnapshot(
                handle, "Mun", "Blocked Depot", true, "invalid-policy", 10.0,
                TerminalLocationKind.Surface, "landed", new[] { resource }, null);
            var fake = new FakeDepotLinkService(new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { terminal }));
            var model = new ManagementViewModel(fake);
            model.Refresh();
            TerminalRow row = model.Sois[0].Terminals[0];
            True(row.Resources[0].IsActionable);
            True(model.ApplyResourceRole(handle, "Ore", ResourceRole.Import).Success);
            Equal("Ore", fake.ResourcePolicyUpdates[0].ResourceName);

            var ineligibleModel = new ManagementViewModel(new FakeDepotLinkService(CreateSnapshot()));
            ineligibleModel.Refresh();
            TerminalRow eligible = FindTerminal(ineligibleModel, "Orbital Zeta");
            False(eligible.Resources.Any(item => item.ResourceName == "Xenon"));
            ValidationResult rejected = ineligibleModel.ApplyResourceRole(eligible.Handle, "Xenon", ResourceRole.Import);
            False(rejected.Success);
            Equal("resource-not-eligible", rejected.ErrorCode);
        }

        private static void SameRoleClearsAndOppositeSwitches()
        {
            var fake = new FakeDepotLinkService(CreateSnapshot());
            var model = new ManagementViewModel(fake);
            model.Refresh();
            TerminalRow terminal = FindTerminal(model, "Orbital Zeta");
            ValidationResult clear = model.ApplyResourceRole(terminal.Handle, "Ore", ResourceRole.Export);
            True(clear.Success);
            Equal("Ore", fake.LastClearedResource);
            ValidationResult switchRole = model.ApplyResourceRole(terminal.Handle, "Ore", ResourceRole.Import);
            True(switchRole.Success);
            Equal(ResourceRole.Import, fake.ResourcePolicyUpdates[fake.ResourcePolicyUpdates.Count - 1].Role);
            Equal(1.0, fake.ResourcePolicyUpdates[fake.ResourcePolicyUpdates.Count - 1].TargetPercent);
            Equal(ResourcePolicy.DefaultMarginPercent, fake.ResourcePolicyUpdates[fake.ResourcePolicyUpdates.Count - 1].MarginPercent);
        }

        private static void SettingsIsConditional()
        {
            var model = new ManagementViewModel(new FakeDepotLinkService(CreateSnapshot()));
            model.Refresh();
            TerminalRow terminal = FindTerminal(model, "Orbital Zeta");
            True(model.OpenTerminal(terminal.Handle));
            False(model.OpenResourceSettings("Xenon").Equals(true));
            True(model.OpenResourceSettings("Ore"));
            Equal(ManagementPage.ResourceSettings, model.Page);
        }

        private static void TargetNormalization()
        {
            Equal(0.0, ManagementViewModel.NormalizeTargetPercent(-1.0));
            Equal(1.0, ManagementViewModel.NormalizeTargetPercent(2.0));
            Equal(0.37, ManagementViewModel.NormalizeTargetPercent(0.374));
            Equal(0.38, ManagementViewModel.NormalizeTargetPercent(0.375));
            Equal(0.0, ManagementViewModel.NormalizeTargetPercent(double.NaN));
            Equal(0.05, ManagementViewModel.NormalizeMarginPercent(double.NaN));
            Equal(0.37, ManagementViewModel.NormalizeMarginPercent(0.374));
            Equal(1.0, ManagementViewModel.NormalizeMarginPercent(2.0));
        }

        private static void NavigationMovesOneLevel()
        {
            var model = new ManagementViewModel(new FakeDepotLinkService(CreateSnapshot()));
            model.Refresh();
            TerminalRow terminal = FindTerminal(model, "Orbital Zeta");
            True(model.OpenTerminal(terminal.Handle));
            True(model.OpenResourceSettings("Ore"));
            model.NavigateUp();
            Equal(ManagementPage.Terminal, model.Page);
            model.NavigateUp();
            Equal(ManagementPage.Global, model.Page);
            model.NavigateUp();
            Equal(ManagementPage.Global, model.Page);
        }

        private static void RefreshFailureRetainsPresentation()
        {
            var service = new ThrowingService(CreateSnapshot());
            var model = new ManagementViewModel(service);
            model.Refresh();
            int count = model.Sois.Count;
            service.Throw = true;
            model.Refresh();
            Equal("snapshot-unavailable", model.LastErrorCode);
            Equal(count, model.Sois.Count);
            Equal("Orbital Zeta", FindTerminal(model, "Orbital Zeta").VesselName);
        }

        private static void RefreshFlushesRuntime()
        {
            var service = new FakeDepotLinkService(CreateSnapshot());
            var model = new ManagementViewModel(service);
            model.Refresh();
            Equal(1, service.FlushCount);
        }

        private static void FixedPanelHelpers()
        {
            Equal(380f, UiMetrics.PanelWidth);
            Equal(16f, UiMetrics.RowHeight);
            Equal(16f, UiMetrics.IconSize);
            Equal(18f, UiMetrics.IconHitSize);
            Equal(3f, UiMetrics.SectionGap);
            Equal(8f, UiMetrics.PanelPaddingBottom);
            Equal(380f, WindowInteraction.PanelWidth);
            Equal(500f, WindowInteraction.ComputePanelHeight(500f, 900f));
            Equal(530f, WindowInteraction.ComputePanelHeight(500f, 900f, 30f));
            True(WindowInteraction.NeedsContentScroll(700f, 900f));
            True(WindowInteraction.NeedsContentScroll(700f, 900f, 30f));
            False(WindowInteraction.ShouldHoldInputLock(true, false, false));
            True(WindowInteraction.ShouldHoldInputLock(true, false, true));
        }

        private static void ZeroChromeSizingAndAggregateJobPrecedence()
        {
            Equal(500f, WindowInteraction.ComputePanelHeight(500f, 900f, 0f));
            Equal(0f, WindowInteraction.ComputePanelHeight(0f, 900f, 0f));
            False(WindowInteraction.NeedsContentScroll(500f, 900f, 0f));
            True(WindowInteraction.NeedsContentScroll(700f, 900f, 0f));

            var resolver = new RawUiPresentationResolver();
            var runningExport = new TerminalResourceSnapshot("RunningExport", 1.0, 100.0, 1.0, 100.0, true, "ok",
                ResourceRole.Export, 1.0, 10.0, 0.0, 2.0, "offering");
            var waitingExport = new TerminalResourceSnapshot("WaitingExport", 1.0, 100.0, 1.0, 100.0, true, "ok",
                ResourceRole.Export, 1.0, 10.0, 0.0, 0.0, "unfulfilled-offer");
            var standbyImport = new TerminalResourceSnapshot("StandbyImport", 1.0, 100.0, 1.0, 100.0, true, "ok",
                ResourceRole.Import, 1.0, 0.0, 0.0, 0.0, "fulfilled");
            var blockedImport = new TerminalResourceSnapshot("BlockedImport", 1.0, 100.0, 1.0, 100.0, true, "ok",
                ResourceRole.Import, 1.0, 0.0, 10.0, 0.0, "blocked");

            TerminalRow first = new TerminalRow(new TerminalSnapshot(
                new TerminalHandle(Guid.NewGuid(), 201), "Mun", "First", true, "ok", 0.0,
                TerminalLocationKind.Surface, "landed", new[] { runningExport, standbyImport }, null), resolver);
            TerminalRow second = new TerminalRow(new TerminalSnapshot(
                new TerminalHandle(Guid.NewGuid(), 202), "Mun", "Second", true, "ok", 0.0,
                TerminalLocationKind.Surface, "landed", new[] { waitingExport, blockedImport }, null), resolver);

            Equal(ResourceJobState.Running, first.ExportJobState);
            Equal(ResourceJobState.Standby, first.ImportJobState);
            Equal(ResourceJobState.Waiting, second.ExportJobState);
            Equal(ResourceJobState.Blocked, second.ImportJobState);
            Equal(ResourceJobState.Waiting,
                TerminalRow.AggregateJobState(first.ExportJobState, second.ExportJobState));
            Equal(ResourceJobState.Blocked,
                TerminalRow.AggregateJobState(first.ImportJobState, second.ImportJobState));
            Equal(ResourceJobState.None,
                TerminalRow.AggregateJobState(ResourceJobState.None, ResourceJobState.None));

        }

        private static void HoverBridgeEligibility()
        {
            var previous = new UnityEngine.Rect(100f, 200f, 240f, 300f);
            var current = new UnityEngine.Rect(100f, 400f, 240f, 100f);
            var inPreviousOnly = new UnityEngine.Vector2(120f, 250f);
            var inCurrent = new UnityEngine.Vector2(120f, 450f);
            var outsideBoth = new UnityEngine.Vector2(20f, 20f);

            True(WindowInteraction.ShouldStartHoverBridge(previous, current, inPreviousOnly));
            False(WindowInteraction.ShouldStartHoverBridge(previous, current, inCurrent));
            False(WindowInteraction.ShouldStartHoverBridge(previous, current, outsideBoth));
            False(WindowInteraction.ShouldStartHoverBridge(new UnityEngine.Rect(0f, 0f, 0f, 0f), current, inPreviousOnly));
            False(WindowInteraction.ShouldStartHoverBridge(previous, previous, inPreviousOnly));

            True(WindowInteraction.IsHoverBridgeActive(current, previous, inPreviousOnly));
            False(WindowInteraction.IsHoverBridgeActive(current, previous, inCurrent));
            False(WindowInteraction.IsHoverBridgeActive(current, previous, outsideBoth));
            False(WindowInteraction.IsHoverBridgeActive(new UnityEngine.Rect(0f, 0f, 0f, 0f), previous, inPreviousOnly));
        }

        private static void PixelSnappedVisualGeometry()
        {
            UnityEngine.Rect row = WindowInteraction.CenterTextRect(
                new UnityEngine.Rect(12.4f, 8.7f, 100.6f, 20.2f), 15.6f);
            Equal(12f, row.x);
            Equal(11f, row.y);
            Equal(101f, row.width);
            Equal(15f, row.height);

            UnityEngine.Rect icon = WindowInteraction.CenterIconRect(
                new UnityEngine.Rect(10.2f, 10.7f, 24.4f, 24.4f), 20.8f);
            Equal(12f, icon.x);
            Equal(12f, icon.y);
            Equal(21f, icon.width);
            Equal(21f, icon.height);
        }

        private static void LauncherVisibilityAndAnchoring()
        {
            True(WindowInteraction.ShouldShowPanel(true, false, false));
            True(WindowInteraction.ShouldShowPanel(false, true, false));
            True(WindowInteraction.ShouldShowPanel(false, false, true));
            False(WindowInteraction.ShouldShowPanel(false, false, false));
            True(DepotLinkUiController.ShouldStartLauncherRegistration(true, false));
            False(DepotLinkUiController.ShouldStartLauncherRegistration(true, true));
            False(DepotLinkUiController.ShouldStartLauncherRegistration(false, false));

            UnityEngine.Rect top = WindowInteraction.ComputeToolbarAnchor(1280f, 720f, 380f, 320f, true, 40f);
            Equal(860f, top.x);
            Equal(0f, top.y);
            Equal(380f, top.width);
            Equal(320f, top.height);

            UnityEngine.Rect bottom = WindowInteraction.ComputeToolbarAnchor(1280f, 720f, 380f, 320f, false, 40f);
            Equal(900f, bottom.x);
            Equal(360f, bottom.y);

            UnityEngine.Rect oversized = WindowInteraction.ComputeToolbarAnchor(300f, 200f, 420f, 320f, true, 40f);
            Equal(0f, oversized.x);
            Equal(0f, oversized.y);

            UnityEngine.Rect rightButton = WindowInteraction.ComputeToolbarAnchor(
                1280f, 720f, 380f, 320f, true, 40f,
                new UnityEngine.Rect(1236f, 200f, 40f, 40f), 4f);
            Equal(860f, rightButton.x);
            Equal(200f, rightButton.y);
            Equal(4f, rightButton.xMax - 1236f);

            UnityEngine.Rect bottomButton = WindowInteraction.ComputeToolbarAnchor(
                1280f, 720f, 380f, 320f, false, 40f,
                new UnityEngine.Rect(600f, 680f, 40f, 40f), 4f);
            Equal(900f, bottomButton.x);
            Equal(364f, bottomButton.y);
            Equal(4f, bottomButton.yMax - 680f);

            UnityEngine.Rect rightCorridor = WindowInteraction.ComputeToolbarHoverCorridor(
                new UnityEngine.Rect(852f, 200f, 380f, 320f),
                new UnityEngine.Rect(1236f, 200f, 40f, 40f), 2f);
            True(rightCorridor.Contains(new UnityEngine.Vector2(1234f, 220f)));
            False(rightCorridor.Contains(new UnityEngine.Vector2(1200f, 400f)));

            UnityEngine.Rect bottomCorridor = WindowInteraction.ComputeToolbarHoverCorridor(
                new UnityEngine.Rect(900f, 356f, 380f, 320f),
                new UnityEngine.Rect(1200f, 680f, 40f, 40f), 2f);
            True(bottomCorridor.Contains(new UnityEngine.Vector2(1220f, 678f)));
            False(bottomCorridor.Contains(new UnityEngine.Vector2(800f, 678f)));
        }

        private static void LauncherScreenPointRectConversion()
        {
            UnityEngine.Rect bounds = DepotLinkUiController.ScreenPointsToOnGuiRect(
                new[]
                {
                    new UnityEngine.Vector2(100f, 200f),
                    new UnityEngine.Vector2(40f, 500f),
                    new UnityEngine.Vector2(180f, 300f),
                    new UnityEngine.Vector2(60f, 100f)
                }, 600f);
            Equal(40f, bounds.xMin);
            Equal(180f, bounds.xMax);
            Equal(100f, bounds.yMin);
            Equal(500f, bounds.yMax);
        }

        private static void RightClickOwnership()
        {
            False(WindowInteraction.ControlOwnsEvent(0, null));
            False(WindowInteraction.ControlOwnsEvent(0, string.Empty));
            True(WindowInteraction.ControlOwnsEvent(0, "DepotLinkControl"));
            True(WindowInteraction.ControlOwnsEvent(17, string.Empty));
        }

        private static void TooltipPlacement()
        {
            var bounds = new UnityEngine.Rect(0f, 0f, 420f, 240f);
            var size = new UnityEngine.Vector2(120f, 40f);
            var topAnchor = new UnityEngine.Rect(200f, 4f, 24f, 24f);
            var topResult = UiTooltipService.CalculateRect(topAnchor, size, bounds);
            True(Contains(bounds, topResult));
            False(topResult.Overlaps(topAnchor));
            True(topResult.y > topAnchor.yMax);

            var bottomAnchor = new UnityEngine.Rect(200f, 212f, 24f, 24f);
            var bottomResult = UiTooltipService.CalculateRect(bottomAnchor, size, bounds);
            True(Contains(bounds, bottomResult));
            False(bottomResult.Overlaps(bottomAnchor));
            True(bottomResult.y + bottomResult.height < bottomAnchor.y);

            var edgeResult = UiTooltipService.CalculateRect(new UnityEngine.Rect(410f, 100f, 10f, 24f), size, bounds);
            True(Contains(bounds, edgeResult));
            False(edgeResult.Overlaps(new UnityEngine.Rect(410f, 100f, 10f, 24f)));

            var oversized = UiTooltipService.CalculateRect(new UnityEngine.Rect(10f, 10f, 20f, 20f),
                new UnityEngine.Vector2(900f, 900f), bounds);
            True(Contains(bounds, oversized));
        }

        private static void ScreenTooltipPlacement()
        {
            var panel = new UnityEngine.Rect(500f, 200f, 300f, 200f);
            var screenAnchor = new UnityEngine.Rect(620f, 302f, 24f, 24f);
            var screenBounds = new UnityEngine.Rect(0f, 0f, 1280f, 720f);
            var tooltip = UiTooltipService.CalculateRect(screenAnchor, new UnityEngine.Vector2(120f, 40f), screenBounds);
            True(Contains(screenBounds, tooltip));
            False(tooltip.Overlaps(screenAnchor));
            True(tooltip.Overlaps(panel));

            var edgePanel = new UnityEngine.Rect(80f, 20f, 100f, 200f);
            var edgeAnchor = new UnityEngine.Rect(155f, 22f, 24f, 24f);
            var edgeTooltip = UiTooltipService.CalculateRect(edgeAnchor, new UnityEngine.Vector2(120f, 40f), screenBounds);
            True(Contains(screenBounds, edgeTooltip));
            False(edgeTooltip.Overlaps(edgeAnchor));
        }

        private static void IconDatabasePaths()
        {
            Equal("DepotLink/Icons/import", UiIconAtlas.DatabasePath(UiIcon.Import));
            Equal("DepotLink/Icons/export", UiIconAtlas.DatabasePath(UiIcon.Export));
            Equal("DepotLink/Icons/battery", UiIconAtlas.DatabasePath(UiIcon.Battery));
            Equal("DepotLink/Icons/collapsed", UiIconAtlas.DatabasePath(UiIcon.Collapsed));
        }

        private static void GlobalRowsUseFixedGeometry()
        {
            var first = WindowInteraction.ComputeGlobalRowGeometry(new UnityEngine.Rect(12f, 0f, 368f, 18f), 36f, 18f, 3f);
            var second = WindowInteraction.ComputeGlobalRowGeometry(new UnityEngine.Rect(12f, 18f, 368f, 18f), 36f, 18f, 3f);
            Equal(first.Leading.x, second.Leading.x);
            Equal(first.Name.x, second.Name.x);
            Equal(first.Export.x, second.Export.x);
            Equal(first.Import.x, second.Import.x);
            Equal(first.Warning.x, second.Warning.x);
            True(first.Warning.xMax <= 380f);
            True(first.Name.xMax <= first.Export.x);
        }

        private static void SoiRowsUseWarningGeometry()
        {
            var row = new UnityEngine.Rect(12f, 0f, 368f, 16f);
            GlobalRowGeometry geometry = WindowInteraction.ComputeSoiRowGeometry(row, 16f, 18f, 3f);
            Equal(0f, geometry.Export.width);
            Equal(0f, geometry.Import.width);
            Equal(18f, geometry.Warning.width);
            Equal(331f, geometry.Name.width);
            True(geometry.Name.xMax < geometry.Warning.x);
        }

        private static void ResourceRowsUseFixedGeometry()
        {
            var row = new UnityEngine.Rect(12f, 30f, 368f, 18f);
            ResourceRowGeometry withoutSettings = WindowInteraction.ComputeResourceRowGeometry(row, 18f, 42f, 3f, false);
            ResourceRowGeometry withSettings = WindowInteraction.ComputeResourceRowGeometry(row, 18f, 42f, 3f, true);
            Equal(withoutSettings.Name.x, withSettings.Name.x);
            Equal(withoutSettings.Name.width, withSettings.Name.width);
            Equal(withoutSettings.Percent.x, withSettings.Percent.x);
            Equal(withoutSettings.Percent.width, withSettings.Percent.width);
            Equal(withoutSettings.Interest.x, withSettings.Interest.x);
            Equal(withoutSettings.Balance.x, withSettings.Balance.x);
            Equal(withoutSettings.Eta.x, withSettings.Eta.x);
            Equal(withoutSettings.Status.x, withSettings.Status.x);
            Equal(withoutSettings.Status.width, withSettings.Status.width);
            Equal(withoutSettings.Import.x, withSettings.Import.x);
            Equal(withoutSettings.Export.x, withSettings.Export.x);
            Equal(withoutSettings.Settings.x, withSettings.Settings.x);
            Equal(18f, withSettings.Import.width);
            Equal(18f, withSettings.Export.width);
            Equal(18f, withSettings.Settings.width);
            Equal(18f, withSettings.Import.height);
            Equal(18f, withSettings.Export.height);
            Equal(18f, withSettings.Settings.height);
            Equal(WindowInteraction.ResourceStatusWidth, withSettings.Status.width);
            Equal(WindowInteraction.ResourceInterestWidth, withSettings.Interest.width);
            Equal(WindowInteraction.ResourceBalanceWidth, withSettings.Balance.width);
            Equal(WindowInteraction.ResourceEtaWidth, withSettings.Eta.width);
            True(withSettings.Interest.x < withSettings.Name.x);
            True(withSettings.Percent.x < withSettings.Balance.x);
            True(withSettings.Balance.x < withSettings.Eta.x);
            True(withSettings.Eta.x < withSettings.Status.x);
            True(withSettings.Export.x < withSettings.Import.x);
            True(withSettings.Import.x < withSettings.Settings.x);
            True(withSettings.Status.x < withSettings.Export.x);
        }

        private static void ResourceSettingsRowsUseFixedGeometry()
        {
            var targetRow = new UnityEngine.Rect(12f, 30f, 368f, 18f);
            var marginRow = new UnityEngine.Rect(12f, 48f, 368f, 18f);
            ResourceSettingsRowGeometry target = WindowInteraction.ComputeResourceSettingsRowGeometry(
                targetRow, 18f, 64f, 44f, 3f);
            ResourceSettingsRowGeometry margin = WindowInteraction.ComputeResourceSettingsRowGeometry(
                marginRow, 18f, 64f, 44f, 3f);

            Equal(target.Leading.x, margin.Leading.x);
            Equal(target.Label.x, margin.Label.x);
            Equal(target.Value.x, margin.Value.x);
            Equal(target.Slider.x, margin.Slider.x);
            Equal(target.Slider.width, margin.Slider.width);
            Equal(targetRow.xMax, target.Slider.xMax);
            True(target.Leading.xMax < target.Label.x);
            True(target.Label.xMax < target.Value.x);
            True(target.Value.xMax < target.Slider.x);

            var scaledRow = new UnityEngine.Rect(18f, 60f, 552f, 27f);
            ResourceSettingsRowGeometry scaled = WindowInteraction.ComputeResourceSettingsRowGeometry(
                scaledRow, 27f, 96f, 66f, 4.5f);
            Equal(scaledRow.xMax, scaled.Slider.xMax);
            Equal(27f, scaled.Leading.width);
            Equal(96f, scaled.Label.width);
            Equal(66f, scaled.Value.width);
        }

        private static void ResourceFilteringAndJobState()
        {
            var resources = new[]
            {
                new TerminalResourceSnapshot("Running", 20.0, 100.0, 20.0, 100.0, true, "ok",
                    ResourceRole.Export, 0.25, 8.0, 0.0, 3.0, "unfulfilled-offer"),
                new TerminalResourceSnapshot("Waiting", 20.0, 100.0, 20.0, 100.0, true, "ok",
                    ResourceRole.Import, 1.0, 0.0, 10.0, 0.0, "unfulfilled-request"),
                new TerminalResourceSnapshot("PowerWait", 20.0, 100.0, 20.0, 100.0, true, "ok",
                    ResourceRole.Import, 1.0, 0.0, 10.0, 0.0, "insufficient-electric-charge"),
                new TerminalResourceSnapshot("Standby", 100.0, 100.0, 100.0, 100.0, true, "ok",
                    ResourceRole.Import, 1.0, 0.0, 0.0, 0.0, "fulfilled"),
                new TerminalResourceSnapshot("RoundedFull", 82943.999999999985, 82944.0, 82943.999999999985, 82944.0, true, "ok",
                    ResourceRole.Import, 1.0, 0.0, 1e-11, 0.0, "fulfilled"),
                new TerminalResourceSnapshot("Inactive", 0.0, 100.0, 0.0, 100.0, true, "ok"),
                new TerminalResourceSnapshot("Hidden", 0.0, 100.0, 0.0, 100.0, false, "blacklisted",
                    null, null, 0.0, 0.0, 0.0, "ineligible-resource")
            };
            var terminal = new TerminalSnapshot(
                new TerminalHandle(Guid.NewGuid(), 94), "Mun", "Jobs", true, "eligible", 10.0,
                TerminalLocationKind.Surface, "landed", resources, null);
            var snapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 10.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { terminal });
            var model = new ManagementViewModel(new FakeDepotLinkService(snapshot));
            model.Refresh();
            TerminalRow row = model.Sois[0].Terminals[0];
            Equal(6, row.Resources.Count);
            False(row.Resources.Any(item => item.ResourceName == "Hidden"));
            Equal(ResourceJobState.Running, row.Resources.Single(item => item.ResourceName == "Running").JobState);
            Equal(80.0 / 3.0, row.Resources.Single(item => item.ResourceName == "Running").EstimatedCompletionSeconds.Value);
            Equal("running", row.Resources.Single(item => item.ResourceName == "Running").JobStatusText);
            Equal("T-27s", row.Resources.Single(item => item.ResourceName == "Running").EtaText);
            True(row.Resources.Single(item => item.ResourceName == "Running").TooltipText.EndsWith("running T-27s"));
            False(row.Resources.Single(item => item.ResourceName == "Running").TooltipText.Contains("unfulfilled-offer"));
            Equal(ResourceJobState.Waiting, row.Resources.Single(item => item.ResourceName == "Waiting").JobState);
            False(row.Resources.Single(item => item.ResourceName == "Waiting").EstimatedCompletionSeconds.HasValue);
            Equal("waiting", row.Resources.Single(item => item.ResourceName == "Waiting").JobStatusText);
            True(row.Resources.Single(item => item.ResourceName == "Waiting").TooltipText.EndsWith("unfulfilled-request"));
            True(row.Resources.Single(item => item.ResourceName == "PowerWait").IsElectricChargeLimited);
            True(row.HasElectricChargeShortage);
            True(row.ElectricChargeTooltip.Contains("PowerWait"));
            Equal(ResourceJobState.Standby, row.Resources.Single(item => item.ResourceName == "Standby").JobState);
            Equal(ResourceJobState.Standby, row.Resources.Single(item => item.ResourceName == "RoundedFull").JobState);
            Equal(ResourceJobState.None, row.Resources.Single(item => item.ResourceName == "Inactive").JobState);
            Equal(string.Empty, row.Resources.Single(item => item.ResourceName == "Inactive").JobStatusText);
            Equal("Running: running T-27s", row.ExportTooltip);
            Equal("PowerWait: waiting\nRoundedFull: standby\nStandby: standby\nWaiting: waiting", row.ImportTooltip);
            False(row.ExportTooltip.Contains("partially-matched"));
            False(row.HasWarning);

            var blockedTerminal = new TerminalSnapshot(
                new TerminalHandle(Guid.NewGuid(), 95), "Mun", "Blocked Jobs", true, "invalid-policy", 10.0,
                TerminalLocationKind.Surface, "landed", new[] { resources[1] }, null);
            var blockedSnapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 10.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { blockedTerminal });
            var blockedModel = new ManagementViewModel(new FakeDepotLinkService(blockedSnapshot));
            blockedModel.Refresh();
            Equal(ResourceJobState.Blocked, blockedModel.Sois[0].Terminals[0].Resources[0].JobState);

            var runtimeBlockedSnapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 10.0, ResourceCacheAdapterState.NotPresent, "not-present", false),
                new SoiExchangeSnapshot[0], new[] { terminal });
            var runtimeBlockedModel = new ManagementViewModel(new FakeDepotLinkService(runtimeBlockedSnapshot));
            runtimeBlockedModel.Refresh();
            Equal(ResourceJobState.Blocked, runtimeBlockedModel.Sois[0].Terminals[0].Resources.Single(item => item.ResourceName == "Waiting").JobState);

            var adapterAbsentSnapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 10.0, ResourceCacheAdapterState.NotPresent, "not-present", true),
                new SoiExchangeSnapshot[0], new[] { terminal });
            var adapterAbsentModel = new ManagementViewModel(new FakeDepotLinkService(adapterAbsentSnapshot));
            adapterAbsentModel.Refresh();
            Equal(ResourceJobState.Running, adapterAbsentModel.Sois[0].Terminals[0].Resources.Single(item => item.ResourceName == "Running").JobState);
            Equal(ResourceJobState.Waiting, adapterAbsentModel.Sois[0].Terminals[0].Resources.Single(item => item.ResourceName == "Waiting").JobState);
        }

        private static void RecentActivityWindow()
        {
            TerminalHandle handle = new TerminalHandle(Guid.NewGuid(), 96);
            DepotLinkSnapshot recent = ActivitySnapshot(handle, 10.5);
            var recentModel = new ManagementViewModel(new FakeDepotLinkService(recent));
            recentModel.Refresh();
            ResourceRow recentRow = recentModel.Sois[0].Terminals[0].Resources[0];
            Equal(ResourceJobState.Running, recentRow.JobState);
            True(recentRow.EstimatedCompletionSeconds.HasValue);

            DepotLinkSnapshot stale = ActivitySnapshot(handle, 12.5);
            var staleModel = new ManagementViewModel(new FakeDepotLinkService(stale));
            staleModel.Refresh();
            ResourceRow staleRow = staleModel.Sois[0].Terminals[0].Resources[0];
            Equal(ResourceJobState.Waiting, staleRow.JobState);
            False(staleRow.EstimatedCompletionSeconds.HasValue);
        }

        private static void JobDurationFormatting()
        {
            Equal("T-30s", ResourceRow.FormatDuration(30.0));
            Equal("T-2m30s", ResourceRow.FormatDuration(150.0));
            Equal("T-12m", ResourceRow.FormatDuration(12.0 * 60.0));
            Equal("T-2h14m", ResourceRow.FormatDuration((2.0 * 60.0 + 14.0) * 60.0));
            Equal("T-4d2h", ResourceRow.FormatDuration(26.0 * 60.0 * 60.0));
            Equal("T-999d+", ResourceRow.FormatDuration(999.0 * 6.0 * 60.0 * 60.0));
            Equal("T-999d+", ResourceRow.FormatDuration(double.MaxValue));
            Equal(string.Empty, ResourceRow.FormatDuration(double.NaN));
            Equal(string.Empty, ResourceRow.FormatDuration(double.PositiveInfinity));
        }

        private static void BalanceSamplingAndZeroChange()
        {
            var handle = new TerminalHandle(Guid.NewGuid(), 201);
            var service = new FakeDepotLinkService(BalanceSnapshot(handle, 10.0, 20.0));
            var model = new ManagementViewModel(service);
            model.BeginPanelSession();
            model.Refresh(null, 0.0);
            False(model.Sois[0].Terminals[0].Resources[0].NetRateTonsPerDay.HasValue);

            service.SetSnapshot(BalanceSnapshot(handle, 11.0, 21.0));
            model.Refresh(null, 1.0);
            False(model.Sois[0].Terminals[0].Resources[0].NetRateTonsPerDay.HasValue);

            service.SetSnapshot(BalanceSnapshot(handle, 13.0, 23.0));
            model.Refresh(null, 3.0);
            Near(21.6, model.Sois[0].Terminals[0].Resources[0].NetRateTonsPerDay.Value);

            service.SetSnapshot(BalanceSnapshot(handle, 13.0, 23.0));
            model.Refresh(null, 6.0);
            False(model.Sois[0].Terminals[0].Resources[0].NetRateTonsPerDay.HasValue);
        }

        private static void ResourcePriorityFreezesPerPanelSession()
        {
            var primary = new TerminalHandle(Guid.NewGuid(), 202);
            var counterpart = new TerminalHandle(Guid.NewGuid(), 203);
            var first = PrioritySnapshot(primary, counterpart, false);
            var service = new FakeDepotLinkService(first);
            var model = new ManagementViewModel(service);
            model.BeginPanelSession();
            model.Refresh(null, 0.0);
            TerminalRow row = model.Sois[0].Terminals.Single(item => item.Handle.Equals(primary));
            Equal("Active", row.Resources[0].ResourceName);
            Equal("Pending", row.Resources[1].ResourceName);
            True(row.Resources[1].HasMarketInterest);
            True(row.Resources[1].MarketInterestTooltip.Contains("Counterpart"));

            service.SetSnapshot(PrioritySnapshot(primary, counterpart, true));
            model.Refresh(null, 1.0);
            row = model.Sois[0].Terminals.Single(item => item.Handle.Equals(primary));
            Equal("Active", row.Resources[0].ResourceName);
            Equal("Pending", row.Resources[1].ResourceName);
            False(row.Resources[1].HasMarketInterest);

            model.EndPanelSession();
            model.BeginPanelSession();
            model.Refresh(null, 2.0);
            row = model.Sois[0].Terminals.Single(item => item.Handle.Equals(primary));
            Equal("Alpha", row.Resources[0].ResourceName);
        }

        private static DepotLinkSnapshot BalanceSnapshot(TerminalHandle handle, double ut, double amount)
        {
            var resource = new TerminalResourceSnapshot(
                "Ore", amount, 100.0, amount, 100.0, 0.001,
                true, "ok", null, null, null, 0.0, 0.0, 0.0, "inactive");
            var terminal = new TerminalSnapshot(
                handle, "Mun", "Balance", true, "ok", 10.0,
                TerminalLocationKind.Surface, "landed", new[] { resource }, null);
            return new DepotLinkSnapshot(
                ut,
                new RuntimeStatusSnapshot(ut, 0.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0],
                new[] { terminal });
        }

        private static DepotLinkSnapshot ActivitySnapshot(TerminalHandle handle, double ut)
        {
            var activity = new TerminalActivitySnapshot(
                10.0,
                0.02,
                0.0,
                2.0,
                0.0,
                "none",
                new[] { new ResourceActivitySnapshot("Ore", 0.0, 0.0, 2.0, 2.0, null) });
            var resource = new TerminalResourceSnapshot(
                "Ore", 20.0, 100.0, 20.0, 100.0, 1.0,
                true, "ok", ResourceRole.Export, 0.0, 0.0, 10.0, 0.0, 0.0, "offering");
            var terminal = new TerminalSnapshot(
                handle, "Mun", "Activity Depot", true, "ok", 10.0,
                TerminalLocationKind.Surface, "landed", new[] { resource }, activity);
            return new DepotLinkSnapshot(
                ut,
                new RuntimeStatusSnapshot(ut, 0.02, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { terminal });
        }

        private static DepotLinkSnapshot PrioritySnapshot(
            TerminalHandle primary,
            TerminalHandle counterpart,
            bool alphaRunning)
        {
            TerminalResourceSnapshot active = alphaRunning
                ? new TerminalResourceSnapshot("Active", 100.0, 100.0, 100.0, 100.0, true, "ok",
                    ResourceRole.Export, 0.0, 0.0, 0.0, 0.0, "fulfilled")
                : new TerminalResourceSnapshot("Active", 20.0, 100.0, 20.0, 100.0, true, "ok",
                    ResourceRole.Export, 0.0, 20.0, 0.0, 2.0, "offering");
            TerminalResourceSnapshot alpha = alphaRunning
                ? new TerminalResourceSnapshot("Alpha", 20.0, 100.0, 20.0, 100.0, true, "ok",
                    ResourceRole.Export, 0.0, 20.0, 0.0, 2.0, "offering")
                : new TerminalResourceSnapshot("Alpha", 0.0, 100.0, 0.0, 100.0, true, "ok");
            var pending = new TerminalResourceSnapshot("Pending", 0.0, 100.0, 0.0, 100.0, true, "ok");
            var primaryTerminal = new TerminalSnapshot(
                primary, "Mun", "Primary", true, "ok", 10.0,
                TerminalLocationKind.Surface, "landed", new[] { active, pending, alpha }, null);
            var counterpartResource = alphaRunning
                ? new TerminalResourceSnapshot("Pending", 10.0, 100.0, 10.0, 100.0, true, "ok",
                    ResourceRole.Import, 1.0, 0.0, 50.0, 2.0, "requesting")
                : new TerminalResourceSnapshot("Pending", 0.0, 100.0, 0.0, 100.0, true, "ok",
                    ResourceRole.Import, 1.0, 0.0, 50.0, 0.0, "unfulfilled-request");
            var counterpartTerminal = new TerminalSnapshot(
                counterpart, "Mun", "Counterpart", true, "ok", 10.0,
                TerminalLocationKind.Orbit, "orbiting", new[] { counterpartResource }, null);
            return new DepotLinkSnapshot(
                alphaRunning ? 11.0 : 10.0,
                new RuntimeStatusSnapshot(alphaRunning ? 11.0 : 10.0, 10.0,
                    ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0],
                new[] { primaryTerminal, counterpartTerminal });
        }

        private static void EligibleTerminalWarningClassification()
        {
            var handle = new TerminalHandle(Guid.NewGuid(), 91);
            var eligible = new TerminalSnapshot(
                handle, "Mun", "Eligible Inactive", false, "eligible", 10.0,
                TerminalLocationKind.Surface, "landed", new TerminalResourceSnapshot[0], null);
            var snapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { eligible });
            var model = new ManagementViewModel(new FakeDepotLinkService(snapshot));
            model.Refresh();
            False(model.Sois[0].Terminals[0].HasWarning);

            var blockedResource = new TerminalResourceSnapshot(
                "Ore", 20.0, 100.0, 20.0, 100.0, true, "eligible", null, null,
                0.0, 0.0, 0.0, "blocked");
            var blocked = new TerminalSnapshot(
                new TerminalHandle(Guid.NewGuid(), 92), "Mun", "Blocked Resource", true, "eligible", 10.0,
                TerminalLocationKind.Surface, "landed", new[] { blockedResource }, null);
            var blockedSnapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { blocked });
            var blockedModel = new ManagementViewModel(new FakeDepotLinkService(blockedSnapshot));
            blockedModel.Refresh();
            True(blockedModel.Sois[0].Terminals[0].HasWarning);
        }

        private static void PendingExchangeStatesDoNotWarn()
        {
            var resources = new[]
            {
                new TerminalResourceSnapshot("Offered", 20.0, 100.0, 20.0, 100.0, true, "eligible",
                    ResourceRole.Export, 1.0, 10.0, 0.0, 0.0, "unfulfilled-offer"),
                new TerminalResourceSnapshot("Requested", 20.0, 100.0, 20.0, 100.0, true, "eligible",
                    ResourceRole.Import, 1.0, 0.0, 10.0, 0.0, "unfulfilled-request")
            };
            var terminal = new TerminalSnapshot(
                new TerminalHandle(Guid.NewGuid(), 93), "Mun", "Pending Depot", true, "eligible", 10.0,
                TerminalLocationKind.Surface, "landed", resources, null);
            var snapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true),
                new SoiExchangeSnapshot[0], new[] { terminal });
            var model = new ManagementViewModel(new FakeDepotLinkService(snapshot));
            model.Refresh();
            TerminalRow row = model.Sois[0].Terminals[0];
            False(row.HasWarning);
            False(model.Sois[0].HasWarning);
            False(row.Resources[0].IsWarning);
            False(row.Resources[1].IsWarning);
        }

        private static bool Contains(UnityEngine.Rect bounds, UnityEngine.Rect value)
        {
            return value.x >= bounds.xMin && value.y >= bounds.yMin
                && value.xMax <= bounds.xMax && value.yMax <= bounds.yMax;
        }

        private static void MappingFallbacks()
        {
            Equal("#LOC_DepotLink_UI_ExchangeUnknown", UiCodeMapping.ExchangeStateTag("unknown"));
            Equal("#LOC_DepotLink_UI_ExchangeFulfilled", UiCodeMapping.ExchangeStateTag("fulfilled"));
            Equal("#LOC_DepotLink_UI_ExchangeInsufficientElectricCharge", UiCodeMapping.ExchangeStateTag("insufficient-electric-charge"));
            Equal("#LOC_DepotLink_UI_ExchangeImporterElectricChargeChanged", UiCodeMapping.ExchangeStateTag("importer-electric-charge-removal-failed"));
            Equal("#LOC_DepotLink_UI_ExchangeFulfilled", UiCodeMapping.ExchangeStateTag("FULFILLED"));
            True(ExchangeStateCodes.IsFulfilled("FULFILLED"));
            True(ExchangeStateCodes.IsBlocked("BLOCKED"));
            True(ExchangeStateCodes.IsIneligibleResource("INELIGIBLE-RESOURCE"));
            True(ExchangeStateCodes.IsElectricChargeLimited("INSUFFICIENT-ELECTRIC-CHARGE"));
            True(ExchangeStateCodes.IsPendingMarketState("UNFULFILLED-OFFER"));
            True(ExchangeStateCodes.IsSpecificWait("CHECKPOINT-CAPTURE-FAILED"));
            False(ExchangeStateCodes.IsPendingMarketState("OFFERING"));
            Equal("#LOC_DepotLink_UI_SituationUnknown", UiCodeMapping.SituationTag("unknown"));
            Equal("#LOC_DepotLink_UI_RuntimeReadOnly", UiCodeMapping.RuntimeStatusTag(ResourceCacheAdapterState.NotPresent, "exchange-read-only"));
            Equal("#LOC_DepotLink_UI_RuntimeReadOnly", UiCodeMapping.RuntimeStatusTag(ResourceCacheAdapterState.NotPresent, "unsupported-exchange-state"));
        }

        private static bool ContainsSoi(ManagementViewModel model, string name)
        {
            for (int i = 0; i < model.Sois.Count; i++) if (model.Sois[i].BodyName == name) return true;
            return false;
        }

        private static TerminalRow FindTerminal(ManagementViewModel model, string vessel)
        {
            for (int soi = 0; soi < model.Sois.Count; soi++)
                for (int terminal = 0; terminal < model.Sois[soi].Terminals.Count; terminal++)
                    if (model.Sois[soi].Terminals[terminal].VesselName == vessel) return model.Sois[soi].Terminals[terminal];
            throw new InvalidOperationException("Terminal not found: " + vessel);
        }

        private static DepotLinkSnapshot CreateSnapshot()
        {
            var runtime = new RuntimeStatusSnapshot(10.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true);
            TerminalSnapshot orbital = Terminal(
                "Mun", "Orbital Zeta", TerminalLocationKind.Orbit, "orbiting", 1,
                new TerminalResourceSnapshot("Ore", 20.0, 100.0, 20.0, 100.0, true, "ok", ResourceRole.Export, 0.25, 8.0, 0.0, 3.0, "offering"),
                new TerminalResourceSnapshot("Xenon", 1.0, 10.0, 1.0, 10.0, false, "blacklisted", null, null, 0.0, 0.0, 0.0, "ineligible-resource"));
            TerminalSnapshot prelaunch = Terminal(
                "Mun", "Prelaunch Alpha", TerminalLocationKind.Surface, "prelaunch", 2,
                new TerminalResourceSnapshot("Ore", 100.0, 100.0, 100.0, 100.0, true, "ok", ResourceRole.Import, 1.0, 0.0, 1.0, 1.0, "fulfilled"));
            TerminalSnapshot kerbin = Terminal("Kerbin", "KSC Depot", TerminalLocationKind.Surface, "landed", 3,
                new TerminalResourceSnapshot("Water", 0.0, 50.0, 0.0, 50.0, true, "ok"));
            var sois = new List<SoiExchangeSnapshot>
            {
                new SoiExchangeSnapshot("Duna", new List<ExchangeResourceSnapshot> { new ExchangeResourceSnapshot("Ore", 1.0, 0.0, 0.0) }),
                new SoiExchangeSnapshot("Mun", new List<ExchangeResourceSnapshot>()),
                new SoiExchangeSnapshot("Kerbin", new List<ExchangeResourceSnapshot>())
            };
            return new DepotLinkSnapshot(10.0, runtime, sois, new List<TerminalSnapshot> { orbital, prelaunch, kerbin });
        }

        private static TerminalSnapshot Terminal(string body, string vessel, TerminalLocationKind location, string situation, uint id, params TerminalResourceSnapshot[] resources)
        {
            return new TerminalSnapshot(new TerminalHandle(Guid.NewGuid(), id), body, vessel, true, "ok", 10.0,
                location, situation, new List<TerminalResourceSnapshot>(resources).AsReadOnly(), null);
        }

        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures++; Console.WriteLine("FAIL " + name + ": " + exception.Message); }
        }

        private static void True(bool value) { if (!value) throw new InvalidOperationException("Expected true."); }
        private static void False(bool value) { if (value) throw new InvalidOperationException("Expected false."); }
        private static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("Expected " + expected + " but was " + actual + ".");
        }

        private static void Near(double expected, double actual)
        {
            if (Math.Abs(expected - actual) > 1e-8)
                throw new InvalidOperationException("Expected " + expected + " but was " + actual + ".");
        }

        private sealed class PrefixResolver : IUiPresentationResolver
        {
            public string BodyName(string bodyName) => bodyName == "Mun" ? "A Mun" : bodyName == "Kerbin" ? "Z Kerbin" : "Body:" + bodyName;
            public string ResourceName(string resourceName) => "Resource:" + resourceName;
            public string TerminalStatus(string statusCode) => statusCode;
            public string ResourceStatus(string statusCode) => statusCode;
            public string Situation(string situationCode) => situationCode;
            public string RuntimeStatus(ResourceCacheAdapterState adapterState, string statusCode) => statusCode;
        }

        private sealed class ThrowingService : IDepotLinkService
        {
            private readonly DepotLinkSnapshot snapshot;
            internal bool Throw { get; set; }
            internal ThrowingService(DepotLinkSnapshot snapshot) { this.snapshot = snapshot; }
            public DepotLinkSnapshot GetSnapshot() { if (Throw) throw new InvalidOperationException(); return snapshot; }
            public ValidationResult SetResourcePolicy(TerminalHandle terminal, ResourcePolicyUpdate update) => ValidationResult.Ok();
            public ValidationResult ClearResourcePolicy(TerminalHandle terminal, string resourceName) => ValidationResult.Ok();
            public void FlushToNow() { }
        }
    }
}
