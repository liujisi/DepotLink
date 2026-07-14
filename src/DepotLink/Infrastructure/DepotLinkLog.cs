using UnityEngine;

namespace DepotLink.Infrastructure
{
    internal static class DepotLinkLog
    {
        internal static void Info(string message)
        {
            Debug.Log("[DepotLink] " + message);
        }

        internal static void Warning(string message)
        {
            Debug.LogWarning("[DepotLink] " + message);
        }

        internal static void Error(string message)
        {
            Debug.LogError("[DepotLink] " + message);
        }
    }
}
