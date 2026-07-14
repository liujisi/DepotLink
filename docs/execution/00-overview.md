# Execution overview and dependency graph

## Outcome

Convert the validated warehouse prototype into the approved matched exchange and replace its management window with the fixed, progressive-disclosure panel.

```mermaid
flowchart TD
    E[Validated warehouse prototype] --> C[Exchange contract gate]
    C --> R[Paired exchange runtime]
    C --> U[Fixed-panel management UI]
    R --> I[Integration review]
    U --> I
    I --> V[Backed-up live verification]
    V --> B[Balance and art]
    B --> A[Release candidate]
```

## Current common gate, sequential

Implement `09-exchange-contract-gate.md` first. It freezes:

- Import/Export resource role and percentage target.
- Version-2 terminal policy serialization.
- Exchange-only scenario state with no resource balance.
- Immutable SOI/terminal/resource exchange snapshots.
- Exact UI command facade.
- Fake-service/test seam.
- Legacy-state detection and deployment stop conditions.

No runtime or UI lane may independently change these shapes.

## Parallel lanes after the gate

### Runtime

Follow `10-exchange-runtime-handoff.md`.

- Replace virtual/persistent broker allocation with deterministic matched offers/requests.
- Commit exporter/importer pairs atomically.
- Preserve loaded/unloaded discovery, eligibility, throughput, EC, cache invalidation, and fail-closed safety.
- Replace broker persistence and aggregate transfer logging.

### UI

Follow `11-fixed-panel-ui-handoff.md`.

- Build one fixed-width IMGUI panel against fake exchange snapshots.
- Global collapsible SOI/terminal tree, terminal resources, and resource settings are in-place pages.
- Package self-owned semantic icons and one tooltip service.
- Remove duplicate overview/configuration hierarchy, free-form fields, resizing, and nested scrolling.

The lanes are safe to parallelize only when their file ownership is disjoint and the common gate is unchanged.

## Integration and verification

- Root reviews actual diffs and shared-contract compatibility.
- Debug and Release tests pass before deployment.
- Review assembly references and package manifest.
- Confirm KSP is stopped before replacing the live DLL.
- Back up and inspect every save containing DepotLink scenario or policy data.
- Do not silently erase legacy broker balances.
- Run paired transfer, no-counterparty, loaded/unloaded, time-warp, save/reload, multi-SOI, many-to-many fairness, and UI-scale tests.
- Inspect bounded fresh `KSP.log` and save evidence.

## Global stop conditions

Stop and return for root design review if implementation requires:

- stored resource inventory, routes, queues, or accumulated unused throughput
- silent loss of legacy broker balance
- order-dependent or non-conserving matching
- a hard Kerbalism dependency
- direct edits to third-party GameData
- a shared contract edit made independently in runtime or UI
- implementation delegation before the execution agent is live-verified as `gpt-5.6-luna` with `max` effort

## Current gate

Documentation and contract planning are complete. A fresh-session probe verified the custom `execution` role as `gpt-5.6-luna` with `max` effort, so implementation is proceeding from the common exchange-contract gate.
