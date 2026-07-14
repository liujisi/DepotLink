using UnityEngine;

namespace DepotLink.UI
{
    // Add-on-wide theme boundary. Clone KSP styles without mutating HighLogic.Skin,
    // then apply one font policy and semantic palette to every DepotLink surface.
    internal static class DepotLinkStyles
    {
        internal static readonly Color Text = Color.white;
        internal static readonly Color Warning = new Color(1f, 0.78f, 0.2f, 1f);
        internal static readonly Color Running = new Color(0.35f, 1f, 0.45f, 1f);
        internal static readonly Color Waiting = Warning;
        internal static readonly Color Standby = new Color(135f / 255f, 206f / 255f, 235f / 255f, 1f);
        internal static readonly Color Blocked = new Color(1f, 0.35f, 0.2f, 1f);
        internal static readonly Color Fulfilled = Color.gray;
        internal static readonly Color Neutral = new Color(0.65f, 0.65f, 0.65f, 1f);
        internal static readonly Color Disabled = new Color(1f, 1f, 1f, 0.25f);

        private static float lastScale = -1f;
        private static Font lastFont;
        private static Texture2D tooltipBackground;
        private static Texture2D sectionBackground;
        private static GUIStyle window;
        private static GUIStyle title;
        private static GUIStyle label;
        private static GUIStyle value;
        private static GUIStyle metaValue;
        private static GUIStyle status;
        private static GUIStyle flatButton;
        private static GUIStyle vesselButton;
        private static GUIStyle vesselText;
        private static GUIStyle sectionContainer;
        private static GUIStyle sectionText;
        private static GUIStyle iconSlot;
        private static GUIStyle scrollView;
        private static GUIStyle horizontalScrollbar;
        private static GUIStyle verticalScrollbar;
        private static GUIStyle horizontalSlider;
        private static GUIStyle horizontalSliderThumb;
        private static GUIStyle tooltip;

        internal static GUIStyle Window { get { Ensure(); return window; } }
        internal static GUIStyle Title { get { Ensure(); return title; } }
        internal static GUIStyle Label { get { Ensure(); return label; } }
        internal static GUIStyle Value { get { Ensure(); return value; } }
        internal static GUIStyle MetaValue { get { Ensure(); return metaValue; } }
        internal static GUIStyle Status { get { Ensure(); return status; } }
        internal static GUIStyle FlatButton { get { Ensure(); return flatButton; } }
        internal static GUIStyle VesselButton { get { Ensure(); return vesselButton; } }
        internal static GUIStyle VesselText { get { Ensure(); return vesselText; } }
        internal static GUIStyle SectionContainer { get { Ensure(); return sectionContainer; } }
        internal static GUIStyle SectionText { get { Ensure(); return sectionText; } }
        internal static GUIStyle IconSlot { get { Ensure(); return iconSlot; } }
        internal static GUIStyle ScrollView { get { Ensure(); return scrollView; } }
        internal static GUIStyle HorizontalScrollbar { get { Ensure(); return horizontalScrollbar; } }
        internal static GUIStyle VerticalScrollbar { get { Ensure(); return verticalScrollbar; } }
        internal static GUIStyle HorizontalSlider { get { Ensure(); return horizontalSlider; } }
        internal static GUIStyle HorizontalSliderThumb { get { Ensure(); return horizontalSliderThumb; } }
        internal static GUIStyle Tooltip { get { Ensure(); return tooltip; } }

        internal static Color JobStatusColor(ResourceJobState state)
        {
            switch (state)
            {
                case ResourceJobState.Running: return Running;
                case ResourceJobState.Waiting: return Waiting;
                case ResourceJobState.Standby: return Standby;
                case ResourceJobState.Blocked: return Blocked;
                default: return Text;
            }
        }

        internal static void Ensure()
        {
            float scale = UiMetrics.Scale;
            Font font = ResolveFont();
            if (window != null && tooltipBackground != null && sectionBackground != null
                && Mathf.Abs(lastScale - scale) < 0.001f
                && ReferenceEquals(lastFont, font)) return;
            lastScale = scale;
            lastFont = font;
            if (tooltipBackground == null) tooltipBackground = CreateTooltipBackground();
            if (sectionBackground == null) sectionBackground = CreateSectionBackground();

            GUISkin skin = HighLogic.Skin == null ? GUI.skin : HighLogic.Skin;
            GUIStyle baseWindow = skin == null ? GUIStyle.none : skin.window;
            GUIStyle baseLabel = skin == null ? GUIStyle.none : skin.label;

            window = new GUIStyle(baseWindow)
            {
                padding = new RectOffset(
                    Mathf.RoundToInt(UiMetrics.Value(UiMetrics.PanelPaddingX)),
                    Mathf.RoundToInt(UiMetrics.Value(UiMetrics.PanelPaddingX)),
                    0,
                    Mathf.RoundToInt(UiMetrics.Value(UiMetrics.PanelPaddingBottom))),
                stretchWidth = false,
                stretchHeight = false
            };

            title = new GUIStyle(baseLabel)
            {
                font = font,
                richText = true,
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = UiMetrics.FontSize(10f, 9),
                wordWrap = false,
                stretchWidth = true,
                stretchHeight = true,
                fixedHeight = UiMetrics.Value(UiMetrics.RowHeight)
            };

            label = new GUIStyle(baseLabel)
            {
                font = font,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                fontSize = UiMetrics.FontSize(UiMetrics.BodyFontSize, UiMetrics.BodyFontMinimum),
                wordWrap = false,
                stretchWidth = true,
                stretchHeight = true
            };

            value = new GUIStyle(label)
            {
                font = font,
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold
            };

            metaValue = new GUIStyle(label)
            {
                font = font,
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Normal,
                stretchWidth = false
            };

            status = new GUIStyle(value)
            {
                font = font,
                richText = true,
                alignment = TextAnchor.MiddleRight,
                fontSize = UiMetrics.FontSize(UiMetrics.StatusFontSize, UiMetrics.StatusFontMinimum),
                stretchWidth = false
            };

            flatButton = new GUIStyle(label)
            {
                font = font,
                alignment = TextAnchor.MiddleLeft,
                stretchWidth = false,
                fixedHeight = UiMetrics.Value(UiMetrics.RowHeight)
            };

            vesselButton = new GUIStyle(flatButton)
            {
                font = font,
                fontStyle = FontStyle.Bold
            };

            vesselText = new GUIStyle(label)
            {
                font = font,
                fontStyle = FontStyle.Bold
            };

            sectionContainer = new GUIStyle(GUIStyle.none)
            {
                stretchWidth = true,
                fixedHeight = UiMetrics.Value(UiMetrics.SectionHeight),
                margin = new RectOffset(
                    0,
                    0,
                    Mathf.RoundToInt(UiMetrics.Value(UiMetrics.SectionMargin)),
                    Mathf.RoundToInt(UiMetrics.Value(UiMetrics.SectionMargin)))
            };
            sectionContainer.normal.background = sectionBackground;

            sectionText = new GUIStyle(baseLabel)
            {
                font = font,
                richText = true,
                stretchWidth = true,
                stretchHeight = true,
                fixedHeight = UiMetrics.Value(UiMetrics.SectionHeight),
                fontSize = UiMetrics.FontSize(UiMetrics.BodyFontSize, UiMetrics.BodyFontMinimum),
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                contentOffset = new Vector2(UiMetrics.Value(1f), UiMetrics.Value(-3f))
            };

            iconSlot = new GUIStyle(GUIStyle.none)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                stretchWidth = false,
                stretchHeight = false
            };

            scrollView = new GUIStyle(GUIStyle.none)
            {
                stretchWidth = false,
                stretchHeight = true
            };

            horizontalScrollbar = skin == null ? GUIStyle.none : new GUIStyle(skin.horizontalScrollbar);
            verticalScrollbar = skin == null ? GUIStyle.none : new GUIStyle(skin.verticalScrollbar);
            horizontalSlider = skin == null ? GUIStyle.none : new GUIStyle(skin.horizontalSlider);
            horizontalSliderThumb = skin == null ? GUIStyle.none : new GUIStyle(skin.horizontalSliderThumb);

            tooltip = new GUIStyle(baseLabel)
            {
                font = font,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                fontSize = UiMetrics.FontSize(12f, 10),
                border = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(
                    Mathf.RoundToInt(UiMetrics.Value(6f)),
                    Mathf.RoundToInt(UiMetrics.Value(6f)),
                    Mathf.RoundToInt(UiMetrics.Value(3f)),
                    Mathf.RoundToInt(UiMetrics.Value(3f)))
            };
            tooltip.normal.background = tooltipBackground;

            SetTextColor(title, Text);
            SetTextColor(label, Text);
            SetTextColor(value, Text);
            SetTextColor(metaValue, Text);
            SetTextColor(status, Text);
            SetTextColor(flatButton, Text);
            SetTextColor(vesselButton, Text);
            SetTextColor(vesselText, Text);
            SetTextColor(sectionText, Text);
            SetTextColor(tooltip, Text);
            ClearBackground(flatButton);
            ClearBackground(vesselButton);
            ClearBackground(sectionText);
        }

        private static Texture2D CreateTooltipBackground()
        {
            var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false)
            {
                name = "DepotLinkTooltipBackground",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat
            };
            texture.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.94f));
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D CreateSectionBackground()
        {
            var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false)
            {
                name = "DepotLinkSectionBackground",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat
            };
            texture.SetPixel(0, 0, Color.black);
            texture.Apply(false, true);
            return texture;
        }

        private static Font ResolveFont()
        {
            GUISkin highLogicSkin = HighLogic.Skin;
            Font font = highLogicSkin == null || highLogicSkin.label == null ? null : highLogicSkin.label.font;
            if (font == null && GUI.skin != null) font = GUI.skin.font;
            if (font == null && highLogicSkin != null) font = highLogicSkin.font;
            return font;
        }

        private static void SetTextColor(GUIStyle style, Color color)
        {
            style.normal.textColor = color;
            style.hover.textColor = color;
            style.active.textColor = color;
            style.focused.textColor = color;
            style.onNormal.textColor = color;
            style.onHover.textColor = color;
            style.onActive.textColor = color;
            style.onFocused.textColor = color;
        }

        private static void ClearBackground(GUIStyle style)
        {
            style.normal.background = null;
            style.hover.background = null;
            style.active.background = null;
            style.focused.background = null;
            style.onNormal.background = null;
            style.onHover.background = null;
            style.onActive.background = null;
            style.onFocused.background = null;
        }
    }
}
