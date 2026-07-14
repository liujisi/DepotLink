using System;
using System.Globalization;
using UnityEngine;

namespace DepotLinkKerbalism
{
    internal static class ProbeLog
    {
        internal static void Info(string message)
        {
            Debug.Log("[DepotLinkKerbalism] " + message);
        }

        internal static void Warning(string message)
        {
            Debug.LogWarning("[DepotLinkKerbalism] " + message);
        }

        internal static string Number(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static string GuidValue(Guid value)
        {
            return value == Guid.Empty ? "<empty>" : value.ToString("D");
        }

        internal static string ExceptionValue(Exception exception)
        {
            if (exception == null) return "<none>";
            string message = exception.Message ?? string.Empty;
            return exception.GetType().Name + ":" + message.Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
