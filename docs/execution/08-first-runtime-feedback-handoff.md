# First runtime feedback: functionality-first handoff

> Historical warehouse-prototype evidence. Keep it for regression context; do not use it as the current gameplay or UI contract. See `09-exchange-contract-gate.md` through `11-fixed-panel-ui-handoff.md`.

## Objective

Produce one evidence-backed successful DepotLink transfer between an orbital exporter and a landed surface importer in the same Dipuc SOI. Repair only the functional and minimum-clarity defects that block that test. Defer the larger Kerbalism-inspired UI redesign until conservation, persistence, time-based throughput, and loaded/unloaded operation are proven in game.

This handoff starts from source commit `7d37eb3` on `integration/runtime` and the reviewed package DLL SHA-256 `4ECE68276CD27111A1306B8C305165588E98B534BF1AA5BFEDD151DFF7BC0DE1`.

## Scope boundary

### In this iteration

- Diagnose and repair runtime resource-definition discovery.
- Prevent policies from storing arbitrary display text or nonexistent resources.
- Make a minimal vessel-resource selector that preserves internal KSP resource keys.
- Make automation toggle commands observable and verifiable.
- Classify `PRELAUNCH` as a surface location in the UI while keeping it functionally ineligible.
- Show the exact blocking reason needed to run the functional test.
- Prove a same-SOI export/import cycle from fresh save and log evidence.

### Deferred UI redesign

- Kerbalism-inspired three-pane hierarchy: `SOI | Vessel | Resource details/actions`.
- Compact icon/status language with hover help instead of long prose.
- Per-resource progress bars and inline Export, Import, Maintain, and Edit actions.
- Removal of nested scroll regions and a single owned scroll area per pane.
- Filter redesign, responsive widths, persisted geometry, and general visual polish.

Do not mix this redesign into the functional repair. Record screenshots and usability observations for the later UI pass.

## Current live evidence

KSP was still running during diagnosis, so no source, GameData, or save mutation was performed.

The requested `saves/DepotLinkTest/quicksave.sfs` did not exist at the time of inspection. The available evidence was the fresh `saves/DepotLinkTest/persistent.sfs`, last written at approximately 00:27, plus the live `KSP.log` and screenshot.

### Save state

- `DepotLinkScenario` exists at schema version 1 with `lastProcessedUT`, but has no stored broker resource balances. No transfer reached the broker.
- Orbital vessel `depot`:
  - Situation: `ORBITING` around Dipuc after the cheat.
  - Terminal automation: enabled.
  - Saved policy resource: `Liquid Fuel`.
  - Saved policy: `ExportSurplus`, units target 180.
  - Actual KSP resource key in its tanks: `LiquidFuel`.
- Surface vessel `Surface`:
  - Situation: `PRELAUNCH`, although `landed = True`.
  - Terminal automation: enabled.
  - Saved policy resource: `Liquid Fuel`.
  - Saved policy: `ImportTarget`, units target 100.
  - Actual KSP resource key in its tanks: `LiquidFuel`.
- The surface vessel has capacity for `LiquidFuel` and `Oxidizer`; the test screenshot also shows `MonoPropellant` and `ElectricCharge`.

### Log state

- DepotLink loads and binds the Kerbalism cache adapter as `ready`.
- An early `body-disabled` warning belongs to the vessel before it was cheated away from the configured homeworld. It is not evidence that Dipuc is cached or disabled.
- After the cheat, the UI identifies Dipuc and the orbital terminal is `Ready`; loaded discovery reads `vessel.mainBody` on each flush.
- The current surface warning is `Surface paused: invalid-situation`, matching `PRELAUNCH` eligibility.
- There is no DepotLink exception or rollback failure in the inspected log.

### Final installed resource definitions

`ModuleManager.ConfigCache` shows:

- `LiquidFuel`: density 0.005, `transfer = PUMP`.
- `Oxidizer`: density 0.005, `transfer = PUMP`.
- `MonoPropellant`: density 0.004, `transfer = PUMP`.
- `ElectricCharge`: density 0 and intentionally not brokerable.

The screenshot nevertheless marks all four resources as unsupported. LiquidFuel, Oxidizer, and MonoPropellant should not share that result. This is a runtime definition/discovery defect, not an intended resource blacklist.

## Confirmed source defects

### 1. Policies accept arbitrary resource text

Relevant files:

- `src/DepotLink/Domain/TerminalPolicy.cs`
- `src/DepotLink/Runtime/DepotLinkRuntimeService.cs`
- `src/DepotLink/Modules/ModuleDepotLinkTerminal.cs`
- `src/DepotLink/UI/PolicyDraft.cs`
- `src/DepotLink/UI/DepotLinkManagementWindow.cs`

Policy validation currently proves only that the resource string is nonempty. The UI text field writes the localized display label `Liquid Fuel`, while transaction lookup is ordinal against internal key `LiquidFuel`. The command reports success because semantic resource validation occurs only later in the planner, where the policy is curtailed as `invalid-resource`.

### 2. Runtime resource views mark valid stock resources unsupported

Relevant files:

- `src/DepotLink/Runtime/KspTerminalDiscovery.cs`
- `src/DepotLink/Resources/ResourceModels.cs`
- `src/DepotLink/Transactions/EligibilityEvaluator.cs`

`KspTerminalDiscovery` snapshots `PartResourceLibrary` definitions in its constructor and collapses all failures into the resource status `unsupported`. The screenshot proves that the resulting lookup or eligibility state is wrong for all tested resources, while the final installed definitions are valid.

The exact failure mode is not yet proven. It may be an empty/stale definition snapshot or an incorrect interpretation of the runtime definition. Instrument it before changing the eligibility rule.

### 3. `PRELAUNCH` is grouped as “Other terminals”

Relevant file:

- `src/DepotLink/Runtime/KspTerminalDiscovery.cs`

`Location()` maps only `LANDED` and `SPLASHED` to `Surface`. Keep `PRELAUNCH` ineligible according to the approved design, but map it to the surface UI group so location and operational eligibility are not conflated.

The first functional test must use `LANDED` or `SPLASHED`, not `PRELAUNCH`.

### 4. Automation toggle lacks an observable result

Relevant files:

- `src/DepotLink/Modules/ModuleDepotLinkTerminal.cs`
- `src/DepotLink/UI/DepotLinkManagementWindow.cs`
- `src/DepotLink/UI/DepotLinkUiController.cs`

The PAW event discards `ValidationResult`, has a static label, and provides no success/failure feedback. The management window queues the command and refreshes, but its behavior needs an actual loaded-vessel regression test because the player observed a no-op.

The inspected save proves both terminals ended enabled. It does not prove that the specific attempted toggle succeeded.

### 5. Current UI structure obscures hierarchy

Relevant file:

- `src/DepotLink/UI/DepotLinkManagementWindow.cs`

Confirmed from screenshot and source:

- All filters share one unconstrained horizontal row and their labels collapse.
- The SOI sidebar has a fixed narrow width.
- Kcalbeloh body display `Dipuc^N` is rendered as `DipucÂN`; use KSP's localized gender-marker removal path rather than formatting the resolved display text again.
- Terminal list, configuration detail, and outer content use nested scroll views.
- Long prose rows have no stable visual hierarchy.

Only the minimum clarity changes needed for functional testing belong in this iteration.

## Execution plan

### Step 0: preserve the runtime evidence

1. Wait for KSP to exit cleanly.
2. Confirm `KSP_x64` is not running.
3. Copy, do not edit, the following evidence to a disposable location outside GameData or record hashes/timestamps:
   - `KSP.log`
   - `saves/DepotLinkTest/persistent.sfs`
   - `saves/DepotLinkTest/quicksave.sfs` if the player creates it before exit
4. Record the installed DepotLink DLL SHA-256.
5. Confirm the source integration worktree and GameData tracked worktree are clean.

Verification: the captured save contains the two terminal policies above and the captured log contains the adapter-ready and invalid-situation lines.

Stop if the save differs materially from this handoff. Re-extract terminal, policy, situation, tank, and broker state before coding.

### Step 1: reproduce semantic resource failure in tests

1. Add a runtime-service test in `tests/DepotLink.Runtime.Tests/Program.cs`:
   - Terminal has a `LiquidFuel` resource view and definition.
   - Submit policy resource `Liquid Fuel`.
   - Expect command failure and zero policy writes.
2. Add the positive case:
   - Submit exact internal key `LiquidFuel`.
   - Expect one policy write.
3. Add a nonexistent resource case and expect failure.
4. Add an existing but ineligible resource case, such as `ElectricCharge`, and expect failure.

Verification: new tests fail against `7d37eb3` for the intended reason before implementation.

Do not rely on UI-only validation. Runtime service validation is the authoritative boundary for PAW, future UI, and stale snapshots.

### Step 2: expose precise resource eligibility reasons

1. Split the current generic `unsupported` result into enough internal reasons to diagnose:
   - definition missing
   - invalid or zero density
   - stock transfer disabled
   - DepotLink blacklist
   - no accessible capacity or locked storage
2. Keep the public UI mapping compact; detailed phrasing may remain deferred.
3. Add focused pure tests for each reason.
4. Preserve `ElectricCharge` as a power input and nonbrokerable resource.

Verification: LiquidFuel, Oxidizer, and MonoPropellant test definitions are eligible; ElectricCharge and a locked-only tank are not.

### Step 3: diagnose and repair KSP resource-definition discovery

1. Add one bounded startup diagnostic to `KspTerminalDiscovery` that reports:
   - total discovered resource definitions
   - internal name, density, transfer mode, blacklist state, and final eligibility for LiquidFuel, Oxidizer, and MonoPropellant
2. Do not log per fixed update.
3. Prove whether the constructor sees an empty/partial library or whether definition fields are misread.
4. Apply the smallest fix supported by that evidence:
   - If initialization is early, load lazily once the library is ready and retain the valid snapshot.
   - If the runtime API field is misinterpreted, correct that mapping without weakening other eligibility rules.
5. Do not simply remove the positive-density, physical-resource, transferability, or blacklist gates.
6. Add a testable definition-building seam so the behavior is covered without requiring a running KSP process.

Verification:

- Debug and Release tests pass.
- A diagnostic build in KSP reports valid definitions for the three stock propellants.
- The terminal resource rows show LiquidFuel, Oxidizer, and MonoPropellant eligible when their tanks have accessible capacity.

Stop if the runtime library contradicts `ModuleManager.ConfigCache`. Preserve the diagnostic output and investigate the mod that mutates the runtime definitions before changing policy.

### Step 4: enforce semantic policy validation

1. In `DepotLinkRuntimeService.SetPolicy`, flush first as required by the existing no-retroactive-policy contract.
2. Resolve the target terminal from the refreshed discovery state.
3. Validate `PolicyUpdate.ResourceName` against:
   - exact internal resource name
   - resource present with accessible capacity on that terminal
   - current broker eligibility definition
4. Return stable errors such as `resource-not-on-terminal` and `resource-not-brokerable`.
5. Perform zero policy writes on failure.
6. Apply the same exact-key behavior to removal.
7. Keep existing invalid saved policies visible and removable; do not silently localize or guess arbitrary aliases.

Verification: runtime tests prove nonexistent, display-name, blacklisted, and no-capacity resources cannot be persisted.

### Step 5: replace free typing with a minimal resource selector

This is a correctness control, not the deferred visual redesign.

1. Reuse `TerminalSnapshot.Resources`; it already carries the internal resource name, display text, capacities, eligibility, and status.
2. Store the internal key in `PolicyDraft.ResourceName`.
3. Present only resources on the selected vessel.
4. Make ineligible resources visible but disabled with their reason, so the player can understand why ElectricCharge is excluded.
5. Selecting a resource must populate the internal key even when the displayed name is localized as `Liquid Fuel`.
6. Remove the editable resource-name text field from new-rule creation.
7. Existing invalid rules should show an invalid marker and a Remove action.

Verification:

- Selecting displayed `Liquid Fuel` sends `LiquidFuel` to the fake and real services.
- Selecting another terminal resets the selector.
- No arbitrary text path remains in the management window.

### Step 6: repair minimum functional status and grouping

1. Change `Location(PRELAUNCH)` to `TerminalLocationKind.Surface`.
2. Keep `EligibilityEvaluator` unchanged: PRELAUNCH remains `invalid-situation`.
3. Render the compact block reason near the terminal name or resource actions.
4. Fix body display through KSP's gender-removal/localization helper so `Dipuc^N` displays as `Dipuc`.
5. Give each top filter a deliberate width or temporarily move filters to a second row so labels remain readable.
6. Do not restructure the entire window yet.

Verification:

- PRELAUNCH appears under Surface terminals and says it is ineligible.
- LANDED appears under Surface terminals and can become Ready.
- Dipuc has no `^N`/`ÂN` suffix.
- Filter labels remain readable at the default window width.

### Step 7: make automation toggles observable

1. Add loaded and unloaded runtime tests for enable and disable commands.
2. Confirm the command:
   - flushes elapsed time under the old state
   - writes once
   - refreshes the snapshot
   - returns the new state
3. In the PAW, use state-specific labels such as Enable/Disable automation.
4. Surface failure codes with a short screen message or PAW-visible result.
5. In the management window, keep the command result visible after refresh and ensure a single click cannot be overwritten silently.
6. Add logging only for failures, not every successful toggle.

Verification: clicking either toggle changes the saved `automationEnabled` value and the visible label/state immediately.

### Step 8: automated and static verification

1. Run Debug build and all foundation, core, runtime, and UI tests.
2. Run Release build and the same suites.
3. Run content/package allowlist checks.
4. Run `git diff --check` and inspect the focused diff.
5. Confirm package still contains exactly the intended seven files unless the plan deliberately adds localization entries only.
6. Inspect Release assembly references; retain no hard Kerbalism dependency.
7. Record the new DLL SHA-256.

Stop before deployment if any existing conservation, rollback, invalid-UT, campaign-latch, or cache-invalidation test regresses.

### Step 9: deploy only after KSP is stopped

1. Confirm `KSP_x64` is not running.
2. Confirm GameData has no unrelated changes.
3. Deploy the reviewed Release package from the integration worktree.
4. Compare every live DepotLink file byte-for-byte with the package.
5. Do not edit the test save.

Verification: seven expected live files match the package and GameData's tracked status remains unchanged.

### Step 10: first successful Dipuc functional test

Prepare a backup of `DepotLinkTest` before loading it.

1. Start KSP and load `DepotLinkTest`.
2. Remove the two invalid `Liquid Fuel` rules through the UI.
3. Ensure the orbital vessel is in stable `ORBITING` state around Dipuc.
4. Ensure the surface vessel is genuinely `LANDED`, not `PRELAUNCH`. Moving/settling it off the launchpad or using a controlled cheat is acceptable for this disposable test save.
5. Confirm both terminals show:
   - body Dipuc
   - eligible/Ready state
   - automation enabled
   - LiquidFuel eligible
6. On the orbital vessel, select displayed Liquid Fuel and create `ExportSurplus`, units target 180.
7. On the surface vessel, select displayed Liquid Fuel and create `ImportTarget`, units target 100.
8. Record before values:
   - orbital LiquidFuel
   - surface LiquidFuel
   - both vessels' ElectricCharge
   - Dipuc broker LiquidFuel
   - universal time
9. Run at 1x for at least 60 seconds.
10. Record the same values again.
11. Repeat with both vessels unloaded from Tracking Station or Space Center at moderate warp.
12. Save, quicksave, quickload, change scenes, and confirm rules and broker balance persist.
13. Exit KSP cleanly.

Expected 1x order of magnitude with the current 25 t/day terminal and LiquidFuel density 0.005 t/unit:

- Maximum per terminal is about 0.2315 LiquidFuel units per second before supply, capacity, and EC constraints.
- Sixty seconds permits at most about 13.89 units per terminal.
- EC usage is based on actual moved mass at the configured 1000 EC/t.

Do not treat these estimates as evidence. Compare actual deltas against elapsed UT and transaction telemetry.

### Step 11: post-run evidence audit

1. Filter the fresh `KSP.log` for:
   - `[DepotLink]`
   - exceptions
   - invalid resource or policy
   - rollback/cache failures
   - body/situation blocks
2. Extract the two vessels and `DepotLinkScenario` from `quicksave.sfs` or `persistent.sfs`.
3. Prove conservation:
   - exporter decrease equals broker increase for its transfer
   - broker decrease equals importer increase for its transfer
   - broker never goes negative
   - vessel tanks remain within `[0, maxAmount]`
4. Prove tonnes moved per terminal do not exceed elapsed throughput.
5. Prove EC decrease corresponds to actual cargo mass moved.
6. Focus each vessel and confirm Kerbalism and stock resource displays agree with saved physical amounts.

Stop and do not merge if there is duplication, loss, stale cache state, retroactive throughput, a negative broker, an overfull tank, or a fail-closed runtime status.

### Step 12: commit and integration boundary

Use narrow commits in this order when practical:

1. Runtime resource-definition diagnosis/fix and semantic policy validation.
2. Minimum resource selector, status clarity, PRELAUNCH grouping, and automation feedback.
3. Any test-only or localization follow-up that cannot cleanly belong to the first two commits.

After live evidence is clean:

1. Commit any evidence/checklist documentation separately.
2. Merge the validated integration history into local `main`, which must remain the aggregate view of DepotLink work.
3. Do not publish or create an upstream review branch until the runtime evidence and focused diff have been reviewed.

## Functional acceptance criteria

The first iteration is complete only when all are true:

- LiquidFuel, Oxidizer, and MonoPropellant are correctly recognized as brokerable when accessible.
- ElectricCharge remains nonbrokerable and powers cargo movement.
- The UI cannot create a policy for nonexistent text or a localized display label.
- `PRELAUNCH` is shown as surface but remains explicitly ineligible.
- A genuinely landed Dipuc terminal and stable-orbit Dipuc terminal both become Ready.
- Orbital export and surface import produce measurable, conserved LiquidFuel movement.
- Throughput and EC limits match elapsed-time calculations.
- Automation enable/disable is visible, persisted, and reports failures.
- Loaded/unloaded, scene-change, save, and quickload checks pass.
- Fresh log and save evidence show no DepotLink exception, rollback failure, duplication, or loss.

## Deferred UI direction to preserve

The later UI pass should begin from the player's preferred Kerbalism-style hierarchy:

```text
+----------------+----------------------+-------------------------------------------+
| SOI            | Vessels              | Selected vessel resources                 |
| Dipuc          | depot       Ready    | Liquid Fuel  [######..] 540 / 900        |
| Suluco         | Surface     Blocked  | [Export] [Import] [Maintain] [Edit rule]  |
| ...            | ...                  | Oxidizer    [########] 1060 / 1060        |
|                |                      | status icons with hover explanations      |
+----------------+----------------------+-------------------------------------------+
```

Design constraints for that pass:

- One scroll owner per pane; no nested scrolling.
- Stable columns and strong selection highlighting.
- Compact primary state; detailed explanations in hover help or an expandable diagnostic area.
- Resource rows are the primary interaction surface.
- Internal resource keys never require player typing.
- Blocked summary must identify which vessel/rule is blocked without making the whole depot appear broken.

## Handoff stop conditions

Return for design or evidence review instead of guessing if:

- The runtime resource library reports the stock propellants as nontransferable despite the final cache.
- Fixing resource discovery requires removing physical-resource eligibility safeguards globally.
- PRELAUNCH eligibility, rather than only its UI grouping, must change.
- A display name maps ambiguously to multiple internal resources.
- The transaction test shows any conservation or ordering failure.
- Kerbalism cache state disagrees with physical tank/save state.
- The functional repair grows into the deferred full UI rewrite.
