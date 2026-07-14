using UnityEngine;

namespace DepotLink.UI
{
    internal static class UiMetrics
    {
        internal const float PanelWidth = 380f;
        internal const float RowHeight = 16f;
        internal const float IconSize = 16f;
        internal const float IconHitSize = 18f;
        internal const float VesselHeaderHeight = 18f;
        internal const float VesselBodyFontSize = 9f;
        internal const float SectionGap = 3f;
        internal const float SectionHeight = 16f;
        internal const float SectionMargin = 4f;
        internal const float BodyFontSize = 12f;
        internal const float StatusFontSize = 12f;
        internal const int BodyFontMinimum = 10;
        internal const int StatusFontMinimum = 10;
        internal const float ResourcePercentWidth = 42f;
        internal const float PanelPaddingX = 6f;
        internal const float PanelPaddingBottom = 8f;
        internal const float MaxHeightRatio = 0.70f;

        internal static float Scale
        {
            get
            {
                // Match KSP's application scale, while retaining a conservative clamp so
                // the fixed row/slot geometry remains usable at extreme settings.
                float scale = GameSettings.UI_SCALE * GameSettings.UI_SCALE_APPS;
                return Mathf.Clamp(scale, 0.75f, 1.50f);
            }
        }

        internal static float Value(float baseValue) => baseValue * Scale;

        internal static int FontSize(float baseValue, int minimum)
        {
            return Mathf.Max(minimum, Mathf.FloorToInt(Value(baseValue)));
        }
    }
}
