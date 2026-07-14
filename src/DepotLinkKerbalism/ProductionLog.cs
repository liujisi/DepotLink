using System;
using System.Globalization;
using UnityEngine;

namespace DepotLinkKerbalism
{
    internal static class ProductionLog
    {
        private const int MaxMessageLength = 1024;

        internal static void Info(string message) { Debug.Log("[DepotLinkKerbalism] " + Bounded(message)); }
        internal static void Warning(string message) { Debug.LogWarning("[DepotLinkKerbalism] " + Bounded(message)); }
        internal static string Number(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
        internal static string ExceptionValue(Exception exception)
        {
            if (exception == null) return "<none>";
            return Bounded(exception.GetType().Name + ":" + (exception.Message ?? string.Empty).Replace('\r', ' ').Replace('\n', ' '), 256);
        }

        private static string Bounded(string value, int limit = MaxMessageLength)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            if (value.Length <= limit) return value;
            return value.Substring(0, Math.Max(0, limit - 3)) + "...";
        }
    }
}
