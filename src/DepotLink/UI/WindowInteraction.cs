using UnityEngine;

namespace DepotLink.UI
{
    internal struct GlobalRowGeometry
    {
        internal GlobalRowGeometry(Rect leading, Rect name, Rect export, Rect import, Rect warning)
        {
            Leading = leading;
            Name = name;
            Export = export;
            Import = import;
            Warning = warning;
        }

        internal Rect Leading { get; }
        internal Rect Name { get; }
        internal Rect Export { get; }
        internal Rect Import { get; }
        internal Rect Warning { get; }
    }

    internal struct ResourceRowGeometry
    {
        internal ResourceRowGeometry(
            Rect interest,
            Rect name,
            Rect percent,
            Rect balance,
            Rect eta,
            Rect status,
            Rect import,
            Rect export,
            Rect settings)
        {
            Interest = interest;
            Name = name;
            Percent = percent;
            Balance = balance;
            Eta = eta;
            Status = status;
            Import = import;
            Export = export;
            Settings = settings;
            Info = Rect.MinMaxRect(name.xMin, name.yMin, percent.xMax, percent.yMax);
        }

        internal Rect Interest { get; }
        internal Rect Name { get; }
        internal Rect Percent { get; }
        internal Rect Balance { get; }
        internal Rect Eta { get; }
        internal Rect Status { get; }
        internal Rect Info { get; }
        internal Rect Import { get; }
        internal Rect Export { get; }
        internal Rect Settings { get; }
    }

    internal struct ResourceSettingsRowGeometry
    {
        internal ResourceSettingsRowGeometry(Rect leading, Rect label, Rect value, Rect slider)
        {
            Leading = leading;
            Label = label;
            Value = value;
            Slider = slider;
        }

        internal Rect Leading { get; }
        internal Rect Label { get; }
        internal Rect Value { get; }
        internal Rect Slider { get; }
    }

    public static class WindowInteraction
    {
        public const float PanelWidth = 380f;
        public const float ResourceInterestWidth = 10f;
        public const float ResourceBalanceWidth = 10f;
        public const float ResourceEtaWidth = 64f;
        public const float ResourceStatusWidth = 52f;
        public const float MaxHeightRatio = 0.70f;

        public static float ComputePanelHeight(float naturalContentHeight, float screenHeight)
        {
            return ComputePanelHeight(naturalContentHeight, screenHeight, 0f);
        }

        public static float ComputePanelHeight(float naturalContentHeight, float screenHeight, float chromeHeight)
        {
            float chrome = Mathf.Max(0f, chromeHeight);
            float natural = Mathf.Max(chrome, naturalContentHeight + chrome);
            float cap = Mathf.Max(chrome, screenHeight * MaxHeightRatio);
            return Mathf.Min(natural, cap);
        }

        public static bool NeedsContentScroll(float naturalContentHeight, float screenHeight)
        {
            return NeedsContentScroll(naturalContentHeight, screenHeight, 0f);
        }

        public static bool NeedsContentScroll(float naturalContentHeight, float screenHeight, float chromeHeight)
        {
            float chrome = Mathf.Max(0f, chromeHeight);
            return naturalContentHeight + chrome > Mathf.Max(chrome, screenHeight * MaxHeightRatio);
        }

        public static Rect ClampToScreen(Rect rect, float screenWidth, float screenHeight, float margin = 8f)
        {
            float maxX = Mathf.Max(margin, screenWidth - rect.width - margin);
            float maxY = Mathf.Max(margin, screenHeight - rect.height - margin);
            rect.x = Mathf.Clamp(rect.x, margin, maxX);
            rect.y = Mathf.Clamp(rect.y, margin, maxY);
            return rect;
        }

        public static bool ShouldHoldInputLock(bool visible, bool mouseOver, bool textFieldFocused)
        {
            return visible && (mouseOver || textFieldFocused);
        }

        internal static bool ShouldShowPanel(bool launcherToggle, bool launcherHover, bool panelHover)
        {
            return launcherToggle || launcherHover || panelHover;
        }

        public static bool ControlOwnsEvent(int hotControl, string focusedControlName)
        {
            return hotControl != 0 || !string.IsNullOrEmpty(focusedControlName);
        }

        internal static Rect SnapToPixels(Rect rect)
        {
            rect.x = Mathf.Round(rect.x);
            rect.y = Mathf.Round(rect.y);
            rect.width = Mathf.Round(rect.width);
            rect.height = Mathf.Round(rect.height);
            return rect;
        }

        internal static bool ShouldStartHoverBridge(Rect previousRect, Rect currentRect, Vector2 mousePosition)
        {
            return IsUsableRect(previousRect)
                && IsUsableRect(currentRect)
                && !RectsEqual(previousRect, currentRect)
                && previousRect.Contains(mousePosition)
                && !currentRect.Contains(mousePosition);
        }

        internal static bool IsHoverBridgeActive(Rect currentRect, Rect bridgeRect, Vector2 mousePosition)
        {
            return IsUsableRect(currentRect)
                && IsUsableRect(bridgeRect)
                && bridgeRect.Contains(mousePosition)
                && !currentRect.Contains(mousePosition);
        }

        internal static Rect ComputeToolbarHoverCorridor(Rect panelRect, Rect launcherRect, float padding)
        {
            if (!IsUsableRect(panelRect) || !IsUsableRect(launcherRect)) return Rect.zero;

            float safePadding = Mathf.Max(0f, padding);
            float overlapYMin = Mathf.Max(panelRect.yMin, launcherRect.yMin);
            float overlapYMax = Mathf.Min(panelRect.yMax, launcherRect.yMax);
            if (overlapYMax >= overlapYMin)
            {
                if (panelRect.xMax <= launcherRect.xMin)
                    return Rect.MinMaxRect(
                        panelRect.xMax - safePadding,
                        overlapYMin - safePadding,
                        launcherRect.xMin + safePadding,
                        overlapYMax + safePadding);
                if (launcherRect.xMax <= panelRect.xMin)
                    return Rect.MinMaxRect(
                        launcherRect.xMax - safePadding,
                        overlapYMin - safePadding,
                        panelRect.xMin + safePadding,
                        overlapYMax + safePadding);
            }

            float overlapXMin = Mathf.Max(panelRect.xMin, launcherRect.xMin);
            float overlapXMax = Mathf.Min(panelRect.xMax, launcherRect.xMax);
            if (overlapXMax < overlapXMin) return Rect.zero;
            if (panelRect.yMax <= launcherRect.yMin)
                return Rect.MinMaxRect(
                    overlapXMin - safePadding,
                    panelRect.yMax - safePadding,
                    overlapXMax + safePadding,
                    launcherRect.yMin + safePadding);
            if (launcherRect.yMax <= panelRect.yMin)
                return Rect.MinMaxRect(
                    overlapXMin - safePadding,
                    launcherRect.yMax - safePadding,
                    overlapXMax + safePadding,
                    panelRect.yMin + safePadding);

            return Rect.zero;
        }

        internal static Rect CenterTextRect(Rect row, float fontHeight)
        {
            float height = Mathf.Max(1f, Mathf.Floor(fontHeight));
            float y = row.y + (row.height - height) * 0.5f;
            return SnapToPixels(new Rect(row.x, y, row.width, height));
        }

        internal static Rect CenterIconRect(Rect hit, float iconSize)
        {
            float size = Mathf.Max(1f, Mathf.Round(iconSize));
            float x = hit.x + (hit.width - size) * 0.5f;
            float y = hit.y + (hit.height - size) * 0.5f;
            return SnapToPixels(new Rect(x, y, size, size));
        }

        private static bool IsUsableRect(Rect rect)
        {
            return rect.width > 0f && rect.height > 0f;
        }

        private static bool RectsEqual(Rect left, Rect right)
        {
            return Mathf.Abs(left.x - right.x) < 0.01f
                && Mathf.Abs(left.y - right.y) < 0.01f
                && Mathf.Abs(left.width - right.width) < 0.01f
                && Mathf.Abs(left.height - right.height) < 0.01f;
        }

        internal static Rect ComputeToolbarAnchor(
            float screenWidth,
            float screenHeight,
            float panelWidth,
            float panelHeight,
            bool launcherAtTop,
            float toolbarOffset)
        {
            return ComputeToolbarAnchor(
                screenWidth, screenHeight, panelWidth, panelHeight,
                launcherAtTop, toolbarOffset, Rect.zero, 0f);
        }

        internal static Rect ComputeToolbarAnchor(
            float screenWidth,
            float screenHeight,
            float panelWidth,
            float panelHeight,
            bool launcherAtTop,
            float toolbarOffset,
            Rect launcherRect,
            float toolbarOverlap)
        {
            float width = Mathf.Max(0f, panelWidth);
            float height = Mathf.Max(0f, panelHeight);
            float offset = Mathf.Max(0f, toolbarOffset);
            float overlap = Mathf.Max(0f, toolbarOverlap);
            float x;
            float y;
            if (launcherAtTop)
            {
                // The launcher button RectTransform is not reported in screen pixels
                // consistently in every KSP scene/UI scale. Keep the panel against the
                // reliable right edge and use the button only for vertical alignment
                // when its rectangle is plausibly on that edge.
                bool rightEdgeButton = IsUsableRect(launcherRect)
                    && launcherRect.xMax >= screenWidth - Mathf.Max(offset * 2f, overlap + 1f);
                x = rightEdgeButton
                    ? launcherRect.xMin - width + overlap
                    : screenWidth - width - offset + overlap;
                y = rightEdgeButton ? launcherRect.yMin : 0f;
            }
            else
            {
                // KSC uses the horizontal launcher at the lower-right. Screen-edge
                // anchoring avoids canvas-space RectTransform coordinates pulling the
                // panel toward the lower-left. The panel background overlaps the
                // toolbar slightly while its internal bottom padding keeps content clear.
                x = screenWidth - width;
                y = screenHeight - height - offset + overlap;
            }
            return SnapToPixels(ClampToScreen(new Rect(x, y, width, height), screenWidth, screenHeight, 0f));
        }

        internal static GlobalRowGeometry ComputeGlobalRowGeometry(Rect row, float leadingWidth, float slotSize, float gap)
        {
            // Keep status slots anchored to the fixed content edge regardless of label width.
            float safeLeading = Mathf.Max(0f, leadingWidth);
            float safeSlot = Mathf.Max(0f, slotSize);
            float safeGap = Mathf.Max(0f, gap);
            float statusWidth = safeSlot * 3f + safeGap * 2f;
            float statusX = Mathf.Max(row.xMin, row.xMax - statusWidth);
            float nameX = Mathf.Min(row.xMax, row.xMin + safeLeading);
            float nameWidth = Mathf.Max(0f, statusX - nameX - safeGap);
            Rect leading = new Rect(row.xMin, row.y, Mathf.Max(0f, nameX - row.xMin), row.height);
            Rect name = new Rect(nameX, row.y, nameWidth, row.height);
            Rect export = new Rect(statusX, row.y, safeSlot, row.height);
            Rect import = new Rect(export.xMax + safeGap, row.y, safeSlot, row.height);
            Rect warning = new Rect(import.xMax + safeGap, row.y, safeSlot, row.height);
            return new GlobalRowGeometry(leading, name, export, import, warning);
        }

        internal static GlobalRowGeometry ComputeSoiRowGeometry(Rect row, float leadingWidth, float slotSize, float gap)
        {
            float safeLeading = Mathf.Max(0f, leadingWidth);
            float safeSlot = Mathf.Max(0f, slotSize);
            float safeGap = Mathf.Max(0f, gap);
            float warningX = Mathf.Max(row.xMin, row.xMax - safeSlot);
            float nameX = Mathf.Min(row.xMax, row.xMin + safeLeading);
            float nameWidth = Mathf.Max(0f, warningX - nameX - safeGap);
            Rect leading = new Rect(row.xMin, row.y, Mathf.Max(0f, nameX - row.xMin), row.height);
            Rect name = new Rect(nameX, row.y, nameWidth, row.height);
            Rect warning = new Rect(warningX, row.y, safeSlot, row.height);
            return new GlobalRowGeometry(leading, name, Rect.zero, Rect.zero, warning);
        }

        internal static ResourceRowGeometry ComputeResourceRowGeometry(
            Rect row,
            float slotSize,
            float percentWidth,
            float gap)
        {
            return ComputeResourceRowGeometry(row, slotSize, percentWidth, ResourceStatusWidth, gap);
        }

        internal static ResourceRowGeometry ComputeResourceRowGeometry(
            Rect row,
            float slotSize,
            float percentWidth,
            float statusWidth,
            float gap)
        {
            float safeSlot = Mathf.Max(0f, slotSize);
            float safePercent = Mathf.Max(0f, percentWidth);
            float safeStatus = Mathf.Max(0f, statusWidth);
            float safeGap = Mathf.Max(0f, gap);
            float metricScale = safeSlot <= 0f ? 1f : safeSlot / 18f;
            float interestWidth = ResourceInterestWidth * metricScale;
            float balanceWidth = ResourceBalanceWidth * metricScale;
            float etaWidth = ResourceEtaWidth * metricScale;
            float settingsX = row.xMax - safeSlot;
            float importX = settingsX - safeGap - safeSlot;
            float exportX = importX - safeGap - safeSlot;
            float statusX = exportX - safeGap - safeStatus;
            float etaX = statusX - safeGap - etaWidth;
            float balanceX = etaX - safeGap - balanceWidth;
            float percentX = Mathf.Max(row.xMin, balanceX - safeGap - safePercent);
            Rect interest = new Rect(row.xMin, row.y, interestWidth, row.height);
            float nameX = interest.xMax + safeGap;
            float nameWidth = Mathf.Max(0f, percentX - nameX - safeGap);
            Rect name = new Rect(nameX, row.y, nameWidth, row.height);
            Rect percent = new Rect(percentX, row.y, safePercent, row.height);
            Rect balance = new Rect(balanceX, row.y, balanceWidth, row.height);
            Rect eta = new Rect(etaX, row.y, etaWidth, row.height);
            Rect status = new Rect(statusX, row.y, safeStatus, row.height);
            Rect import = new Rect(importX, row.y, safeSlot, row.height);
            Rect export = new Rect(exportX, row.y, safeSlot, row.height);
            Rect settings = new Rect(settingsX, row.y, safeSlot, row.height);
            return new ResourceRowGeometry(interest, name, percent, balance, eta, status, import, export, settings);
        }

        internal static ResourceRowGeometry ComputeResourceRowGeometry(
            Rect row,
            float slotSize,
            float percentWidth,
            float gap,
            bool settingsVisible)
        {
            // Settings visibility affects only drawing; its hit slot is always reserved.
            return ComputeResourceRowGeometry(row, slotSize, percentWidth, gap);
        }

        internal static ResourceRowGeometry ComputeResourceRowGeometry(
            Rect row,
            float slotSize,
            float percentWidth,
            float statusWidth,
            float gap,
            bool settingsVisible)
        {
            // Settings visibility affects only drawing; its hit slot is always reserved.
            return ComputeResourceRowGeometry(row, slotSize, percentWidth, statusWidth, gap);
        }

        internal static ResourceSettingsRowGeometry ComputeResourceSettingsRowGeometry(
            Rect row,
            float leadingWidth,
            float labelWidth,
            float valueWidth,
            float gap)
        {
            float safeLeading = Mathf.Max(0f, leadingWidth);
            float safeLabel = Mathf.Max(0f, labelWidth);
            float safeValue = Mathf.Max(0f, valueWidth);
            float safeGap = Mathf.Max(0f, gap);
            Rect leading = new Rect(row.xMin, row.y, safeLeading, row.height);
            Rect label = new Rect(leading.xMax + safeGap, row.y, safeLabel, row.height);
            Rect value = new Rect(label.xMax + safeGap, row.y, safeValue, row.height);
            float sliderX = value.xMax + safeGap;
            Rect slider = new Rect(sliderX, row.y, Mathf.Max(0f, row.xMax - sliderX), row.height);
            return new ResourceSettingsRowGeometry(leading, label, value, slider);
        }

        public static bool ConsumeRightClick(Event currentEvent, bool controlOwnsEvent)
        {
            if (currentEvent == null || controlOwnsEvent || currentEvent.type != EventType.MouseDown || currentEvent.button != 1)
                return false;
            currentEvent.Use();
            return true;
        }

        internal static bool ConsumeLeftDoubleClick(Event currentEvent, Rect hit)
        {
            if (currentEvent == null
                || currentEvent.type != EventType.MouseDown
                || currentEvent.button != 0
                || currentEvent.clickCount < 2
                || !hit.Contains(currentEvent.mousePosition)) return false;
            currentEvent.Use();
            return true;
        }
    }
}
