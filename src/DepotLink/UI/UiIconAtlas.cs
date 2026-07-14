using System;
using System.Collections.Generic;
using UnityEngine;
using DepotLink.Infrastructure;

namespace DepotLink.UI
{
    internal enum UiIcon
    {
        Import,
        Export,
        Orbit,
        Surface,
        Warning,
        Battery,
        Fulfilled,
        Settings,
        Back,
        Close,
        Expanded,
        Collapsed
    }

    internal static class UiIconAtlas
    {
        private static readonly Dictionary<UiIcon, Texture2D> cache = new Dictionary<UiIcon, Texture2D>();
        private static readonly HashSet<UiIcon> missingWarnings = new HashSet<UiIcon>();

        internal static Texture2D Get(UiIcon icon)
        {
            Texture2D texture;
            if (cache.TryGetValue(icon, out texture)) return texture;
            string path = DatabasePath(icon);
            texture = GameDatabase.Instance == null ? null : GameDatabase.Instance.GetTexture(path, false);
            if (texture == null && missingWarnings.Add(icon))
                DepotLinkLog.Warning("DepotLink UI icon is missing: " + path);
            cache[icon] = texture;
            return texture;
        }

        internal static void Draw(UiIcon icon, Rect visualRect, Color tint)
        {
            Texture2D texture = Get(icon);
            if (texture == null)
            {
                string fallback = Fallback(icon);
                Color old = GUI.color;
                GUI.color = tint;
                GUI.Label(visualRect, fallback, HighLogic.Skin.label);
                GUI.color = old;
                return;
            }
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(visualRect, texture, ScaleMode.ScaleToFit, true);
            GUI.color = previous;
        }

        internal static void Clear()
        {
            cache.Clear();
            missingWarnings.Clear();
        }

        internal static string DatabasePath(UiIcon icon)
        {
            return "DepotLink/Icons/" + icon.ToString().ToLowerInvariant();
        }

        private static string Fallback(UiIcon icon)
        {
            switch (icon)
            {
                case UiIcon.Import: return "I";
                case UiIcon.Export: return "E";
                case UiIcon.Orbit: return "O";
                case UiIcon.Surface: return "S";
                case UiIcon.Warning: return "!";
                case UiIcon.Battery: return "0";
                case UiIcon.Fulfilled: return "+";
                case UiIcon.Settings: return "*";
                case UiIcon.Back: return "<";
                case UiIcon.Close: return "x";
                case UiIcon.Expanded: return "-";
                case UiIcon.Collapsed: return "+";
                default: return "?";
            }
        }
    }
}
