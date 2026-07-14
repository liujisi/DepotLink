# Runtime and Kerbalism integration plan

> Historical warehouse-prototype plan. Preserve its validated adapter evidence, but follow `09-exchange-contract-gate.md` and `10-exchange-runtime-handoff.md` for new implementation.

## Objective and start gate

Connect the reviewed transaction engine to real KSP vessel state and the persisted broker. This is a join phase after foundation and transaction-engine completion, not an early independent lane.

- Suggested branch: `integration/runtime`
- Primary checkout owns integration and deployment.
- Requires the real terminal codec from foundation and the transaction result contract.

## Scheduler

Use one coroutine in Flight, Tracking Station, and Space Center:

```text
yield WaitForFixedUpdate
validate loaded game and ScenarioModule
read current universal time
flush one transaction interval
publish immutable status snapshot
```

Running after fixed updates places DepotLink mutations after stock and Kerbalism resource synchronization. On first load or backwards UT, set the baseline to current UT without moving resources. Advance the baseline after every valid flush, including idle ticks.

Policy edits call `FlushToNow()` before changing terminal state, so the old policy governs all elapsed time and the new policy starts at the edit instant.

## Terminal discovery

Discover vessels from current game state each tick; do not maintain a permanent registration database.

- Loaded vessels: locate live `ModuleDepotLinkTerminal` instances and live resources.
- Unloaded vessels: locate `ProtoPartModuleSnapshot` module values and `ProtoPartResourceSnapshot` resources.
- Stable handle combines current vessel identity and part persistent ID; stale operations fail without mutating another terminal.
- Multiple enabled terminals return a paused status.
- Vessel rename does not change policy identity.
- Docking/undocking, recovery, destruction, SOI change, and scene changes trigger refresh rather than bespoke account migration.

## Loaded and unloaded mutation

- Loaded accessor updates `PartResource.amount` only.
- Unloaded accessor updates `ProtoPartResourceSnapshot.amount` only.
- Both operate on the main thread, honor flow state, and use the same proportional distribution rules.
- Do not fire vessel-modification events for amount-only changes unless a verified consumer requires them.
- Deduplicate touched vessels before cache invalidation and UI refresh.

## Optional Kerbalism adapter

DepotLink must compile and run without Kerbalism.

At startup, use reflection to:

1. Find the loaded Kerbalism assembly.
2. Resolve `KERBALISM.ResourceCache`.
3. Bind public static `Purge(Vessel)` and retain `Purge(ProtoVessel)` as a fallback.
4. Cache the delegate.
5. Log binding status once.

After the complete transaction batch, purge each touched vessel once. Do not purge after every resource. If Kerbalism is absent, use a no-op invalidator. If Kerbalism is present but binding fails, keep mutations disabled by default for that session and show a compatibility warning; do not silently claim support.

## Logging and diagnostics

- Prefix lines with `[DepotLink]`.
- Log one concise tick summary only when something moved.
- Rate-limit repeated blocked/error messages by terminal and reason.
- Maintain a bounded non-persistent ring buffer for the UI.
- Verbose mode may show per-resource plans and conservation checks.
- Never log one line per idle physics tick.

Status snapshot includes scheduler UT, elapsed interval, adapter status, eligible/blocked terminals, structured reasons, actual movement, EC, curtailment, and broker balances.

## Runtime risk tests

Before live KSP testing, validate source, build outputs, assembly identity/version, reflected method binding, and focused diffs.

Then test:

- Loaded exporter/unloaded importer and the reverse.
- Both terminals unloaded from Tracking Station and Space Center.
- Five and twenty unloaded vessels to exercise Kerbalism rotation.
- 1x, moderate warp, and maximum rails warp.
- Save/reload, quicksave/load, revert, pause, and scene changes.
- Rename, docking, duplicate-terminal pause, undocking recovery, destruction, and SOI changes.
- Locked tanks and resources added/removed by docking.
- Immediate focus switch after an unloaded transaction.
- Kerbalism monitor values versus physical tanks after cache purge.
- No unexpected unsupported-broker top-warp restriction.

Life-support resources are an explicit high-risk matrix: Food, Water, and Oxygen under maintain policies at high warp. If these expose ordering-related starvation while fuels and industrial resources pass, stop for a user decision or explicitly blacklist them for the first release.

## Stop and merge criteria

- Optional adapter binds against the installed Kerbalism or fails closed visibly.
- Loaded/unloaded values agree after vessel focus changes.
- No duplication, loss, negative stock, overfill, or retroactive throughput.
- No transfer in ineligible situations.
- Fresh `KSP.log` contains no new DepotLink/Kerbalism exception, cache warning, or unsupported-broker regression.
- Scenario and terminal state remain canonical after save/reload.
- Focused source/compiled-output review passes before any runtime restart request.
