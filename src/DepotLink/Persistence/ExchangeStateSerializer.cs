using System;
using System.Globalization;

namespace DepotLink.Persistence
{
    public sealed class ExchangeStateLoadResult
    {
        internal ExchangeStateLoadResult(
            bool supported,
            int version,
            bool hasLastProcessedUt,
            double lastProcessedUt,
            bool requiresLegacyReset,
            string errorCode,
            ConfigNode rawNode)
        {
            Supported = supported;
            Version = version;
            HasLastProcessedUt = hasLastProcessedUt;
            LastProcessedUt = lastProcessedUt;
            RequiresLegacyReset = requiresLegacyReset;
            ErrorCode = errorCode;
            RawNode = rawNode;
        }

        public bool Supported { get; }
        public int Version { get; }
        public bool HasLastProcessedUt { get; }
        public double LastProcessedUt { get; }
        public bool RequiresLegacyReset { get; }
        public string ErrorCode { get; }
        public ConfigNode RawNode { get; }
    }

    public static class ExchangeStateSerializer
    {
        public const int CurrentVersion = 2;

        public static ExchangeStateLoadResult Load(ConfigNode node, Action<string> warning = null)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));

            int version;
            string rawVersion = node.GetValue("version");
            if (!node.HasValue("version"))
            {
                // A newly-created or pre-schema scenario has no version value.
                // Treat it as the version-1 empty/legacy payload so it can be
                // migrated only after the legacy balance scan below.
                version = 1;
            }
            else if (!int.TryParse(rawVersion, NumberStyles.Integer, CultureInfo.InvariantCulture, out version))
            {
                Warn(warning, "Invalid exchange schema version; state is read-only.");
                return Unsupported(node, 0, "invalid-schema-version");
            }

            if (version > CurrentVersion || version < 1)
            {
                Warn(warning, "Unsupported exchange schema version " + version.ToString(CultureInfo.InvariantCulture) + "; state is read-only.");
                return Unsupported(node, version, "unsupported-schema-version");
            }

            double lastProcessedUt = 0.0;
            bool hasLastProcessedUt = TryReadFiniteNonNegative(node.GetValue("lastProcessedUT"), out lastProcessedUt);
            if (node.HasValue("lastProcessedUT") && !hasLastProcessedUt)
            {
                Warn(warning, "Invalid lastProcessedUT; state is read-only.");
                return Unsupported(node, version, "invalid-last-processed-ut");
            }

            if (version == 1)
                return LoadLegacy(node, hasLastProcessedUt, lastProcessedUt, warning);

            return LoadV2(node, hasLastProcessedUt, lastProcessedUt, warning);
        }

        public static void Save(ConfigNode node, double lastProcessedUt)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (!IsFinite(lastProcessedUt) || lastProcessedUt < 0.0)
                throw new ArgumentOutOfRangeException(nameof(lastProcessedUt));

            ExchangeStateLoadResult existing = Load(node);
            if (!existing.Supported)
                throw new InvalidOperationException("Cannot overwrite unsupported exchange state: " + existing.ErrorCode + ".");

            // KSP owns the scenario node's name and scene values. Replace only
            // DepotLink's payload so ScenarioRunner can identify it on reload.
            node.RemoveValues("version");
            node.RemoveValues("lastProcessedUT");
            node.RemoveNodes("BODY");
            node.RemoveNodes("RESOURCE");
            node.AddValue("version", CurrentVersion.ToString(CultureInfo.InvariantCulture));
            node.AddValue("lastProcessedUT", lastProcessedUt.ToString("R", CultureInfo.InvariantCulture));
        }

        public static void SaveRaw(ConfigNode destination, ConfigNode rawNode)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            if (rawNode == null) throw new ArgumentNullException(nameof(rawNode));
            destination.ClearValues();
            destination.ClearNodes();
            rawNode.CopyTo(destination);
        }

        private static ExchangeStateLoadResult LoadV2(
            ConfigNode node,
            bool hasLastProcessedUt,
            double lastProcessedUt,
            Action<string> warning)
        {
            bool invalid = false;

            foreach (ConfigNode resourceNode in node.GetNodes("RESOURCE"))
            {
                double amount;
                if (string.IsNullOrWhiteSpace(resourceNode.GetValue("name"))
                    || !TryReadFiniteNonNegative(resourceNode.GetValue("amount"), out amount))
                {
                    Warn(warning, "Invalid stale broker resource in version-2 state; state is read-only.");
                    invalid = true;
                    continue;
                }

                if (amount > 0.0)
                {
                    Warn(warning, "Version-2 exchange state contains a legacy broker balance; state is read-only.");
                    return new ExchangeStateLoadResult(
                        false,
                        CurrentVersion,
                        hasLastProcessedUt,
                        lastProcessedUt,
                        true,
                        "legacy-broker-balance",
                        node.CreateCopy());
                }
            }

            foreach (ConfigNode bodyNode in node.GetNodes("BODY"))
            {
                string bodyName = bodyNode.GetValue("name");
                if (string.IsNullOrWhiteSpace(bodyName))
                {
                    Warn(warning, "Invalid stale broker body in version-2 state; state is read-only.");
                    invalid = true;
                }

                foreach (ConfigNode resourceNode in bodyNode.GetNodes("RESOURCE"))
                {
                    double amount;
                    if (string.IsNullOrWhiteSpace(resourceNode.GetValue("name"))
                        || !TryReadFiniteNonNegative(resourceNode.GetValue("amount"), out amount))
                    {
                        Warn(warning, "Invalid stale broker resource under " + (bodyName ?? "<missing>") + "; state is read-only.");
                        invalid = true;
                        continue;
                    }

                    if (amount > 0.0)
                    {
                        Warn(warning, "Version-2 exchange state contains a legacy broker balance; state is read-only.");
                        return new ExchangeStateLoadResult(
                            false,
                            CurrentVersion,
                            hasLastProcessedUt,
                            lastProcessedUt,
                            true,
                            "legacy-broker-balance",
                            node.CreateCopy());
                    }
                }
            }

            if (invalid)
                return Unsupported(node, CurrentVersion, "invalid-legacy-balance", hasLastProcessedUt, lastProcessedUt);

            return new ExchangeStateLoadResult(true, CurrentVersion, hasLastProcessedUt, lastProcessedUt, false, null, null);
        }

        private static ExchangeStateLoadResult LoadLegacy(
            ConfigNode node,
            bool hasLastProcessedUt,
            double lastProcessedUt,
            Action<string> warning)
        {
            bool invalid = false;
            foreach (ConfigNode resourceNode in node.GetNodes("RESOURCE"))
            {
                double amount;
                if (TryReadFiniteNonNegative(resourceNode.GetValue("amount"), out amount) && amount > 0.0)
                {
                    Warn(warning, "Legacy broker balance requires an explicit reset; state is read-only.");
                    return new ExchangeStateLoadResult(false, 1, hasLastProcessedUt, lastProcessedUt, true, "legacy-broker-balance", node.CreateCopy());
                }

                Warn(warning, "Invalid top-level legacy broker resource; state is read-only.");
                invalid = true;
            }

            foreach (ConfigNode bodyNode in node.GetNodes("BODY"))
            {
                string bodyName = bodyNode.GetValue("name");
                if (string.IsNullOrWhiteSpace(bodyName))
                {
                    Warn(warning, "Invalid legacy broker body; state is read-only.");
                    invalid = true;
                }

                foreach (ConfigNode resourceNode in bodyNode.GetNodes("RESOURCE"))
                {
                    string resourceName = resourceNode.GetValue("name");
                    double amount;
                    if (string.IsNullOrWhiteSpace(resourceName)
                        || !TryReadFiniteNonNegative(resourceNode.GetValue("amount"), out amount))
                    {
                        Warn(warning, "Invalid legacy broker resource under " + (bodyName ?? "<missing>") + "; state is read-only.");
                        invalid = true;
                        continue;
                    }

                    if (amount > 0.0)
                    {
                        Warn(warning, "Legacy broker balance requires an explicit reset; state is read-only.");
                        return new ExchangeStateLoadResult(
                            false,
                            1,
                            hasLastProcessedUt,
                            lastProcessedUt,
                            true,
                            "legacy-broker-balance",
                            node.CreateCopy());
                    }
                }
            }

            if (invalid)
                return Unsupported(node, 1, "invalid-legacy-balance", hasLastProcessedUt, lastProcessedUt);

            // Empty version-1 state is safe to migrate. Keep Version=1 so the
            // caller can choose when to write the v2 payload.
            return new ExchangeStateLoadResult(true, 1, hasLastProcessedUt, lastProcessedUt, false, null, null);
        }

        private static ExchangeStateLoadResult Unsupported(
            ConfigNode node,
            int version,
            string errorCode,
            bool hasLastProcessedUt = false,
            double lastProcessedUt = 0.0)
        {
            return new ExchangeStateLoadResult(false, version, hasLastProcessedUt, lastProcessedUt, false, errorCode, node.CreateCopy());
        }

        private static bool TryReadFiniteNonNegative(string raw, out double value)
        {
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && IsFinite(value)
                && value >= 0.0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void Warn(Action<string> warning, string message)
        {
            warning?.Invoke(message);
        }
    }
}
