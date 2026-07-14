# Transaction engine execution plan

> Historical warehouse-prototype plan. Superseded for new implementation by `09-exchange-contract-gate.md` and `10-exchange-runtime-handoff.md`.

## Objective and boundary

Implement deterministic, testable transaction planning and committing for one elapsed-UT interval. This lane does not own ScenarioModule wiring, toolbar UI, part configuration, packaging, or persistence formats.

- Branch: `feature/transaction-engine`
- Worktree: a sibling `DepotLink-core` checkout
- Start condition: reviewed foundation merged into `main`
- Owned paths: `src/DepotLink/Transactions/**`, `src/DepotLink/Resources/**`, and `tests/DepotLink.Core.Tests/**`

## Transaction tick

The engine receives current terminal/resource snapshots, body ledgers, elapsed UT, resource definitions, and settings.

Per terminal:

```text
mass budget = throughputTonsPerDay * elapsedUT / 21600
```

- Imports and exports share this budget.
- EC is operating cost, not cargo mass.
- Unused budget is discarded after the tick.
- Zero, negative, NaN, infinite, or backwards elapsed time moves nothing.
- There is no queue, stored capacity, commissioning state, or interval cap.
- Exports are planned and committed before imports.

## Eligibility evaluator

Return structured success or blocked reasons. Require:

- Exactly one enabled terminal.
- Vessel type is not EVA, debris, flag, asteroid, unknown object, or space object.
- Situation is landed, splashed, or orbiting.
- Orbit periapsis clears atmosphere or terrain using a documented conservative fallback.
- Body is enabled; Kerbin defaults disabled.
- Terminal policy parses successfully.
- Resource definition and accessible storage are valid.

The runtime lane supplies KSP observations; the transaction lane only evaluates normalized inputs.

## Resource access contract

`IVesselResourcePort` exposes accessible amount/capacity and bounded add/remove operations.

Both loaded and unloaded implementations must:

- Ignore tanks with `flowState == false`.
- Count percentage thresholds against accessible capacity only.
- Export proportionally to current tank amounts.
- Import proportionally to free capacity.
- Clamp every tank to `[0, maxAmount]`.
- Return actual units moved, never assume the requested delta succeeded.

Eligible resources have positive finite density, transferable stock mode, are not blacklisted, have accessible storage, and are not ElectricCharge.

## Policy evaluation

For accessible amount `A` and capacity `C`:

- Export surplus: `max(0, A - reserve)`.
- Import target: `max(0, target - A)`.
- Maintain: import to target below `target - deadband`; export to target above `target + deadband`; otherwise no intent.
- Percent values are converted using current `C` every tick.
- Targets/reserves clamp to `[0, C]`.
- Invalid/non-finite state produces a policy error, not movement.
- Units convert to mass with `tonnes = units * density`.

## Allocation

Exports do not compete for broker capacity. Within one terminal, equal-priority export intents receive an equal fulfillment fraction of requested mass until throughput or EC saturates.

Imports are processed by descending priority. Equal-priority demands use deterministic progressive proportional filling:

1. Express requests in tonnes.
2. Constrain each request by remaining demand, broker stock for that resource, terminal mass budget, vessel capacity, and available EC.
3. Increase active requests by the same fraction of unmet demand.
4. Remove saturated constraints and continue until no request can progress.
5. Start the next priority tier only after the higher tier cannot progress.

Stable ordering keys are body name, priority descending, resource name, vessel GUID, and terminal persistent part ID. Input enumeration order must not affect final allocation.

## EC cost

- Export charges the exporting terminal vessel; import charges the importing terminal vessel.
- `EC used = actual cargo tonnes * electricChargePerTon`.
- Insufficient EC scales movement rather than failing the tick.
- EC follows flow-state rules and is never a broker policy.
- Charge only for actual cargo movement.

## Plan and atomic commit

Planning is pure and does not mutate KSP objects. The committer operates on the Unity main thread.

For each transfer:

1. Record affected cargo tanks, EC tanks, and broker balance.
2. Revalidate current amount, capacity, broker stock, terminal budget, and EC.
3. Apply bounded cargo and EC changes.
4. Derive broker change from actual vessel change.
5. Roll back recorded values if a setter throws or produces an invalid result.
6. Normalize only tiny epsilon residuals; never hide meaningful loss.

Invariants:

```text
export vessel decrease == broker increase
import broker decrease == vessel increase
EC decrease == actual tonnes * EC/tonne
terminal mass used <= tick mass budget
no amount < 0 and no amount > capacity
```

## Telemetry output

Return an immutable tick result with:

- Actual units/tonnes exported and imported.
- EC consumed.
- Broker balances after settlement.
- Terminal budget used/remaining.
- Curtailment reason: throughput, EC, broker shortage, capacity, deadband, invalid policy, or ineligibility.
- Last result per terminal and per body/resource.

Do not log inside pure planning. Runtime logging consumes the result.

## Automated test matrix

- New baseline, zero elapsed time, backwards UT, and high-warp intervals.
- No capacity accumulation across idle ticks.
- Unit and percentage thresholds, including exact boundaries.
- Maintain deadband boundary cases.
- Several resource densities.
- Export-before-import shared budget behavior.
- Partial EC, empty EC, and zero debug EC cost.
- Broker scarcity and vessel capacity limits.
- Multiple priorities and equal-priority fairness.
- Several resources sharing one terminal budget.
- Determinism under shuffled inputs.
- Locked tanks and ineligible resource definitions.
- Duplicate-terminal blocking.
- Seeded randomized scenarios asserting conservation and bounds.

## Stop and merge criteria

- Pure tests pass without a running KSP process.
- Loaded and unloaded accessors pass focused integration fixtures.
- Conservation and throughput invariants appear in debug telemetry.
- No foundation/UI/content/packaging-owned files changed.
- Debug and Release build and `git diff --check` pass.
- Merge into the integration branch only; the feature worktree does not deploy to live GameData.
