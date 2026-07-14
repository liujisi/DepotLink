using UnityEngine;

namespace DepotLink.UI
{
    internal static class ToolbarIcon
    {
        internal static Texture2D Create()
        {
            const int size = 38;
            var texture = new Texture2D(size, size, TextureFormat.ARGB32, false);
            texture.name = "DepotLinkToolbarIcon";
            texture.hideFlags = HideFlags.HideAndDontSave;
            var pixels = new Color[size * size];
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color depot = new Color(0.22f, 0.78f, 0.88f, 1f);
            Color link = new Color(1f, 0.78f, 0.22f, 1f);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            DrawBox(pixels, size, 4, 10, 14, 27, depot);
            DrawBox(pixels, size, 24, 10, 34, 27, depot);
            DrawBox(pixels, size, 13, 16, 25, 21, link);
            DrawBox(pixels, size, 8, 6, 11, 31, depot);
            DrawBox(pixels, size, 27, 6, 30, 31, depot);

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static void DrawBox(Color[] pixels, int width, int xMin, int yMin, int xMax, int yMax, Color color)
        {
            for (int y = yMin; y <= yMax; y++)
                for (int x = xMin; x <= xMax; x++)
                    pixels[(y * width) + x] = color;
        }
    }
}
