using UnityEngine;

namespace DepotLink.UI
{
    internal sealed class UiTooltipService
    {
        private string tooltip;

        // Draw the value captured during the previous Repaint, then capture the
        // current GUI.tooltip after all panel controls have rendered. This is
        // the same lifecycle used by Kerbalism's IMGUI tooltip surface.
        internal void Draw(Rect screenBounds)
        {
            if (!string.IsNullOrEmpty(tooltip))
                RenderTooltip(screenBounds);

            if (Event.current != null && Event.current.type == EventType.Repaint)
                tooltip = GUI.tooltip;
        }

        internal void Clear()
        {
            tooltip = null;
        }

        internal static Rect CalculateRect(Rect anchor, Vector2 size, Rect bounds)
        {
            float width = Mathf.Clamp(size.x, 0f, Mathf.Max(0f, bounds.width));
            float height = Mathf.Clamp(size.y, 0f, Mathf.Max(0f, bounds.height));
            size = new Vector2(width, height);
            const float padding = 10f;
            float x = anchor.x + anchor.width * 0.5f - size.x * 0.5f;
            float aboveY = anchor.y - size.y - padding;
            float belowY = anchor.yMax + padding;
            bool aboveFits = aboveY >= bounds.yMin && aboveY + size.y <= bounds.yMax;
            bool belowFits = belowY >= bounds.yMin && belowY + size.y <= bounds.yMax;
            float y = aboveFits ? aboveY : belowY;
            if (!aboveFits && !belowFits)
                y = Mathf.Clamp(aboveY, bounds.yMin, bounds.yMax - size.y);

            x = Mathf.Clamp(x, bounds.xMin, bounds.xMax - size.x);
            y = Mathf.Clamp(y, bounds.yMin, bounds.yMax - size.y);
            return new Rect(x, y, size.x, size.y);
        }

        private void RenderTooltip(Rect screenBounds)
        {
            GUIStyle style = DepotLinkStyles.Tooltip;
            GUIContent content = new GUIContent(tooltip);
            float width = Mathf.Min(UiMetrics.Value(260f), Mathf.Max(UiMetrics.Value(120f), style.CalcSize(content).x + UiMetrics.Value(12f)));
            float height = Mathf.Max(UiMetrics.Value(24f), style.CalcHeight(content, Mathf.Max(1f, width - UiMetrics.Value(12f))) + UiMetrics.Value(6f));
            width = Mathf.Min(width, Mathf.Max(0f, screenBounds.width));
            height = Mathf.Min(height, Mathf.Max(0f, screenBounds.height));
            Vector2 mouse = CurrentScreenMousePosition();
            Rect anchor = new Rect(mouse.x, mouse.y, 1f, 1f);
            Rect tooltipRect = CalculateRect(anchor, new Vector2(width, height), screenBounds);
            GUI.Label(tooltipRect, content, style);
        }

        private static Vector2 CurrentScreenMousePosition()
        {
            return Mouse.screenPos;
        }

    }
}
