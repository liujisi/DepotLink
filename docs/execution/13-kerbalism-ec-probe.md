# Kerbalism production companion

`DepotLinkKerbalism` is an optional production package that depends on both
DepotLink and the exact supported Kerbalism build. DepotLink core remains free
of Kerbalism types and retains its original direct settlement path when the
companion is absent.

Build and verify from the exchange worktree:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Debug -RunTests
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -RunTests
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-kerbalism-probe.ps1 -Configuration Debug -RunTests
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-kerbalism-probe.ps1 -Configuration Release -RunTests
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\verify-kerbalism-probe.ps1 -Configuration Release
```

The historical script names retain `probe` to avoid unnecessary workflow
churn. Their artifacts and assembly metadata are production-named. Package
verification stages only the companion DLL, its config, and the hidden receipt
resource; it excludes DepotLink, Kerbalism, Harmony, KSP/Unity assemblies,
symbols, source, and logs.

## Runtime contract

1. The companion registers a Kerbalism-agnostic deferred-EC backend with
   DepotLink. Registration, compatibility, or Harmony failure leaves the core
   fail-closed rather than silently falling back to direct EC mutation.
2. Core planning grants each endpoint its normal continuous throughput budget
   but does not cap it by the currently stored battery when the deferred backend
   is active.
3. Each planned match becomes one session-only token. The companion injects an
   ElectricCharge input plus dumpable `_DepotLinkReceipt` output into the exact
   Kerbalism 3.32 `VesselResources.Sync` pass for each endpoint.
4. Kerbalism's `ResourceRecipe.left` determines actual endpoint fulfillment.
   Payload remains untouched until both endpoint results are known.
5. On the next DepotLink after-`FixedUpdate` flush, core re-resolves the unique
   representative terminal part IDs, current vessel GUIDs, SOI, roles,
   thresholds, resource amounts, and destination capacity. It commits only the
   common EC-authorized payload, using payload-only checkpoints and destructive-
   first rollback.
6. Existing cache invalidation then purges both touched Kerbalism vessel caches,
   so the next Kerbalism pass establishes its baseline from the committed
   physical payload.

There is at most one in-flight transaction per representative endpoint.
Multiple resources sharing an endpoint rotate deterministically. A vessel GUID
change is tolerated when the same persistent terminal part is still unique;
missing, ambiguous, merged, or policy-changed endpoints are retired without a
payload commit. Save/load resets all pending session state, so no token is
replayed.

Bounded loss is intentional. If Kerbalism authorized EC but topology or payload
revalidation later fails, DepotLink does not refund that EC. Ambiguous tokens
are never replayed, and payload may not duplicate. This models a failed cargo
flight without adding a refund ledger.

## Compatibility and telemetry

The companion accepts only Kerbalism assembly version `3.32.0.0`, module MVID
`f80c8e03-54b3-4123-a091-6faa04638581`, and the validated public
`VesselResources.Sync`/`ResourceRecipe` surface. It patches one Sync method with
one prefix, postfix, and finalizer. Harmony callbacks only inject and resolve EC
recipes; they never call core, mutate payload, purge caches, or patch reactors.

Successful authorization telemetry is sampled at most once per real second and
includes the core token, body/resource, requested tonnes, endpoint part IDs,
requested EC, fulfilled EC, and status. Ambiguous/failure outcomes warn
immediately. DepotLink's existing bounded exchange log reports committed
payload. The Kerbalism broker name is `DepotLink`.

## In-game acceptance

Use a disposable save with an importer and exporter in one SOI:

1. Confirm `KSP.log` reports the exact compatible version/MVID and one installed
   `VesselResources.Sync` patch. The old `Start EC rate probe` PAW event must be
   absent; production scheduling is automatic.
2. With generation above transport demand, verify payload transfers at one-times
   and high warp while the battery stays stable and the Kerbalism monitor shows
   the `DepotLink` EC broker.
3. Turn generation off. Verify fulfillment and payload scale down or wait; no
   endpoint invents power and cargo never changes on only one side.
4. Switch vessels, reload the save, and repeat with loaded/unloaded roles. Stock
   amounts, Kerbalism `ResourceInfo`, monitor values, and save snapshots must
   agree.
5. Confirm the next Kerbalism pass reports no incoherent external producer and
   does not refuse high warp. Review sampled `deferred-authorization` lines and
   bounded `Exchange ... moved ...` lines for requested, fulfilled, and committed
   evidence.
