using System;
using System.Globalization;
using DepotLink.Api;
using DepotLink.Domain;
using KSP.Localization;
using UnityEngine;

namespace DepotLink.UI
{
    internal sealed class DepotLinkManagementWindow
    {
        private ManagementViewModel model;
        private Action<Action> queueCommand;
        private Action requestRefresh;
        private Action<TerminalRow> requestVesselSwitch;
        private Vector2 contentScroll;
        private Rect rect;
        private readonly UiTooltipService tooltips = new UiTooltipService();
        private bool settingsDraftLoaded;
        private TerminalHandle settingsTerminal;
        private string settingsResource;
        private float acceptedTarget;
        private float previewTarget;
        private float acceptedMargin;
        private float previewMargin;
        private string feedback;

        internal bool HasTextFieldFocus { get; private set; }

        internal void ClearKeyboardFocus()
        {
            HasTextFieldFocus = false;
        }

        internal void ClearKeyboardFocusInGui()
        {
            GUI.FocusControl(null);
            HasTextFieldFocus = false;
        }

        internal Rect Render(
            ManagementViewModel viewModel,
            Action<Action> queue,
            Action refresh,
            Action<TerminalRow> switchVessel,
            bool launcherAtTop,
            float toolbarOffset,
            Rect launcherRect)
        {
            model = viewModel;
            queueCommand = queue;
            requestRefresh = refresh;
            requestVesselSwitch = switchVessel;
            DepotLinkStyles.Ensure();

            float width = UiMetrics.Value(UiMetrics.PanelWidth);
            float naturalContentHeight = EstimateContentHeight();
            float bottomPadding = UiMetrics.Value(UiMetrics.PanelPaddingBottom);
            float height = WindowInteraction.ComputePanelHeight(
                naturalContentHeight, Screen.height, bottomPadding);
            rect = WindowInteraction.ComputeToolbarAnchor(
                Screen.width, Screen.height, width, height, launcherAtTop, toolbarOffset,
                launcherRect, UiMetrics.Value(4f));

            GUILayout.BeginArea(rect, DepotLinkStyles.Window);
            DrawPanel();
            GUILayout.EndArea();

            tooltips.Draw(new Rect(0f, 0f, Screen.width, Screen.height));
            return rect;
        }

        private void DrawPanel()
        {
            HasTextFieldFocus = false;

            float naturalContentHeight = EstimateContentHeight();
            float bottomPadding = UiMetrics.Value(UiMetrics.PanelPaddingBottom);
            bool scroll = WindowInteraction.NeedsContentScroll(
                naturalContentHeight, Screen.height, bottomPadding);
            if (scroll)
            {
                contentScroll = GUILayout.BeginScrollView(contentScroll,
                    DepotLinkStyles.HorizontalScrollbar, DepotLinkStyles.VerticalScrollbar,
                    GUILayout.ExpandHeight(true));
            }
            float contentWidth = UiMetrics.Value(UiMetrics.PanelWidth - UiMetrics.PanelPaddingX * 2f);
            GUILayout.BeginVertical(GUILayout.Width(contentWidth), GUILayout.MaxWidth(contentWidth), GUILayout.ExpandWidth(false));
            DrawPage();
            GUILayout.EndVertical();
            if (scroll) GUILayout.EndScrollView();

            if (WindowInteraction.ConsumeRightClick(
                Event.current,
                WindowInteraction.ControlOwnsEvent(GUIUtility.hotControl, GUI.GetNameOfFocusedControl())))
            {
                if (model.Page != ManagementPage.Global) Queue(() => model.NavigateUp());
            }
        }

        private void DrawPage()
        {
            switch (model.Page)
            {
                case ManagementPage.Terminal:
                    DrawTerminalPage();
                    break;
                case ManagementPage.ResourceSettings:
                    DrawSettingsPage();
                    break;
                default:
                    DrawGlobalPage();
                    break;
            }
        }

        private void DrawGlobalPage()
        {
            if (model.Sois.Count == 0)
            {
                GUILayout.Label(new GUIContent(L("#LOC_DepotLink_UI_NoTerminals")), DepotLinkStyles.Label);
                return;
            }
            for (int i = 0; i < model.Sois.Count; i++)
            {
                SoiRow soi = model.Sois[i];
                Rect row = GetGlobalRowRect();
                GlobalRowGeometry geometry = WindowInteraction.ComputeSoiRowGeometry(
                    row,
                    UiMetrics.Value(UiMetrics.IconHitSize),
                    UiMetrics.Value(UiMetrics.IconHitSize),
                    UiMetrics.Value(UiMetrics.SectionGap));
                bool expanded = model.IsSoiExpanded(soi.BodyName);
                string expandTooltip = expanded ? L("#LOC_DepotLink_UI_Collapse") : L("#LOC_DepotLink_UI_Expand");
                if (IconButton(geometry.Leading, expanded ? UiIcon.Expanded : UiIcon.Collapsed,
                    expandTooltip, true, DepotLinkStyles.Text))
                    Queue(() => model.ToggleSoi(soi.BodyName));
                GUI.Label(geometry.Name, new GUIContent(soi.DisplayName), DepotLinkStyles.Label);
                DrawStatusSlot(geometry.Warning, UiIcon.Warning, soi.HasWarning, soi.WarningTooltip, DepotLinkStyles.Warning);
                if (!expanded) continue;
                for (int terminalIndex = 0; terminalIndex < soi.Terminals.Count; terminalIndex++)
                    DrawTerminalTreeRow(soi.Terminals[terminalIndex]);
            }
        }

        private void DrawTerminalTreeRow(TerminalRow terminal)
        {
            Rect row = GetGlobalRowRect();
            float hitSize = UiMetrics.Value(UiMetrics.IconHitSize);
            GlobalRowGeometry geometry = WindowInteraction.ComputeGlobalRowGeometry(
                row,
                hitSize * 2f,
                hitSize,
                UiMetrics.Value(UiMetrics.SectionGap));
            Rect iconHit = new Rect(geometry.Leading.x + hitSize, geometry.Leading.y, hitSize, geometry.Leading.height);
            UiIcon situationIcon = terminal.SituationIcon == SituationIcon.Orbit ? UiIcon.Orbit : UiIcon.Surface;
            if (IconButton(iconHit, situationIcon, terminal.SituationText, true, DepotLinkStyles.Text))
                Queue(() => model.OpenTerminal(terminal.Handle));
            if (GUI.Button(geometry.Name, GUIContent.none, DepotLinkStyles.VesselButton))
                Queue(() => model.OpenTerminal(terminal.Handle));
            GUI.Label(geometry.Name, new GUIContent(terminal.VesselName), DepotLinkStyles.VesselText);
            DrawStatusSlot(geometry.Export, UiIcon.Export, terminal.HasExport, terminal.ExportTooltip,
                DepotLinkStyles.JobStatusColor(terminal.ExportJobState));
            DrawStatusSlot(geometry.Import, UiIcon.Import, terminal.HasImport, terminal.ImportTooltip,
                DepotLinkStyles.JobStatusColor(terminal.ImportJobState));
            DrawStatusSlot(geometry.Warning, UiIcon.Warning, terminal.HasWarning, terminal.WarningTooltip, DepotLinkStyles.Warning);
        }

        private void DrawTerminalPage()
        {
            TerminalRow terminal = model.SelectedTerminalRow;
            if (terminal == null)
            {
                Queue(model.NavigateGlobal);
                return;
            }

            DrawVesselHeader(terminal);
            if (!string.IsNullOrEmpty(feedback))
                GUILayout.Label(new GUIContent(feedback), DepotLinkStyles.Label,
                    GUILayout.Height(UiMetrics.Value(UiMetrics.RowHeight)));
            DrawSectionHeader(L("#LOC_DepotLink_UI_Resources"));
            if (terminal.Resources.Count == 0)
            {
                GUILayout.Label(new GUIContent(L("#LOC_DepotLink_UI_NoTerminalResources")), DepotLinkStyles.Label);
                return;
            }
            for (int i = 0; i < terminal.Resources.Count; i++) DrawResourceRow(terminal, terminal.Resources[i]);
        }

        private void DrawSectionHeader(string title)
        {
            GUILayout.BeginHorizontal(DepotLinkStyles.SectionContainer);
            GUILayout.Label(new GUIContent(title), DepotLinkStyles.SectionText);
            GUILayout.EndHorizontal();
        }

        private void DrawResourceRow(TerminalRow terminal, ResourceRow resource)
        {
            float rowWidth = UiMetrics.Value(UiMetrics.PanelWidth - UiMetrics.PanelPaddingX * 2f);
            Rect row = GUILayoutUtility.GetRect(rowWidth, UiMetrics.Value(UiMetrics.RowHeight),
                GUILayout.Width(rowWidth), GUILayout.MaxWidth(rowWidth), GUILayout.Height(UiMetrics.Value(UiMetrics.RowHeight)));
            float hitSize = UiMetrics.Value(UiMetrics.IconHitSize);
            ResourceRowGeometry geometry = WindowInteraction.ComputeResourceRowGeometry(
                row, hitSize, UiMetrics.Value(UiMetrics.ResourcePercentWidth), UiMetrics.Value(WindowInteraction.ResourceStatusWidth),
                UiMetrics.Value(UiMetrics.SectionGap), resource.HasRole);
            Color previous = GUI.color;
            if (resource.IsWarning) GUI.color = DepotLinkStyles.Warning;
            GUI.Label(geometry.Name, new GUIContent(resource.DisplayName, resource.TooltipText), DepotLinkStyles.Label);
            GUI.Label(geometry.Percent,
                new GUIContent(resource.AccessiblePercent.ToString(CultureInfo.InvariantCulture) + "%", resource.TooltipText), DepotLinkStyles.Value);
            GUI.color = previous;

            if (resource.HasMarketInterest)
                DrawColoredText(geometry.Interest, "!",
                    L("#LOC_DepotLink_UI_MarketInterest") + "\n" + resource.MarketInterestTooltip,
                    DepotLinkStyles.Status, DepotLinkStyles.Warning);
            if (resource.NetRateTonsPerDay.HasValue)
            {
                double rate = resource.NetRateTonsPerDay.Value;
                string sign = rate > 0.0 ? "+" : "-";
                string formattedRate = (rate > 0.0 ? "+" : "-")
                    + Math.Abs(rate).ToString("0.###", CultureInfo.InvariantCulture);
                DrawColoredText(geometry.Balance, sign,
                    Localizer.Format("#LOC_DepotLink_UI_BalanceRate", formattedRate),
                    DepotLinkStyles.Status,
                    rate > 0.0 ? DepotLinkStyles.Running : DepotLinkStyles.Blocked);
            }
            if (!string.IsNullOrEmpty(resource.EtaText))
                DrawColoredText(geometry.Eta, resource.EtaText, string.Empty,
                    DepotLinkStyles.MetaValue, DepotLinkStyles.Running);
            DrawResourceJobStatus(geometry.Status, resource);

            bool actionable = resource.IsActionable && model.MutationsEnabled;
            Color importTint = resource.Role.HasValue && resource.Role.Value == ResourceRole.Import
                ? DepotLinkStyles.JobStatusColor(resource.JobState)
                : resource.Role.HasValue ? DepotLinkStyles.Neutral : DepotLinkStyles.Text;
            Color exportTint = resource.Role.HasValue && resource.Role.Value == ResourceRole.Export
                ? DepotLinkStyles.JobStatusColor(resource.JobState)
                : resource.Role.HasValue ? DepotLinkStyles.Neutral : DepotLinkStyles.Text;
            if (RoleButton(geometry.Export, UiIcon.Export, resource.Role == ResourceRole.Export,
                L("#LOC_DepotLink_UI_Export"), actionable, exportTint,
                resource.Role.HasValue ? DepotLinkStyles.Neutral : DepotLinkStyles.Text))
                Queue(() => ApplyResourceRole(terminal.Handle, resource.ResourceName, ResourceRole.Export));
            if (RoleButton(geometry.Import, UiIcon.Import, resource.Role == ResourceRole.Import,
                L("#LOC_DepotLink_UI_Import"), actionable, importTint,
                resource.Role.HasValue ? DepotLinkStyles.Neutral : DepotLinkStyles.Text))
                Queue(() => ApplyResourceRole(terminal.Handle, resource.ResourceName, ResourceRole.Import));
            if (resource.HasRole && IconButton(geometry.Settings, UiIcon.Settings,
                L("#LOC_DepotLink_UI_Settings"), true, DepotLinkStyles.Text))
                Queue(() => model.OpenResourceSettings(resource.ResourceName));
        }

        private void DrawSettingsPage()
        {
            TerminalRow terminal = model.SelectedTerminalRow;
            ResourceRow resource = model.SelectedResource;
            if (terminal == null || resource == null || !resource.HasRole)
            {
                Queue(model.NavigateUp);
                return;
            }
            EnsureSettingsDraft(terminal, resource);
            DrawVesselHeader(terminal);
            GUILayout.Label(new GUIContent(resource.DisplayName, resource.TooltipText), DepotLinkStyles.Title);
            GUILayout.Label(new GUIContent(string.Format(CultureInfo.InvariantCulture, "{0:N3} / {1:N3} ({2}%)",
                resource.AccessibleAmount, resource.AccessibleCapacity, resource.AccessiblePercent)), DepotLinkStyles.Value,
                GUILayout.Height(UiMetrics.Value(UiMetrics.RowHeight)));

            float rowGap = UiMetrics.Value(UiMetrics.SectionGap);
            float leadingWidth = UiMetrics.Value(UiMetrics.IconHitSize);
            float labelWidth = UiMetrics.Value(64f);
            float valueWidth = UiMetrics.Value(44f);
            UiIcon roleIcon = resource.Role == ResourceRole.Import ? UiIcon.Import : UiIcon.Export;
            Rect targetRow = GetContentRowRect();
            ResourceSettingsRowGeometry targetGeometry = WindowInteraction.ComputeResourceSettingsRowGeometry(
                targetRow, leadingWidth, labelWidth, valueWidth, rowGap);
            UiIconAtlas.Draw(roleIcon, CenterIcon(targetGeometry.Leading),
                DepotLinkStyles.JobStatusColor(resource.JobState));
            GUI.Label(targetGeometry.Label,
                new GUIContent(resource.Role == ResourceRole.Import ? L("#LOC_DepotLink_UI_FillTo") : L("#LOC_DepotLink_UI_DrainTo")),
                DepotLinkStyles.Label);
            GUI.Label(targetGeometry.Value,
                new GUIContent(Mathf.RoundToInt(previewTarget * 100f).ToString(CultureInfo.InvariantCulture) + "%"),
                DepotLinkStyles.Value);
            float slider = GUI.HorizontalSlider(targetGeometry.Slider, previewTarget * 100f, 0f, 100f,
                DepotLinkStyles.HorizontalSlider, DepotLinkStyles.HorizontalSliderThumb);
            slider = Mathf.Clamp(Mathf.Round(slider), 0f, 100f);
            if (Mathf.Abs(slider - previewTarget * 100f) > 0.001f) previewTarget = slider / 100f;

            string marginTooltip = L("#LOC_DepotLink_UI_MarginTooltip");
            Rect marginRow = GetContentRowRect();
            ResourceSettingsRowGeometry marginGeometry = WindowInteraction.ComputeResourceSettingsRowGeometry(
                marginRow, leadingWidth, labelWidth, valueWidth, rowGap);
            GUI.Label(marginGeometry.Label, new GUIContent(L("#LOC_DepotLink_UI_Margin"), marginTooltip), DepotLinkStyles.Label);
            GUI.Label(marginGeometry.Value,
                new GUIContent(Mathf.RoundToInt(previewMargin * 100f).ToString(CultureInfo.InvariantCulture) + "%", marginTooltip),
                DepotLinkStyles.Value);
            float marginSlider = GUI.HorizontalSlider(marginGeometry.Slider, previewMargin * 100f, 0f, 100f,
                DepotLinkStyles.HorizontalSlider, DepotLinkStyles.HorizontalSliderThumb);
            marginSlider = Mathf.Clamp(Mathf.Round(marginSlider), 0f, 100f);
            if (Mathf.Abs(marginSlider - previewMargin * 100f) > 0.001f) previewMargin = marginSlider / 100f;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent(L("#LOC_DepotLink_UI_Accept")), DepotLinkStyles.FlatButton, GUILayout.Width(UiMetrics.Value(100f))))
                QueueSettingsTarget(terminal.Handle, resource.ResourceName, resource.Role.Value, previewTarget, previewMargin);
            if (GUILayout.Button(new GUIContent(L("#LOC_DepotLink_UI_Reset")), DepotLinkStyles.FlatButton, GUILayout.Width(UiMetrics.Value(100f))))
            {
                previewTarget = (float)ResourcePolicy.DefaultTargetPercent(resource.Role.Value);
                previewMargin = (float)ResourcePolicy.DefaultMarginPercent;
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(feedback))
                GUILayout.Label(new GUIContent(feedback), DepotLinkStyles.Label,
                    GUILayout.Height(UiMetrics.Value(UiMetrics.RowHeight)));
        }

        private void QueueSettingsTarget(TerminalHandle terminal, string resourceName, ResourceRole role, float target, float margin)
        {
            float requested = (float)ManagementViewModel.NormalizeTargetPercent(target);
            float requestedMargin = (float)ManagementViewModel.NormalizeMarginPercent(margin);
            Queue(() =>
            {
                ValidationResult result = model.SetResourcePolicy(terminal, resourceName, role, requested, requestedMargin);
                if (result.Success)
                {
                    acceptedTarget = requested;
                    previewTarget = requested;
                    acceptedMargin = requestedMargin;
                    previewMargin = requestedMargin;
                    feedback = null;
                    requestRefresh();
                }
                else
                {
                    previewTarget = acceptedTarget;
                    previewMargin = acceptedMargin;
                    feedback = Localizer.Format("#LOC_DepotLink_UI_CommandFailed");
                }
            });
        }

        private ValidationResult ApplyResourceRole(TerminalHandle terminal, string resourceName, ResourceRole role)
        {
            ValidationResult result = model.ApplyResourceRole(terminal, resourceName, role);
            if (result.Success)
            {
                feedback = null;
                requestRefresh();
            }
            else feedback = Localizer.Format("#LOC_DepotLink_UI_CommandFailed");
            return result;
        }

        private void EnsureSettingsDraft(TerminalRow terminal, ResourceRow resource)
        {
            if (settingsDraftLoaded && settingsTerminal.Equals(terminal.Handle) && string.Equals(settingsResource, resource.ResourceName, StringComparison.Ordinal)) return;
            settingsDraftLoaded = true;
            settingsTerminal = terminal.Handle;
            settingsResource = resource.ResourceName;
            acceptedTarget = (float)(resource.TargetPercent ?? ResourcePolicy.DefaultTargetPercent(resource.Role.Value));
            previewTarget = acceptedTarget;
            acceptedMargin = (float)(resource.MarginPercent ?? ResourcePolicy.DefaultMarginPercent);
            previewMargin = acceptedMargin;
            feedback = null;
        }

        private void DrawVesselHeader(TerminalRow terminal)
        {
            float width = UiMetrics.Value(UiMetrics.PanelWidth - UiMetrics.PanelPaddingX * 2f);
            float rowHeight = UiMetrics.Value(UiMetrics.VesselHeaderHeight);
            Rect row = GUILayoutUtility.GetRect(width, rowHeight,
                GUILayout.Width(width), GUILayout.MaxWidth(width), GUILayout.Height(rowHeight));
            float hitSize = UiMetrics.Value(UiMetrics.IconHitSize);
            float gap = UiMetrics.Value(UiMetrics.SectionGap);
            Rect back = new Rect(row.x, row.y, hitSize, row.height);
            if (IconButton(back, UiIcon.Back, L("#LOC_DepotLink_UI_Back"), true, DepotLinkStyles.Text))
                Queue(() => model.NavigateUp());

            Rect situation = new Rect(back.xMax + gap, row.y, hitSize, row.height);
            UiIcon situationIcon = terminal.SituationIcon == SituationIcon.Orbit ? UiIcon.Orbit : UiIcon.Surface;
            if (WindowInteraction.ConsumeLeftDoubleClick(Event.current, situation)
                && requestVesselSwitch != null)
                requestVesselSwitch(terminal);
            DrawStatusSlot(situation, situationIcon, true, terminal.SituationText, DepotLinkStyles.Text);

            Rect battery = new Rect(row.xMax - hitSize, row.y, hitSize, row.height);
            float nameRight = terminal.HasElectricChargeShortage ? battery.xMin - gap : row.xMax;
            Rect name = new Rect(situation.xMax + gap, row.y, Mathf.Max(0f, nameRight - situation.xMax - gap), row.height);
            GUI.Label(name, new GUIContent(VesselHeaderText(terminal)), DepotLinkStyles.Label);
            DrawStatusSlot(battery, UiIcon.Battery, terminal.HasElectricChargeShortage,
                terminal.ElectricChargeTooltip, DepotLinkStyles.Blocked);
        }

        private static string VesselHeaderText(TerminalRow terminal)
        {
            string vessel = terminal == null ? string.Empty : terminal.VesselName ?? string.Empty;
            string body = terminal == null ? string.Empty : terminal.BodyDisplayName ?? string.Empty;
            body = body.ToUpperInvariant();
            string size = UiMetrics.FontSize(UiMetrics.VesselBodyFontSize, (int)UiMetrics.VesselBodyFontSize).ToString(CultureInfo.InvariantCulture);
            return "<b>" + vessel + "</b> <color=#808080><size=" + size + ">" + body + "</size></color>";
        }

        private bool RoleButton(Rect hit, UiIcon icon, bool selected, string label, bool enabled, Color tint, Color unselectedTint)
        {
            bool clicked = GUI.Button(hit, new GUIContent(string.Empty, label), DepotLinkStyles.IconSlot);
            UiIconAtlas.Draw(icon, CenterIcon(hit), enabled ? (selected ? tint : unselectedTint) : DepotLinkStyles.Disabled);
            return enabled && clicked;
        }

        private bool IconButton(UiIcon icon, string tooltip, bool enabled, Color tint)
        {
            Rect hit = GUILayoutUtility.GetRect(UiMetrics.Value(UiMetrics.IconHitSize), UiMetrics.Value(UiMetrics.IconHitSize));
            return IconButton(hit, icon, tooltip, enabled, tint);
        }

        private bool IconButton(Rect hit, UiIcon icon, string tooltip, bool enabled, Color tint)
        {
            bool clicked = GUI.Button(hit, new GUIContent(string.Empty, tooltip), DepotLinkStyles.IconSlot);
            UiIconAtlas.Draw(icon, CenterIcon(hit), enabled ? tint : DepotLinkStyles.Disabled);
            return enabled && clicked;
        }

        private Rect GetGlobalRowRect()
        {
            return GetContentRowRect();
        }

        private Rect GetContentRowRect()
        {
            float width = UiMetrics.Value(UiMetrics.PanelWidth - UiMetrics.PanelPaddingX * 2f);
            return GUILayoutUtility.GetRect(width, UiMetrics.Value(UiMetrics.RowHeight),
                GUILayout.Width(width), GUILayout.MaxWidth(width), GUILayout.Height(UiMetrics.Value(UiMetrics.RowHeight)));
        }

        private void DrawStatusSlot(Rect hit, UiIcon icon, bool active, string tooltip, Color tint)
        {
            if (!active) return;
            UiIconAtlas.Draw(icon, CenterIcon(hit), tint);
            GUI.Label(hit, new GUIContent(string.Empty, tooltip), DepotLinkStyles.IconSlot);
        }

        private void DrawStatusSlot(UiIcon icon, bool active, string tooltip, Color tint)
        {
            Rect hit = GUILayoutUtility.GetRect(UiMetrics.Value(UiMetrics.IconHitSize), UiMetrics.Value(UiMetrics.IconHitSize));
            DrawStatusSlot(hit, icon, active, tooltip, tint);
        }

        private void DrawResourceJobStatus(Rect hit, ResourceRow resource)
        {
            string status = resource == null ? string.Empty : resource.JobStatusText;
            if (string.IsNullOrEmpty(status)) return;
            Color previous = GUI.color;
            GUI.color = DepotLinkStyles.JobStatusColor(resource.JobState);
            GUI.Label(hit, new GUIContent(status), DepotLinkStyles.Status);
            GUI.color = previous;
        }

        private static void DrawColoredText(Rect hit, string text, string tooltip, GUIStyle style, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.Label(hit, new GUIContent(text ?? string.Empty, tooltip ?? string.Empty), style);
            GUI.color = previous;
        }

        private void Queue(Action action)
        {
            if (action != null && queueCommand != null) queueCommand(action);
        }

        private float EstimateContentHeight()
        {
            if (model == null) return UiMetrics.Value(UiMetrics.RowHeight);
            switch (model.Page)
            {
                case ManagementPage.Terminal:
                    TerminalRow terminal = model.SelectedTerminalRow;
                    float sectionHeight = UiMetrics.SectionHeight + UiMetrics.SectionMargin * 2f;
                    float feedbackHeight = string.IsNullOrEmpty(feedback) ? 0f : UiMetrics.RowHeight;
                    float noResourcesHeight = terminal != null && terminal.Resources.Count == 0 ? UiMetrics.RowHeight : 0f;
                    return UiMetrics.Value(UiMetrics.VesselHeaderHeight + feedbackHeight + sectionHeight
                        + noResourcesHeight + (terminal == null ? 0f : terminal.Resources.Count * UiMetrics.RowHeight));
                case ManagementPage.ResourceSettings:
                    float settingsFeedbackHeight = string.IsNullOrEmpty(feedback) ? 0f : UiMetrics.RowHeight;
                    return UiMetrics.Value(UiMetrics.VesselHeaderHeight + UiMetrics.RowHeight * 5f
                        + settingsFeedbackHeight);
                default:
                    float rows = 0f;
                    for (int i = 0; i < model.Sois.Count; i++)
                    {
                        rows += UiMetrics.RowHeight;
                        if (model.IsSoiExpanded(model.Sois[i].BodyName)) rows += model.Sois[i].Terminals.Count * UiMetrics.RowHeight;
                    }
                    return UiMetrics.Value(Mathf.Max(UiMetrics.RowHeight, rows));
            }
        }

        private static Rect CenterIcon(Rect hit)
        {
            return WindowInteraction.CenterIconRect(hit, UiMetrics.Value(UiMetrics.IconSize));
        }

        private static string L(string tag)
        {
            return Localizer.Format(tag);
        }
    }
}
