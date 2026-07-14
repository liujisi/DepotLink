using System;
using System.Collections.Generic;
using System.Globalization;
using DepotLink.Infrastructure;

namespace DepotLink.Configuration
{
    public sealed class DepotLinkSettings
    {
        private static bool settingsLoaded;
        private readonly Dictionary<string, bool> resourceOverrides = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> bodyOverrides = new Dictionary<string, bool>(StringComparer.Ordinal);

        private DepotLinkSettings()
        {
            SchemaVersion = 1;
            EnableHomeworldExchange = false;
        }

        public int SchemaVersion { get; private set; }
        public bool EnableHomeworldExchange { get; private set; }
        public static DepotLinkSettings Current { get; private set; } = new DepotLinkSettings();

        public static void EnsureLoaded()
        {
            if (!settingsLoaded) LoadFromGameDatabase();
        }

        public static void LoadFromGameDatabase()
        {
            ConfigNode[] nodes = GameDatabase.Instance == null
                ? new ConfigNode[0]
                : GameDatabase.Instance.GetConfigNodes("DEPOTLINK_SETTINGS");
            Current = FromNodes(nodes, DepotLinkLog.Warning);
            settingsLoaded = true;
            DepotLinkLog.Info("Loaded settings schema " + Current.SchemaVersion.ToString(CultureInfo.InvariantCulture) + ".");
        }

        public bool IsResourceDisabled(string resourceName)
        {
            bool enabled;
            return !string.IsNullOrEmpty(resourceName)
                && resourceOverrides.TryGetValue(resourceName, out enabled)
                && !enabled;
        }

        public bool IsBodyEnabled(string bodyName, bool isHomeworld)
        {
            bool enabled;
            return !string.IsNullOrEmpty(bodyName) && bodyOverrides.TryGetValue(bodyName, out enabled)
                ? enabled
                : !isHomeworld || EnableHomeworldExchange;
        }

        internal static DepotLinkSettings FromNodes(IEnumerable<ConfigNode> nodes, Action<string> warning = null)
        {
            var loaded = new DepotLinkSettings();
            if (nodes == null) return loaded;
            foreach (ConfigNode node in nodes)
            {
                if (node != null) loaded.Apply(node, warning);
            }
            return loaded;
        }

        private void Apply(ConfigNode node, Action<string> warning)
        {
            int schema;
            bool homeworld;
            string raw;

            raw = node.GetValue("schemaVersion");
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out schema) || schema != 1)
            {
                warning?.Invoke("Ignored unsupported settings schema.");
                return;
            }
            SchemaVersion = schema;

            raw = node.GetValue("enableHomeworldExchange");
            if (string.IsNullOrWhiteSpace(raw)) raw = node.GetValue("enableHomeworldBroker");
            if (bool.TryParse(raw, out homeworld)) EnableHomeworldExchange = homeworld;

            ApplyOverrides(node.GetNodes("RESOURCE"), resourceOverrides, "resource", warning);
            ApplyOverrides(node.GetNodes("BODY"), bodyOverrides, "body", warning);
        }

        private static void ApplyOverrides(ConfigNode[] nodes, IDictionary<string, bool> destination, string kind, Action<string> warning)
        {
            foreach (ConfigNode node in nodes)
            {
                string name = node.GetValue("name");
                bool enabled;
                if (string.IsNullOrWhiteSpace(name) || !bool.TryParse(node.GetValue("enabled"), out enabled))
                {
                    warning?.Invoke("Ignored invalid " + kind + " eligibility override.");
                    continue;
                }

                destination[name] = enabled;
            }
        }
    }
}
