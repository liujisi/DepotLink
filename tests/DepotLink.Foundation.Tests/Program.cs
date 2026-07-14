using System;
using System.Collections.Generic;
using System.Linq;
using DepotLink.Api;
using DepotLink.Configuration;
using DepotLink.Domain;
using DepotLink.Persistence;
using DepotLink.Resources;
using DepotLink.Testing;
using DepotLink.Transactions;

namespace DepotLink.Foundation.Tests
{
    internal static class Program
    {
        private static int failures;

        private static int Main()
        {
            Run("snapshot contracts copy canonical state", SnapshotContractsCopyCanonicalState);
            Run("snapshot contracts reject malformed state", SnapshotContractsRejectMalformedState);
            Run("exchange state vocabulary is canonical", ExchangeStateVocabularyIsCanonical);
            Run("exchange snapshots validate and copy", ExchangeSnapshotsValidateAndCopy);
            Run("terminal exchange resource validates role state", TerminalExchangeResourceValidatesRoleState);
            Run("service commands flush before mutation", ServiceCommandsFlushBeforeMutation);
            Run("settings parse canonical and legacy keys", SettingsParseCanonicalAndLegacyKeys);
            Run("resource policy validates roles and defaults", ResourcePolicyValidatesRolesAndDefaults);
            Run("resource policy serializer is canonical", ResourcePolicySerializerIsCanonical);
            Run("exchange state migrates empty legacy state", ExchangeStateMigratesEmptyLegacyState);
            Run("exchange state refuses legacy balances and preserves raw", ExchangeStateRefusesLegacyBalances);
            Run("exchange state serializer preserves canonical and future state", ExchangeStateSerializerPreservesCanonicalAndFutureState);

            Console.WriteLine(failures == 0
                ? "DepotLink foundation tests passed."
                : failures + " DepotLink foundation test(s) failed.");
            return failures == 0 ? 0 : 1;
        }

        private static void SnapshotContractsCopyCanonicalState()
        {
            var activityResources = new List<ResourceActivitySnapshot>
            {
                new ResourceActivitySnapshot("Ore", 4.0, 1.0, 2.0, 2.0, "throughput")
            };
            TerminalActivitySnapshot activity = new TerminalActivitySnapshot(100.0, 2.0, 1.0, 2.0, 3.0, "throughput", activityResources);
            var resources = new List<TerminalResourceSnapshot>
            {
                new TerminalResourceSnapshot("Ore", 5.0, 10.0, 7.0, 12.0, 0.005, true, "ok", ResourceRole.Export, 0.25, 0.15, 2.0, 0.0, 1.0, "offering")
            };
            TerminalSnapshot terminal = new TerminalSnapshot(
                new TerminalHandle(Guid.Empty, 2), "Mun", "Depot", true, "eligible", 25.0,
                TerminalLocationKind.Surface, "landed", resources, activity);
            var sois = new List<SoiExchangeSnapshot>
            {
                new SoiExchangeSnapshot("Mun", new List<ExchangeResourceSnapshot>
                {
                    new ExchangeResourceSnapshot("Ore", 2.0, 3.0, 1.0)
                })
            };
            var runtime = new RuntimeStatusSnapshot(100.0, 2.0, ResourceCacheAdapterState.Ready, "ready", true);
            DepotLinkSnapshot snapshot = new DepotLinkSnapshot(102.0, runtime, sois, new[] { terminal });

            resources.Clear();
            activityResources.Clear();
            sois[0] = new SoiExchangeSnapshot("Mun", new List<ExchangeResourceSnapshot>());

            Equal(1, snapshot.Terminals.Count);
            Equal(1, snapshot.Terminals[0].Resources.Count);
            Equal(1, snapshot.Sois[0].Resources.Count);
            Equal(ResourceRole.Export, snapshot.Terminals[0].Resources[0].Role.Value);
            Equal(0.005, snapshot.Terminals[0].Resources[0].DensityTonsPerUnit);
            Equal(2.0, snapshot.Terminals[0].LastActivity.ExportedTons);
            Equal(2.0, snapshot.Terminals[0].LastActivity.ElapsedUniversalTime);
        }

        private static void SnapshotContractsRejectMalformedState()
        {
            Throws<ArgumentOutOfRangeException>(() => new RuntimeStatusSnapshot(-1.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true));
            Throws<ArgumentOutOfRangeException>(() => new RuntimeStatusSnapshot(0.0, 0.0, (ResourceCacheAdapterState)99, "invalid", true));
            Throws<ArgumentException>(() => new RuntimeStatusSnapshot(0.0, 0.0, ResourceCacheAdapterState.BindingFailed, "binding-failed", true));
            Throws<ArgumentOutOfRangeException>(() => new TerminalResourceSnapshot("Ore", 2.0, 1.0, 2.0, 2.0, true, "ok"));
            Throws<ArgumentOutOfRangeException>(() => new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, double.NaN, true, "ok", null, null, null, 0.0, 0.0, 0.0, "inactive"));
            Throws<ArgumentException>(() => new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ok", ResourceRole.Export, 0.0, 0.0, 1.0, 0.0, 0.5, "partially-matched"));
            foreach (string state in new[]
            {
                "insufficient-electric-charge",
                "checkpoint-capture-failed",
                "exporter-resource-removal-failed",
                "exporter-electric-charge-removal-failed",
                "importer-resource-addition-failed",
                "importer-electric-charge-removal-failed"
            })
                Equal(state, new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ok",
                    ResourceRole.Export, 0.0, 0.05, 1.0, 0.0, 0.0, state).ExchangeStateCode);
            Throws<ArgumentException>(() => new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ok", ResourceRole.Export, 0.5, 0.0, 1.0, 0.0, "fulfilled"));
            Throws<ArgumentException>(() => new ExchangeResourceSnapshot("Ore", 1.0, 0.0, 1.0));
            ResourceActivitySnapshot detail = new ResourceActivitySnapshot("Ore", 1.0, 0.01, 0.0, 0.0, null);
            Throws<ArgumentException>(() => new TerminalActivitySnapshot(0.0, 0.01, 0.0, 0.0, null, new List<ResourceActivitySnapshot> { detail, detail }));
            Throws<ArgumentException>(() => new TerminalActivitySnapshot(0.0, 1.0, 0.0, 0.0, null, new List<ResourceActivitySnapshot> { detail }));
            Throws<ArgumentOutOfRangeException>(() => new TerminalActivitySnapshot(0.0, double.NaN, 0.0, 0.0, 0.0, null, new List<ResourceActivitySnapshot>()));
            Throws<ArgumentException>(() => new DepotLinkSnapshot(
                0.0,
                new RuntimeStatusSnapshot(0.0, 0.0, ResourceCacheAdapterState.NotPresent, "not-present", true),
                new List<SoiExchangeSnapshot> { null },
                new List<TerminalSnapshot>()));
        }

        private static void ExchangeStateVocabularyIsCanonical()
        {
            string[] states =
            {
                ExchangeStateCodes.Inactive,
                ExchangeStateCodes.Fulfilled,
                ExchangeStateCodes.Offering,
                ExchangeStateCodes.Requesting,
                ExchangeStateCodes.UnfulfilledOffer,
                ExchangeStateCodes.UnfulfilledRequest,
                ExchangeStateCodes.InsufficientElectricCharge,
                ExchangeStateCodes.CheckpointCaptureFailed,
                ExchangeStateCodes.ExporterResourceRemovalFailed,
                ExchangeStateCodes.ExporterElectricChargeRemovalFailed,
                ExchangeStateCodes.ImporterResourceAdditionFailed,
                ExchangeStateCodes.ImporterElectricChargeRemovalFailed,
                ExchangeStateCodes.Blocked,
                ExchangeStateCodes.IneligibleResource
            };
            foreach (string state in states)
            {
                True(ExchangeStateCodes.IsDefined(state));
                Equal(state, new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ok",
                    ResourceRole.Export, 0.0, 0.0, 1.0, 0.0, 0.0, state).ExchangeStateCode);
                Throws<ArgumentException>(() => new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ok",
                    ResourceRole.Export, 0.0, 0.0, 1.0, 0.0, 0.0, state.ToUpperInvariant()));
            }
            False(ExchangeStateCodes.IsDefined("future-state"));
            Throws<ArgumentException>(() => new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ok",
                ResourceRole.Export, 0.0, 0.0, 1.0, 0.0, 0.0, "future-state"));
        }

        private static void ExchangeSnapshotsValidateAndCopy()
        {
            var resources = new List<ExchangeResourceSnapshot>
            {
                new ExchangeResourceSnapshot("Ore", 10.0, 8.0, 5.0, 5.0, 3.0)
            };
            var soi = new SoiExchangeSnapshot("Mun", resources);
            resources.Clear();
            Equal(1, soi.Resources.Count);
            Equal(10.0, soi.Resources[0].OfferedUnits);
            Equal(8.0, soi.Resources[0].RequestedUnits);
            Equal(5.0, soi.Resources[0].MatchedUnits);
            Equal(5.0, soi.Resources[0].UnfulfilledOfferUnits);
            Equal(3.0, soi.Resources[0].UnfulfilledRequestUnits);

            var sois = new List<SoiExchangeSnapshot> { soi };
            var snapshot = new DepotLinkSnapshot(
                10.0,
                new RuntimeStatusSnapshot(10.0, 0.0, ResourceCacheAdapterState.Ready, "ready", true),
                sois,
                new List<TerminalSnapshot>());
            sois.Clear();
            Equal(1, snapshot.Sois.Count);
            Equal(5.0, snapshot.Sois[0].Resources[0].UnfulfilledOfferUnits);

            Throws<ArgumentException>(() => new SoiExchangeSnapshot(
                "Mun",
                new List<ExchangeResourceSnapshot>
                {
                    new ExchangeResourceSnapshot("Ore", 1.0, 1.0, 0.0),
                    new ExchangeResourceSnapshot("Ore", 2.0, 2.0, 0.0)
                }));
            Throws<ArgumentOutOfRangeException>(() => new ExchangeResourceSnapshot("Ore", 1.0, 1.0, 2.0, 0.0, 0.0));
            Throws<ArgumentException>(() => new ExchangeResourceSnapshot("Ore", 1.0, 1.0, 0.0, 0.0, 1.0));
            Throws<ArgumentOutOfRangeException>(() => new ExchangeResourceSnapshot("Ore", double.NaN, 0.0, 0.0, 0.0, 0.0));
        }

        private static void TerminalExchangeResourceValidatesRoleState()
        {
            var inactive = new TerminalResourceSnapshot("Ore", 1.0, 2.0, 1.0, 2.0, true, "ready");
            False(inactive.Role.HasValue);
            Equal(0.0, inactive.OfferedUnits);
            Equal("inactive", inactive.ExchangeStateCode);

            var exported = new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Export, 0.0, 5.0, 0.0, 2.0, "offering");
            Equal(ResourceRole.Export, exported.Role.Value);
            Equal(2.0, exported.MatchedUnits);

            var marginExported = new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Export, 0.0, 0.17, 5.0, 0.0, 2.0, "offering");
            Equal(0.17, marginExported.MarginPercent.Value);
            Throws<ArgumentOutOfRangeException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Export, 0.0, 1.01, 5.0, 0.0, 2.0, "offering"));

            Throws<ArgumentException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Export, null, 5.0, 0.0, 2.0, "offering"));
            Throws<ArgumentOutOfRangeException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Import, 1.1, 0.0, 5.0, 0.0, "requesting"));
            Throws<ArgumentException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", null, null, 1.0, 0.0, 0.0, "offering"));
            Throws<ArgumentException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Export, 0.0, 5.0, 1.0, 0.0, "offering"));
            Throws<ArgumentException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Import, 1.0, 1.0, 5.0, 0.0, "requesting"));
            Throws<ArgumentException>(() => new TerminalResourceSnapshot(
                "Ore", 5.0, 10.0, 5.0, 10.0, true, "ready", ResourceRole.Export, 0.0, 5.0, 0.0, 0.0, "unknown"));
        }

        private static void ServiceCommandsFlushBeforeMutation()
        {
            var snapshot = new DepotLinkSnapshot(
                0.0,
                new RuntimeStatusSnapshot(0.0, 0.0, ResourceCacheAdapterState.NotPresent, "not-present", true),
                new List<SoiExchangeSnapshot>(),
                new List<TerminalSnapshot>());
            var service = new FakeDepotLinkService(snapshot);
            TerminalHandle handle = new TerminalHandle(Guid.NewGuid(), 42);
            service.SetResourcePolicy(handle, new ResourcePolicyUpdate("LiquidFuel", ResourceRole.Export, 0.25));
            service.ClearResourcePolicy(handle, "Oxidizer");
            Equal(2, service.FlushCount);
            Equal(handle, service.LastTerminal.Value);
            Equal("LiquidFuel", service.ResourcePolicyUpdates[0].ResourceName);
            Equal(ResourceRole.Export, service.ResourcePolicyUpdates[0].Role);
            Equal("Oxidizer", service.LastClearedResource);
        }

        private static void SettingsParseCanonicalAndLegacyKeys()
        {
            var canonical = new ConfigNode("DEPOTLINK_SETTINGS");
            canonical.AddValue("schemaVersion", "1");
            canonical.AddValue("enableHomeworldExchange", "true");
            ConfigNode resource = canonical.AddNode("RESOURCE");
            resource.AddValue("name", "ElectricCharge");
            resource.AddValue("enabled", "false");
            DepotLinkSettings settings = DepotLinkSettings.FromNodes(new[] { canonical });
            True(settings.EnableHomeworldExchange);
            True(settings.IsResourceDisabled("ElectricCharge"));

            var legacy = new ConfigNode("DEPOTLINK_SETTINGS");
            legacy.AddValue("schemaVersion", "1");
            legacy.AddValue("enableHomeworldBroker", "true");
            settings = DepotLinkSettings.FromNodes(new[] { legacy });
            True(settings.EnableHomeworldExchange);

            var future = new ConfigNode("DEPOTLINK_SETTINGS");
            future.AddValue("schemaVersion", "99");
            future.AddValue("enableHomeworldExchange", "true");
            var warnings = new List<string>();
            settings = DepotLinkSettings.FromNodes(new[] { future }, warnings.Add);
            False(settings.EnableHomeworldExchange);
            Equal(1, warnings.Count);
        }

        private static void ResourcePolicyValidatesRolesAndDefaults()
        {
            ResourcePolicy policy;
            string error;
            True(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, 0.0, out policy, out error));
            True(ResourcePolicy.TryCreate("Ore", ResourceRole.Export, 1.0, out policy, out error));
            False(ResourcePolicy.TryCreate("", ResourceRole.Import, 0.5, out policy, out error));
            False(ResourcePolicy.TryCreate("Ore", (ResourceRole)99, 0.5, out policy, out error));
            False(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, double.NaN, out policy, out error));
            False(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, -0.01, out policy, out error));
            False(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, 1.01, out policy, out error));
            True(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, 0.5, 0.12, out policy, out error));
            Equal(0.12, policy.MarginPercent);
            False(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, 0.5, double.NaN, out policy, out error));
            False(ResourcePolicy.TryCreate("Ore", ResourceRole.Import, 0.5, 1.01, out policy, out error));
            Equal(1.0, ResourcePolicy.DefaultTargetPercent(ResourceRole.Import));
            Equal(0.0, ResourcePolicy.DefaultTargetPercent(ResourceRole.Export));
            Equal(ResourcePolicy.DefaultMarginPercent, ResourcePolicy.CreateDefault("Ore", ResourceRole.Import).MarginPercent);
            Equal(1.0, new ResourcePolicyUpdate("Ore", ResourceRole.Import).TargetPercent);
            Equal(0.0, new ResourcePolicyUpdate("Ore", ResourceRole.Export).TargetPercent);
            Equal(ResourcePolicy.DefaultMarginPercent, new ResourcePolicyUpdate("Ore", ResourceRole.Export).MarginPercent);
        }

        private static void ResourcePolicySerializerIsCanonical()
        {
            var node = new ConfigNode("MODULE");
            node.AddNode(ResourcePolicyNode("Water", ResourceRole.Import, 1.0));
            node.AddNode(ResourcePolicyNode("Ore", ResourceRole.Export, 0.25));
            node.AddNode(ResourcePolicyNode("Ore", ResourceRole.Import, 0.5));
            var warnings = new List<string>();
            Dictionary<string, ResourcePolicy> loaded = ResourcePolicySerializer.Load(node, warnings.Add);
            Equal(2, loaded.Count);
            Equal(ResourceRole.Import, loaded["Ore"].Role);
            True(warnings.Count >= 1);

            var saved = new ConfigNode("MODULE");
            ResourcePolicySerializer.Save(saved, loaded.Values);
            True(ResourcePolicySerializer.IsCanonical(saved));
            Equal(2, saved.GetNodes("POLICY").Length);
            Equal(0, saved.GetNodes("POLICY")[0].GetValues("mode").Length);
            Equal(1, saved.GetNodes("POLICY")[0].GetValues("marginPercent").Length);
            False(ResourcePolicySerializer.IsCanonical(node));

            var oldCanonical = new ConfigNode("MODULE");
            ConfigNode oldPolicy = oldCanonical.AddNode("POLICY");
            oldPolicy.AddValue("resource", "Ore");
            oldPolicy.AddValue("role", "Export");
            oldPolicy.AddValue("targetPercent", "0.25");
            True(ResourcePolicySerializer.IsCanonical(oldCanonical));
            Equal(ResourcePolicy.DefaultMarginPercent, ResourcePolicySerializer.Load(oldCanonical)["Ore"].MarginPercent);

            var duplicateMargin = oldCanonical.CreateCopy();
            duplicateMargin.GetNodes("POLICY")[0].AddValue("marginPercent", "0.05");
            duplicateMargin.GetNodes("POLICY")[0].AddValue("marginPercent", "0.06");
            False(ResourcePolicySerializer.IsCanonical(duplicateMargin));
            Equal(0, ResourcePolicySerializer.Load(duplicateMargin).Count);

            var invalidMargin = oldCanonical.CreateCopy();
            invalidMargin.GetNodes("POLICY")[0].AddValue("marginPercent", "1.01");
            False(ResourcePolicySerializer.IsCanonical(invalidMargin));
            Equal(0, ResourcePolicySerializer.Load(invalidMargin).Count);
        }

        private static void ExchangeStateMigratesEmptyLegacyState()
        {
            var node = new ConfigNode("SCENARIO");
            node.AddValue("lastProcessedUT", "12.5");
            ExchangeStateLoadResult loaded = ExchangeStateSerializer.Load(node);
            True(loaded.Supported);
            var saved = node.CreateCopy();
            ExchangeStateSerializer.Save(saved, loaded.LastProcessedUt);
            Equal("2", saved.GetValue("version"));
            Equal(0, saved.GetNodes("BODY").Length);
            Equal(0, saved.GetNodes("RESOURCE").Length);
        }

        private static void ExchangeStateRefusesLegacyBalances()
        {
            var legacy = new ConfigNode("SCENARIO");
            ConfigNode body = legacy.AddNode("BODY");
            body.AddValue("name", "Mun");
            ConfigNode resource = body.AddNode("RESOURCE");
            resource.AddValue("name", "Ore");
            resource.AddValue("amount", "2");
            ExchangeStateLoadResult loaded = ExchangeStateSerializer.Load(legacy);
            False(loaded.Supported);
            Equal("legacy-broker-balance", loaded.ErrorCode);
            True(loaded.RawNode != null);

            var destination = new ConfigNode("SCENARIO");
            ExchangeStateSerializer.SaveRaw(destination, loaded.RawNode);
            Equal("Mun", destination.GetNodes("BODY")[0].GetValue("name"));

            var future = new ConfigNode("SCENARIO");
            future.AddValue("version", "99");
            future.AddValue("futureValue", "preserve-me");
            loaded = ExchangeStateSerializer.Load(future);
            False(loaded.Supported);
            Equal("unsupported-schema-version", loaded.ErrorCode);
            Equal("preserve-me", loaded.RawNode.GetValue("futureValue"));
        }

        private static void ExchangeStateSerializerPreservesCanonicalAndFutureState()
        {
            var saved = new ConfigNode("SCENARIO");
            saved.AddValue("name", "DepotLinkScenario");
            saved.AddValue("scene", "5, 6, 7");
            ExchangeStateSerializer.Save(saved, 123.25);
            Equal("2", saved.GetValue("version"));
            Equal("123.25", saved.GetValue("lastProcessedUT"));
            Equal(0, saved.GetNodes("BODY").Length);
            Equal("DepotLinkScenario", saved.GetValue("name"));
            ExchangeStateLoadResult roundTrip = ExchangeStateSerializer.Load(saved);
            True(roundTrip.Supported);
            Equal(2, roundTrip.Version);
            Equal(123.25, roundTrip.LastProcessedUt);

            var emptyV1 = new ConfigNode("SCENARIO");
            emptyV1.AddValue("version", "1");
            emptyV1.AddValue("lastProcessedUT", "9.5");
            ExchangeStateLoadResult migrated = ExchangeStateSerializer.Load(emptyV1);
            True(migrated.Supported);
            Equal(1, migrated.Version);
            True(migrated.HasLastProcessedUt);
            Equal(9.5, migrated.LastProcessedUt);

            var missingVersion = new ConfigNode("SCENARIO");
            missingVersion.AddValue("lastProcessedUT", "10.5");
            ExchangeStateLoadResult missingResult = ExchangeStateSerializer.Load(missingVersion);
            True(missingResult.Supported);
            Equal(1, missingResult.Version);
            Equal(10.5, missingResult.LastProcessedUt);
            ExchangeStateSerializer.Save(missingVersion, 10.5);
            Equal("2", missingVersion.GetValue("version"));

            var zeroV1 = new ConfigNode("SCENARIO");
            zeroV1.AddValue("version", "1");
            ConfigNode zeroBody = zeroV1.AddNode("BODY");
            zeroBody.AddValue("name", "Mun");
            zeroBody.AddNode(ResourceNode("Ore", "0"));
            ExchangeStateSerializer.Save(zeroV1, 11.0);
            Equal("2", zeroV1.GetValue("version"));
            Equal(0, zeroV1.GetNodes("BODY").Length);

            var zeroV2 = new ConfigNode("SCENARIO");
            zeroV2.AddValue("version", "2");
            zeroV2.AddValue("lastProcessedUT", "12.0");
            ConfigNode staleBody = zeroV2.AddNode("BODY");
            staleBody.AddValue("name", "Mun");
            staleBody.AddNode(ResourceNode("Ore", "0"));
            True(ExchangeStateSerializer.Load(zeroV2).Supported);
            ExchangeStateSerializer.Save(zeroV2, 12.5);
            Equal("2", zeroV2.GetValue("version"));
            Equal(0, zeroV2.GetNodes("BODY").Length);

            var legacy = new ConfigNode("SCENARIO");
            legacy.AddValue("version", "1");
            legacy.AddValue("lastProcessedUT", "9.5");
            ConfigNode body = legacy.AddNode("BODY");
            body.AddValue("name", "Mun");
            body.AddNode(ResourceNode("Ore", "0.01"));
            ExchangeStateLoadResult refused = ExchangeStateSerializer.Load(legacy);
            False(refused.Supported);
            True(refused.RequiresLegacyReset);
            Equal("legacy-broker-balance", refused.ErrorCode);
            Equal("0.01", refused.RawNode.GetNodes("BODY")[0].GetNodes("RESOURCE")[0].GetValue("amount"));
            Throws<InvalidOperationException>(() => ExchangeStateSerializer.Save(legacy, 9.5));
            Equal("1", legacy.GetValue("version"));
            Equal("0.01", legacy.GetNodes("BODY")[0].GetNodes("RESOURCE")[0].GetValue("amount"));

            var missingLegacy = new ConfigNode("SCENARIO");
            ConfigNode missingBody = missingLegacy.AddNode("BODY");
            missingBody.AddValue("name", "Mun");
            missingBody.AddNode(ResourceNode("Ore", "0.02"));
            ExchangeStateLoadResult missingRefused = ExchangeStateSerializer.Load(missingLegacy);
            False(missingRefused.Supported);
            True(missingRefused.RequiresLegacyReset);
            Equal("legacy-broker-balance", missingRefused.ErrorCode);
            Throws<InvalidOperationException>(() => ExchangeStateSerializer.Save(missingLegacy, 9.5));
            False(missingLegacy.HasValue("version"));
            Equal("0.02", missingLegacy.GetNodes("BODY")[0].GetNodes("RESOURCE")[0].GetValue("amount"));

            var future = new ConfigNode("SCENARIO");
            future.AddValue("version", "99");
            future.AddValue("futureValue", "preserve-me");
            ExchangeStateLoadResult futureResult = ExchangeStateSerializer.Load(future);
            False(futureResult.Supported);
            Equal("unsupported-schema-version", futureResult.ErrorCode);
            Equal("preserve-me", futureResult.RawNode.GetValue("futureValue"));
            Throws<InvalidOperationException>(() => ExchangeStateSerializer.Save(future, 13.0));
            Equal("99", future.GetValue("version"));
            Equal("preserve-me", future.GetValue("futureValue"));

            var invalid = new ConfigNode("SCENARIO");
            invalid.AddValue("version", "2");
            invalid.AddValue("lastProcessedUT", "not-a-number");
            ExchangeStateLoadResult invalidResult = ExchangeStateSerializer.Load(invalid);
            False(invalidResult.Supported);
            Equal("invalid-last-processed-ut", invalidResult.ErrorCode);
            True(invalidResult.RawNode != null);
            Throws<InvalidOperationException>(() => ExchangeStateSerializer.Save(invalid, 14.0));
            Equal("2", invalid.GetValue("version"));
            Equal("not-a-number", invalid.GetValue("lastProcessedUT"));
        }

        private static ConfigNode ResourceNode(string resource, string amount)
        {
            var node = new ConfigNode("RESOURCE");
            node.AddValue("name", resource);
            node.AddValue("amount", amount);
            return node;
        }

        private static ConfigNode ResourcePolicyNode(string resource, ResourceRole role, double target)
        {
            var node = new ConfigNode("POLICY");
            node.AddValue("resource", resource);
            node.AddValue("role", role.ToString());
            node.AddValue("targetPercent", target.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return node;
        }

        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures++; Console.WriteLine("FAIL " + name + ": " + exception.Message); }
        }

        private static void True(bool value) { if (!value) throw new InvalidOperationException("Expected true."); }
        private static void False(bool value) { if (value) throw new InvalidOperationException("Expected false."); }
        private static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("Expected " + expected + " but was " + actual + ".");
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
        }
    }
}
