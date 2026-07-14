# Exchange runtime implementation handoff

## Objective

Replace the persistent warehouse planner/committer/runtime with a deterministic, conservative, many-to-many exchange. A resource moves only through an atomic match between an eligible exporter and importer in the same SOI. Preserve the already validated KSP loaded/unloaded adapters, terminal eligibility, elapsed-time throughput, optional Kerbalism cache invalidation, and fail-closed session safety.

Start only after `09-exchange-contract-gate.md` is implemented and merged.

## Evidence and root cause

The implemented prototype currently:

1. Evaluates vessel policies into export/import intents.
2. Deposits every export into a virtual/persistent `BrokerLedger`.
3. Withdraws imports from that ledger.
4. Commits one vessel plus broker mutation at a time.
5. Persists broker amounts in the scenario and publishes them as `BodyBrokerSnapshot` data.

That behavior permits export now and import later, which contradicts the approved exchange model. The live run also proved that per-fixed-update success logging produces thousands of misleading `Moved 0 t` lines.

## Decisions already made

- Resource roles and snapshots come from the common contract gate.
- No `IBrokerStore`, `BrokerLedger`, virtual broker, broker rollback, or broker balance remains in active runtime execution.
- No priorities. Scarcity and contention use deterministic proportional sharing.
- An unmatched offer/request changes presentation state but performs no resource mutation.
- Import and Export targets are persistent percentage controllers. Default Import is 100%; default Export is 0%.
- Both sides pay their configured throughput and EC cost.
- Matching is internally paired for atomic settlement, but player-visible route pairing does not exist.
- Routine transfer logs are interval/state-transition summaries, never per-frame messages.

## Owned files or modules

Primary runtime ownership:

- `src/DepotLink/Transactions/PolicyEvaluator.cs`
- `src/DepotLink/Transactions/TransactionModels.cs`
- `src/DepotLink/Transactions/TransactionPlanner.cs`
- `src/DepotLink/Transactions/TransactionCommitter.cs`
- `src/DepotLink/Transactions/TransactionCode.cs`
- `src/DepotLink/Domain/BrokerLedger.cs` removal after callers are gone
- `src/DepotLink/Persistence/BrokerStateSerializer.cs` replacement with version-2 runtime state serializer
- `src/DepotLink/Persistence/DepotLinkScenario.cs`
- `src/DepotLink/Modules/ModuleDepotLinkTerminal.cs` policy storage integration
- `src/DepotLink/Runtime/RuntimeModels.cs` implementations after the shared interface gate
- `src/DepotLink/Runtime/KspTerminalDiscovery.cs`
- `src/DepotLink/Runtime/DepotLinkRuntimeService.cs`
- `src/DepotLink/Runtime/KspRuntimeComposition.cs` only if constructor/state wiring changes
- `src/DepotLink/Resources/VesselResourcePorts.cs` only for paired-checkpoint support proven necessary by tests
- `tests/DepotLink.Core.Tests/Program.cs`
- `tests/DepotLink.Runtime.Tests/Program.cs`
- runtime-related cases in `tests/DepotLink.Foundation.Tests/Program.cs` only through a root-approved contract amendment

Preserve without redesign unless evidence requires otherwise:

- `EligibilityEvaluator`
- KSP resource tank adapters
- resource-definition eligibility and exact-name validation
- Kerbalism resource-cache invalidator binding
- terminal identity and duplicate-enabled-terminal rules

## Required invariants

- Per match: exporter resource decrease equals importer resource increase within the existing numeric tolerance.
- No successful result references a broker balance.
- Same resource exact name and same body internal name are required.
- Exporter and importer handles must differ.
- Exporter never crosses below its target; importer never crosses above its target/capacity.
- Sum of matched tonnes per terminal never exceeds `throughputTonsPerDay * elapsedUT / 21600`.
- EC used per terminal equals that terminal's actual matched tonnes times its EC-per-tonne setting.
- A terminal's throughput budget is shared by all its import and export roles.
- Input order does not affect the plan or settled totals.
- No counterpart, disabled terminal, blocked terminal, invalid resource, insufficient EC, or zero elapsed time causes resource mutation.
- A failed paired mutation rolls back both vessel ports. Any rollback failure fails closed for the remainder of the session.
- Policy/automation commands flush elapsed time under the old state first.
- Loaded/unloaded combinations have identical semantics.

## Non-goals and out-of-scope files

- No UI renderer work.
- No custom priority, fees, routes, queues, history, stored inventory, or commissioning state.
- No terminal mass/cost/art balance changes.
- No direct edit to installed third-party GameData.
- No pseudo-resource visibility cleanup beyond retaining positive-density exchange eligibility.
- No deployment or save mutation before root review and explicit legacy-state handling.

## Ordered implementation steps

### 1. Rewrite policy evaluation with tests first

Replace the old mode/deadband evaluator with role/percentage behavior:

- Import target amount = `TargetPercent * AccessibleCapacity`.
- Import raw request = `max(0, targetAmount - AccessibleAmount)`.
- Export target amount = `TargetPercent * AccessibleCapacity`.
- Export raw offer = `max(0, AccessibleAmount - targetAmount)`.
- When the request/offer is zero, return a fulfilled intent state rather than a deadband curtailment.

Test exact 0%, 100%, empty/full tanks, fractional capacities, invalid inventory, and stable boundary behavior.

### 2. Replace transfer models with paired exchange models

The plan must make both endpoints explicit. Recommended shape:

```text
PlannedExchange
  Exporter
  Importer
  ResourceName
  RequestedUnits
  PlannedUnits
  ExportBoundaryAmount
  ImportBoundaryAmount
  Density

SettledExchange
  Plan
  ActualUnits
  ExporterElectricChargeUsed
  ImporterElectricChargeUsed
  Reason / FailureKind
```

Terminal plan/result objects retain requested/planned/actual import/export tonnes and budget. Exchange resource results expose offered, requested, matched, and unfulfilled units, not a balance.

Remove broker-specific failure kinds. Distinguish exporter rollback, importer rollback, both rollback, ordinary mutation failure, and abort-after-rollback-failure.

### 3. Implement deterministic proportional matching

Build raw intents only for eligible terminals/resources. Group by exact `(BodyName, ResourceName)`.

Use a residual progressive algorithm so unmatched resources do not permanently consume another resource's terminal budget:

1. Sort terminals and intents by body, resource, and `TerminalHandle` for deterministic behavior.
2. Compute each terminal's remaining mass budget from throughput and elapsed UT.
3. Convert available EC to an additional terminal mass ceiling when EC-per-tonne is positive.
4. Ignore markets lacking either residual offers or residual requests, but retain their unfulfilled state.
5. Within each terminal, provisionally distribute remaining mass budget proportionally across its still-matchable residual intents.
6. Within each market, accept the smaller provisional side and proportionally scale the larger side to it.
7. Add accepted mass to each intent, subtract it from residual intent demand and terminal budgets, then repeat while progress exceeds epsilon.
8. Use a bounded iteration guard derived from intent count. If progress cannot converge deterministically, return no mutable plan and a structured planner failure; do not guess.
9. Convert final per-intent allocations back to resource units by density.

After allocations balance per market, pair exporters and importers deterministically by sorted handle, walking both allocated lists and emitting `PlannedExchange` edges for the minimum remaining units.

Required properties:

- Sum exporter allocation equals sum importer allocation per market.
- Every terminal remains within throughput and EC mass ceilings.
- Same-priority concept is absent; proportional fairness applies to everyone.
- Reversing input order yields the same plan signature.

### 4. Implement atomic paired settlement

For each planned exchange:

1. Re-read exporter/importer resource and ElectricCharge inventories.
2. Revalidate resource eligibility, exporter surplus, importer target room/free capacity, both remaining throughput budgets, and both EC ceilings.
3. Determine one final unit amount limited by every constraint.
4. Capture exporter and importer checkpoints for the resource and ElectricCharge before mutation.
5. Remove resource and EC from exporter.
6. Add the exact resource amount to importer and remove importer EC.
7. Require exporter removal and importer addition to match the same unit amount.
8. On any exception or mismatch, roll back both checkpoints.
9. Abort remaining settlement and fail the session closed if either rollback fails.

Do not create a transient broker object to simplify commit. The paired checkpoints are the transaction boundary.

### 5. Replace scenario ledger persistence

- Remove `Ledger` from `IRuntimeState` and `DepotLinkScenario`.
- Replace `BrokerStateSerializer` with a runtime-state serializer that saves version 2 and `lastProcessedUT` only.
- Preserve unsupported raw state when fail-closed, following the current safety pattern.
- Detect non-zero version-1 balances and report `legacy-broker-balance` without erasing them.
- Permit empty version-1 state to migrate to version 2.
- Keep `ResetForLoad(CurrentUniversalTime())` behavior so loading does not grant retroactive throughput.

### 6. Wire new terminal policy storage

- Replace loaded and unloaded delegates in `KspTerminalDiscovery` with the frozen `ResourcePolicy` codec.
- Both paths must support Set, Clear, canonical-validation, and exact resource validation.
- Persist roles in both live `ModuleDepotLinkTerminal` and unloaded `ProtoPartModuleSnapshot` nodes.
- Automation toggles remain independent of resource roles.
- Old policy nodes are not guessed into the new schema. Do not erase them silently during deployment preparation.

### 7. Publish exchange snapshots and stable state codes

`DepotLinkRuntimeService.RefreshSnapshot` must project current raw intents and matched plans into the common DTOs:

- `SoiExchangeSnapshot` exists only for SOIs containing at least one terminal.
- Terminal resources expose role/target and current offered/requested/matched units.
- `fulfilled` means the configured target currently requires no movement.
- `offering`/`requesting` means a raw intent exists and at least some match is planned.
- `unfulfilled-*` means a raw intent exists with no planned counterpart.
- Any positive settled amount publishes the role state (`offering` or `requesting`); zero settled amount with an outstanding intent publishes the matching unfulfilled state.
- Terminal/resource ineligibility takes precedence as `blocked` or `ineligible-resource`.

Update activity tracking to attach one settled exchange to both terminal endpoints. Cache invalidation must invalidate both touched vessel identities once.

### 8. Aggregate success logging

Replace `LogResult` per-tick success output with an accumulator keyed by body/resource/direction or by paired endpoints:

- Accumulate actual units/tonnes and exchange count.
- Emit no more often than every 10 real-time seconds, on meaningful state transition, scene teardown/save flush, or failure.
- Include body, resource, exporter/importer names where bounded, actual non-zero units/tonnes, and curtailment/failure state.
- Keep warnings/failures immediate and independently rate-limited.
- Never format a positive movement as zero; select precision based on magnitude.

### 9. Remove obsolete code only after callers are gone

Delete or replace:

- `IBrokerStore`
- `BrokerLedger`
- virtual broker logic
- warehouse balance DTOs
- broker-specific serializer tests
- broker rollback paths
- `BrokerShortage` and `Deadband` reasons
- priority allocation tests and fields

Do not remove prior live evidence documents.

## Verification commands or checks

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Debug -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\verify-package.ps1 -Configuration Release
git diff --check
```

Focused automated tests must include:

- one exporter/one importer exact conservation
- no counterpart produces zero mutations
- smaller offer and smaller request bounds
- multiple exporters/multiple importers proportional fairness
- input-order determinism
- no cross-SOI match
- no self-match
- multiple resources share each terminal's mass budget
- unmatched resource does not starve a matchable resource forever
- both endpoint throughput ceilings
- both endpoint EC ceilings and costs
- exporter/importer target boundaries
- disabled/blocked/duplicate terminals
- invalid/massless/locked resources
- exporter mutation failure, importer mutation failure, and every rollback failure combination
- abort after rollback failure
- policy mutation flushes old elapsed state
- save/load provides no retroactive throughput
- version-2 state contains no `BODY/RESOURCE/amount`
- non-zero version-1 balance fails closed
- loaded/unloaded runtime adapter combinations
- bounded logging and non-zero precision

## Manual runtime acceptance

Use a backed-up exchange-specific test save, not the legacy warehouse save without reset.

1. Configure an orbital LiquidFuel exporter at 0% and a landed importer at 100% in Dipuc.
2. Confirm both vessel totals change, no scenario balance appears, and total vessel LiquidFuel is conserved.
3. Disable/remove the importer; confirm the exporter stops immediately with an unfulfilled offer and retains its fuel.
4. Re-enable the importer; confirm matching resumes.
5. Reverse active vessel to exercise loaded/unloaded endpoints.
6. Time-warp a measured UT interval and verify both per-terminal mass budgets.
7. Add a second importer and exporter; verify proportional results and deterministic totals.
8. Move one terminal to another SOI; confirm matching stops across the boundary.
9. Save/reload with fulfilled and unfulfilled roles; confirm roles persist and no resource moves during load.
10. Exit cleanly; inspect the bounded fresh `KSP.log` and save scenario.

## Acceptance criteria

- No resource balance is stored by DepotLink.
- Every actual unit removed from exporters appears on importers in the same settlement.
- No match occurs without both roles in one SOI.
- Throughput, EC, target, eligibility, loaded/unloaded, and fail-closed behavior remain proven.
- Snapshot state fully supports the approved global and terminal UI.
- A ten-minute normal transfer does not generate thousands of log lines.

## Stop conditions and open uncertainties

Stop and report evidence if:

- paired rollback cannot restore both endpoints exactly
- planner output changes with input order
- any plan has unequal market export/import totals
- a non-zero legacy balance would be erased or ignored
- KSP resource/cache behavior changes between loaded and unloaded settlement
- the shared contract must change after the UI lane has started
- the configured `execution` role cannot be spawned and verified as Lunar/Max

## Relevant pre-existing or concurrent changes

- Preserve the resource-definition enumeration fix and precise broker-eligibility status work from `4d5b681`.
- Preserve the resource-backed exact-name validation and PAW feedback from `83199e1`, adapting terminology to exchange roles.
- DL-003 logging aggregation is included in this runtime scope.
- DL-008 technical-resource hiding remains deferred and must not broaden this change.
- The UI lane may run after the common gate but owns no files listed above.
