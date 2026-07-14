# DepotLink issue tracker

Last updated: 2026-07-13

This file is the durable source of truth for follow-up work. Update it when an issue is reproduced, implemented, manually validated, deferred, superseded, or rejected.

## Status and priority

- **Open**: confirmed work with no implementation in progress.
- **Investigating**: observation is real, but cause or remedy is not proven.
- **Planned**: scope and acceptance criteria are agreed.
- **Deferred**: intentionally postponed behind higher-value work.
- **Done**: implemented and validated at the stated level.
- **Superseded**: replaced by a later approved design.
- **P0**: risks resource loss, duplication, or unusable core behavior.
- **P1**: important correctness or usability.
- **P2**: balance, polish, or release work.

## Active issues

### DL-009 - Replace warehouse storage with a matched exchange

- Status: Done
- Priority: P0
- Handoff: `docs/execution/09-exchange-contract-gate.md` then `docs/execution/10-exchange-runtime-handoff.md`
- Scope: Remove persistent per-SOI resource balances. Match contemporaneous Import and Export roles many-to-many within one SOI and commit paired vessel mutations atomically.
- Acceptance:
  - DepotLink persists no resource amount.
  - Every exporter decrease equals importer increase.
  - No counterpart means no resource mutation.
  - Both endpoints obey throughput and EC limits.
  - Matching is deterministic, proportional under contention, and isolated per SOI.
  - Legacy non-zero warehouse state cannot be discarded silently.
- Validation: Automated Foundation/Core/Runtime coverage passes in Debug and Release. The user manually validated a same-SOI surface exporter feeding an orbital importer with conservation visible in the log.

### DL-001 - Replace management window with a fixed progressive panel

- Status: Done
- Priority: P1
- Depends on: exchange contract gate from DL-009
- Handoff: `docs/execution/11-fixed-panel-ui-handoff.md`
- Scope: One fixed-width, non-resizable IMGUI panel with in-place Global, Terminal, and Resource Settings pages.
- Acceptance:
  - Global view is a left-aligned terminal tree grouped beneath collapsible SOI rows.
  - Empty SOIs and terminal counts are omitted.
  - Orbit/Surface icons sit left of vessel names; Export/Import/Warning slots align right.
  - Height grows with content and uses one scroll region only beyond 70% screen height.
  - Visible Back and right-click navigate up one level.
  - No Overview/Configure tabs, persistent filters, duplicate hierarchy, nested scrolling, or resize handle remain.
- Validation: The progressive Global/Terminal/Resource Settings panel is deployed and manually accepted as being in good shape. Current telemetry refinements are tracked under DL-012.

### DL-002 - Add one-click resource roles and target settings

- Status: Done
- Priority: P1
- Depends on: DL-001 and exchange contract gate
- Handoff: `docs/execution/11-fixed-panel-ui-handoff.md`
- Scope: A resource has one persistent Import or Export role. Row icons start/switch/clear the role; a conditional gear opens one target percentage slider.
- Acceptance:
  - Import defaults to Fill to 100%; Export defaults to Drain to 0%.
  - Active roles are semantically colored; fulfilled roles are gray.
  - Visible role rows show lowercase running, waiting, standby, or blocked status; ETA occupies its own compact column.
  - Exact quantities and match/block reasons appear in useful tooltips.
  - No free-form resource, mode, units, deadband, Maintain, or priority fields remain.
  - Import/Export use a shared tray glyph with arrow entering/leaving vertically.
- Validation: Role selection, clearing, target/margin settings, status coloring, and exchange behavior have automated coverage and have been exercised manually in the sandbox save.

### DL-003 - Aggregate transfer logging and retain useful precision

- Status: Done
- Priority: P1
- Runtime owner: included in `docs/execution/10-exchange-runtime-handoff.md`
- Evidence: The first successful run emitted 13,002 per-frame messages. Small positive movement appeared as `Moved 0 t`.
- Acceptance:
  - Routine success logging is bounded by interval/state transition.
  - Messages identify body, resource, endpoints, and a non-zero amount.
  - Warnings/failures remain immediate and independently rate-limited.
  - A normal ten-minute transfer does not add thousands of lines.
- Validation: Runtime tests prove bounded aggregation and non-zero precision; the successful exchange was also inspected in the live log.

### DL-012 - Add stable terminal telemetry and vessel navigation

- Status: Done
- Priority: P1
- Scope: Make the terminal page explain current exchange activity without tooltip dependence, keep the view stable while open, refresh loaded-vessel state during time warp, and support Kerbalism-style vessel switching.
- Acceptance:
  - Resource rows show lowercase state plus a separate non-bold ETA.
  - A slowly sampled green `+` or red `-` reports net stock mass change per Kerbin day; no sign is displayed for zero/noise-only change.
  - A yellow `!` identifies other same-SOI terminals with an outstanding offer/request and lists those vessels on hover.
  - Running resources sort first, then resources with market interest; order remains frozen until the panel closes and reopens.
  - Opening/refreshing the panel flushes the runtime before reading its snapshot so loaded-vessel time warp does not leave stale resource values.
  - Double-clicking the terminal header's situation icon asks for confirmation and then uses KSP's scene-appropriate vessel switch path.
  - `partially-matched` is absent from the runtime/API state vocabulary.
- Validation: Focused automated UI/runtime/contract coverage passes. In-game visual placement, time-warp refresh, and vessel switching remain to be exercised after deployment.

### DL-013 - Diagnose and fix reverse loaded/unloaded settlement failures

- Status: Done; validated in game
- Priority: P0
- Evidence:
  - The 2026-07-13 sandbox save persists H2OX Production as `LqdHydrogen / Export / 0% / 5% margin` and Sera MK1 as `LqdHydrogen / Import / 100% / 5% margin`; role-switch defaults were therefore applied correctly.
  - `KSP.log` reports `MutationFailed` repeatedly after that reversal, with no successful reverse-direction exchange.
  - The previous transaction diagnostic collapsed exporter cargo, exporter EC, importer cargo, and importer EC mutations into one reason.
- Resolution:
  - Preserve atomic rollback while publishing a stable failure reason for each mutation stage.
  - Show a vessel-wide red empty-battery indicator when active roles cannot start because that vessel has no usable ElectricCharge.
  - Keep `waiting` as the compact row status and put the exact EC/mutation explanation in tooltips and the bounded runtime log.
  - Cover the reverse unloaded-exporter/loaded-importer direction with a realistic 1000 EC/t cost and an importer limited to 50 EC.
  - Mutation verification compares the amount actually returned by the resource port with the requested transfer using a request-relative tolerance; it no longer rejects a valid small transfer merely because the vessel owns a very large pool.
- Validation:
  - The reverse loaded/unloaded sandbox transfer resumed and continued after deployment; role changes reset to Import 100% or Export 0% with the default margin.
  - Focused commit tests retain conservative rollback and fail-closed coverage for every mutation stage.

### DL-014 - Integrate DepotLink transactions with Kerbalism resource scheduling

- Status: Implemented; positive in-game control validated
- Priority: P1
- Depends on: DL-011
- Evidence:
  - During loaded-vessel time warp, direct DepotLink EC mutation can drain the vessel pool even when Kerbalism-managed reactors should be able to cover the demand.
  - Kerbalism's `ResourceInfo.Sync` documents that external loaded-vessel resource mutations can make its simulation timestep-dependent and incoherent.
  - Purging `ResourceCache` after direct stock mutation repairs the next observation but does not register payload or EC activity under a Kerbalism broker, provide same-step producer headroom, or return per-request fulfillment.
  - The first in-game recipe probe depleted a 70 EC battery and then received about 13.4575 EC/s in the same Kerbalism simulation pass, consistent with the vessel's 13.5 EC/s `_Nukereactor` output minus other demand. This proves the scheduling seam can see reactor production, but the four-capacity stress target made high-warp testing invalid.
  - The rate probe was validated in game at one-times and up to 85,214-times warp. One 25 t/day terminal at 1,000 EC/t requested 1.157407407 EC/s; 24 sampled Kerbalism passes fully satisfied the request, the 70 EC battery remained at 70/70, and `_Nukereactor` power held at 90% without coherency or warp-refusal errors.
  - The production companion now registers automatically, patches only the exact supported Kerbalism 3.32 `VesselResources.Sync`, injects endpoint EC recipes, reports their fulfillment, and leaves payload mutation to DepotLink's after-`FixedUpdate` runtime phase.
  - Offline tests cover deferred planning, partial and zero EC authorization, load reset/no replay, persistent-part relocation, missing/ambiguous identities, multi-resource fairness, rollback fail-closed behavior, backend readiness, zero-cost endpoints, receipt validation, and bounded telemetry. Debug/Release builds and package verification pass.
- Scope: Keep Kerbalism-specific scheduling in the optional companion and the payload transaction engine in DepotLink core. The companion injects bounded endpoint EC demand into Kerbalism's `ResourceRecipe` pass and reports actual fulfillment. Core then re-resolves the current terminal parts, SOI, roles, boundaries, and inventories; commits payload only; and purges both touched Kerbalism caches before the next simulation pass. The direct atomic stock/proto backend remains unchanged when the companion is absent.
- Transaction requirement: Do not independently call `Consume` on one vessel and `Produce` on another and assume success. Kerbalism can clamp each vessel differently. Each endpoint recipe is injected at most once per token; ambiguous attempts are never replayed. Cargo may not duplicate. Bounded EC or cargo loss after an ambiguous authorization, topology change, or failed physical transaction is accepted as the cost of a failed logistics flight; the implementation does not refund EC.
- Design reference: `docs/execution/13-kerbalism-ec-probe.md` records the production companion path. `docs/execution/12-kerbalism-companion-handoff.md` remains background for the core/companion boundary, but its proposed Kerbalism source extension is superseded.
- Acceptance:
  - Payload stock, Kerbalism `ResourceInfo`, the Kerbalism monitor, and the saved loaded/unloaded snapshots agree after every successful transfer and vessel switch.
  - Positive control: a loaded terminal under a time-warp ramp keeps EC stable when Kerbalism generation covers command plus transport demand.
  - Negative control: with reactors/producers off, transfer scales or waits for EC without inventing power or draining cargo asymmetrically.
  - A forced shortfall or endpoint invalidation never duplicates payload; any consumed but unused EC is reported as an accepted loss rather than replayed or refunded.
  - Telemetry attributes EC activity to a `DepotLink` broker and distinguishes requested, fulfilled, committed, ambiguous, and curtailed amounts.
  - Payload mutation happens outside Kerbalism's `Sync` call stack; both touched caches are deliberately rebased afterward, and the next simulation pass reports no unsupported-producer coherency warning or high-warp refusal.

### DL-015 - Reconcile terminal identity across docking and construction

- Status: Planned; policy merge rule still needs a gameplay decision
- Priority: P1
- Evidence:
  - Runtime discovery is rebuilt from authoritative loaded parts or proto snapshots on every flush, and synchronous planning/commit runs on KSP's main thread. Current transfers therefore see either the pre-change or post-change vessel, not a concurrently half-mutated part tree.
  - A terminal handle contains both vessel GUID and terminal-part persistent ID. Docking, undocking, and construction coupling can change the vessel GUID while preserving the terminal part.
  - Sandcastle's construction marker instantiates EL's `ELDisposablePad`; EL couples the built root to the builder vessel, rewires the hierarchy, and destroys the marker. Sandcastle orbital printing similarly couples a new vessel across fixed-update boundaries before later release.
  - When two terminal vessels dock, discovery currently forms one stacked terminal and selects the lowest terminal persistent ID as the policy owner. Other terminal policies remain stored on their parts but are hidden until separation.
- Scope:
  - Use terminal-part persistent ID as the durable locator and treat vessel GUID, SOI, representative terminal, inventory, and policy as revalidated topology state.
  - Multi-tick companion transactions re-resolve endpoints from authoritative vessel state after coupling, undocking, or modification. Continue only when the same route remains valid; otherwise cancel without replay and accept any already-consumed EC loss.
  - Decide whether docking should select one policy owner, merge only identical policies, or require an explicit conflict state. Do not silently combine contradictory import/export roles.
- Acceptance:
  - Ordinary docking, undocking, terminal destruction, Sandcastle construction-marker replacement, and EL/Sandcastle vessel coupling cause no duplicate recipe or cargo commit.
  - If exporter and importer become the same vessel, the pending transaction is cancelled before cargo mutation.
  - A terminal part found on exactly one new vessel can be relocated without a fixed frame delay; missing or ambiguous parts remain safely pending/cancelled rather than guessed.
  - The chosen policy-merge behavior is visible and deterministic, and undocking restores each physical terminal's persisted policy without data corruption.

### DL-016 - Consolidate status interpretation and settings geometry

- Status: Done
- Priority: P1
- Scope: Remove duplicated exchange-state vocabulary across API validation, runtime snapshots, and UI presentation; make the resource settings rows consume one shared fixed-column geometry.
- Acceptance:
  - One public API helper owns every exchange-state code and the semantic categories consumed by runtime and UI layers.
  - Snapshot validation remains exact while presentation category checks remain case-insensitive.
  - Target and margin rows share the same leading, label, value, and slider columns at every supported UI scale.
  - Focused contract/UI tests plus Debug and Release verification pass.

### DL-005 - Balance the production terminal

- Status: Verified in game
- Priority: P2
- Accepted baseline: 5 t dry mass, 50,000 Funds, 25 t/Kerbin-day, and 1,000 EC/t.
- Scaling rule: all installed terminal parts on one vessel form one logical terminal; rated throughput is their arithmetic sum while EC remains charged per actual tonne moved.
- Runtime evidence: Sera MK2 with two installed terminals appeared as one logical terminal and received a combined 50 t/day of LqdHydrogen from Sera MK1 and H2OX Production.
- Constraint: The terminal must remain infrastructure for stations/outposts, not an automatic lander part.

### DL-006 - Decide final part art and integration

- Status: Planned
- Priority: P2
- Depends on: DL-005
- Scope: Decide whether to retain the prototype stock model or create bespoke redistributable model/texture assets.

### DL-007 - Integrate and prepare the first release candidate

- Status: Planned
- Priority: P2
- Depends on: DL-009, DL-001, DL-002, DL-003, and explicit decisions on deferred work
- Acceptance:
  - Debug/Release tests and package verification pass.
  - Deployed DLL matches the reviewed staged DLL.
  - Compatibility, save break, and optional Kerbalism behavior are documented.
  - No P0 issue remains open.

### DL-008 - Hide runtime-ineligible controller resources

- Status: Done
- Priority: P2
- Scope: Filter terminal resource snapshots marked `Eligible == false` from the management list and policy actions. The runtime continues to reject/ignore them; no policy or save data is deleted.
- Validation: Automated UI coverage passed in Debug and Release verification; in-game validation confirmed hidden controller resources no longer create resource rows or warning triangles.
- Acceptance:
  - Runtime-ineligible resources do not appear, accept roles, contribute warning aggregation, or generate warning triangles.
  - Eligible user-facing resources remain visible, including inactive rows that can accept a role.
  - Loaded/unloaded discovery uses the same runtime eligibility result.

### DL-011 - Split Kerbalism support into a companion mod

- Status: Done
- Priority: P1
- Scope: Move all Kerbalism-specific transaction and resource-cache integration out of the core DepotLink assembly and package it as a separate companion mod that depends on both DepotLink and Kerbalism.
- Design reference: `docs/execution/12-kerbalism-companion-handoff.md`.
- Validation: `DepotLinkKerbalism` builds and packages independently, registers against the supported Kerbalism build, and passed the loaded-vessel rate probe from one-times through 85,214-times warp without draining the battery or triggering coherency/warp refusal.
- Acceptance:
  - Core DepotLink exposes generic transaction-reservation and cache-invalidation boundaries and contains no Kerbalism reflection or type binding.
  - The companion package declares both DepotLink and Kerbalism as dependencies and supplies the loaded/unloaded Kerbalism transaction adapter, with cache invalidation retained only as an explicit recovery/fallback operation.
  - DepotLink remains fully functional without Kerbalism installed.
  - Loaded `Vessel` and unloaded `ProtoVessel` transaction scheduling, fulfillment, rollback/refund, and recovery purge behavior are covered by focused integration tests.
  - Packaging and compatibility documentation clearly identify the companion mod as optional.

## Prioritized remaining backlog

1. **DL-015 - docking/construction reconciliation:** choose the stacked-policy merge rule, then complete docking, undocking, and construction acceptance tests.
2. **DL-006 - final part art:** choose or create the production asset now that mass, cost, and linear throughput scaling are settled.
3. **DL-007 - release candidate:** decide license/release metadata, run the negative Kerbalism control and full manual regression matrix, then package the first public candidate.

## Superseded issues and behavior

### DL-004 - Warehouse automation re-enable observation

- Status: Superseded
- The warehouse log could not distinguish exporter resume from an importer exhausting a small stored balance.
- The exchange redesign removes stored balance and adds explicit offering/requesting/unfulfilled states plus bounded endpoint-aware logs.
- Re-enable behavior remains a required runtime acceptance test under DL-009.

The following warehouse concepts are superseded:

- corporate broker inventory and broker balance page
- ExportSurplus/ImportTarget/Maintain mode set
- unit thresholds, deadband, and priority
- three-column simultaneous SOI/asset/resource layout

## Validation ledger

These behaviors passed manually on the warehouse prototype on 2026-07-12. They are regression evidence, not proof of the new exchange implementation; affected cases must be rerun after DL-009.

| ID | Warehouse prototype behavior | Result | Exchange impact |
|---|---|---|---|
| V-001 | Same-Dipuc orbital export plus surface import | Passed with conservation evidence | Must rerun as direct paired exchange |
| V-002 | Rules persist through save/load | Passed | Must rerun with version-2 roles |
| V-003 | Reverse loaded/unloaded vessel roles | Passed | Adapter evidence remains useful; paired combinations must rerun |
| V-004 | Throughput scales with elapsed UT/time warp | Passed | Must prove both endpoints consume budget |
| V-005 | Balances isolated per SOI | Passed | Replace with no-cross-SOI matching test |
| V-006 | Maintain mode and deadband | Passed | Superseded by one-role target model |
| V-007 | LiquidFuel/Oxidizer/MonoPropellant definitions eligible | Passed | Remains valid unless discovery changes |

## Fixed prototype defects to preserve

- Correct KSP resource-definition enumeration.
- Exact internal resource-name validation.
- PRELAUNCH grouping under Surface while remaining ineligible.
- KSP localization gender-marker removal.
- PAW automation feedback and dynamic label.
- Loaded/unloaded resource-port adapters and Kerbalism cache invalidation.

## Accepted design decisions

- DepotLink is an exchange and owns no inventory.
- A match requires Import and Export roles in the same SOI.
- Each terminal/resource has at most one role and one percentage target.
- Default Import is 100%; default Export is 0%.
- No priorities until gameplay proves proportional fairness insufficient.
- Transfers retain throughput limits but no commissioning delay or first-flight proof.
- No routes, queues, accumulated throughput, or hard Kerbalism dependency.
- Throughput is a continuous rate: each flush grants `throughput t/day × elapsed UT / 21,600`. There is no rolling quota, stored credit, or burst bucket.
