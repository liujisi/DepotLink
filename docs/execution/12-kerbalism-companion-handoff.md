# DepotLink Kerbalism companion handoff

## Outcome

Implement Kerbalism support as a separate `DepotLinkKerbalism` package that depends on both DepotLink and Kerbalism. Core DepotLink remains usable without Kerbalism and keeps its direct loaded/unloaded resource-port settlement backend. When the companion is present, it owns settlement so transport ElectricCharge participates in Kerbalism production and payload mutations remain atomic and cache-coherent.

This document replaces the old cache-purge-only integration as the production design. Cache purge is retained only as an explicit recovery action after a failed reconciliation.

## Source evidence and constraints

The plan is based on the Kerbalism source checkout used during implementation:

- `ResourceCache.Consume` and `ResourceCache.Produce` enqueue deferred quantities but return no fulfilled amount.
- `ResourceInfo.Sync` later clamps the aggregate deferred delta to physical amount/capacity. Independent calls on two vessels therefore cannot prove equal endpoint fulfillment.
- `ResourceInfo.Sync` treats an unacknowledged physical change as an unsupported producer/consumer. On loaded vessels this can make simulation timestep-dependent and can stop high warp for unsupported production.
- `VesselResources.Sync` runs recipes, builds loaded/unloaded tank sync sets, resolves special consumers, and only then applies each `ResourceInfo` delta.
- `LoadedCommandResource.PrepareStep` / `ResolveStep` is the local proof that provisional demand before recipe resolution lets same-step producers use newly created headroom and yields an actual fulfilled quantity.
- Kerbalism processes every loaded vessel each physics tick but normally rotates through at most one unloaded vessel per tick. A cross-vessel integration must therefore tolerate endpoint fulfillment arriving on different ticks.
- DepotLink currently runs after `WaitForFixedUpdate`, commits directly through `IVesselResourcePort`, and then reflectively purges Kerbalism caches. That is sufficient as a recovery fallback, not as coherent Kerbalism scheduling.

## Frozen gameplay behavior

- Kerbalism does not change DepotLink matching, SOI rules, target thresholds, fairness, or throughput.
- No cargo is removed from the exporter until both endpoints have enough fulfilled transport EC and the payload commit can succeed.
- Short-lived EC reservations may wait across Kerbalism vessel simulation turns. Cargo itself is never persisted in transit or held by a broker.
- Throughput from a submitted interval is not banked. If a reservation expires or is refunded, that interval's unused capacity is lost as under the stock backend.
- A partially fulfilled EC request reduces the cargo amount; it does not create a `partially matched` gameplay state. The compact state remains `waiting` or `running`, with detailed requested/fulfilled/refunded telemetry.
- DepotLink's current 1,000 EC/t charge remains unchanged.

## Required package boundary

### DepotLink core

Core owns planning, policy persistence, throughput/fairness, the default direct committer, UI snapshots, and generic settlement contracts. It must not reference Kerbalism types, assembly names, reflection bindings, brokers, or cache methods.

Add a generic settlement backend contract with these responsibilities:

- expose planning capability: immediate stored-EC settlement or deferred EC fulfillment;
- accept immutable planned matches with stable transaction IDs;
- advance pending work and return newly committed, curtailed, refunded, or failed results;
- cancel/refund all pending work on game change, scene teardown, save incompatibility, or backend failure;
- expose bounded backend health and pending-stage telemetry to the existing runtime snapshot.

The existing direct `ExchangeCommitter` becomes the synchronous default backend. Its behavior and tests must remain unchanged when no companion is registered.

Use a single-registration factory/registry rather than reflection. The companion registers one backend factory during startup; duplicate non-default registration fails closed. Resolve the factory per game/session so no pending state crosses campaigns.

Planning must not cap a Kerbalism-backed match solely by currently stored EC. Add a generic planning option/capability for deferred EC fulfillment. Stock planning retains the current `stored EC / EC-per-tonne` ceiling; the Kerbalism backend requests EC for the throughput/payload-limited candidate and applies the actual fulfillment later.

### Kerbalism source seam

Add a small generic external-resource participant API to Kerbalism. It must not reference DepotLink.

The seam has two operations:

1. **Deferred consumption request**
   - A registered participant submits a stable request token, resource name, amount, and `ResourceBroker` for a vessel.
   - Kerbalism prepares it before recipe resolution, using the same safe ordering shape as `LoadedCommandResource`.
   - Producers are rerun against the provisional headroom.
   - Kerbalism consumes only the obtained amount and reports requested and fulfilled quantities to the participant.
   - Requests work for loaded vessels and for an unloaded vessel when its normal background turn occurs.

2. **Acknowledge an external atomic mutation**
   - After the companion mutates physical loaded/proto tanks through DepotLink checkpoints, it reports vessel, resource, signed observed delta, and broker.
   - Kerbalism re-reads the physical amount, updates `ResourceInfo.Amount`, `Capacity`, and `Level`, and records the signed broker contribution without classifying it as unsupported activity on the next sync.
   - The acknowledgement validates that the observed physical delta matches the reported delta within the same relative tolerance used by DepotLink.
   - A failed acknowledgement is recoverable only by rolling the physical checkpoint back and acknowledging the rollback. `ResourceCache.Purge` is the final fail-closed recovery if reconciliation itself cannot complete.

Prefer an explicit public API over Harmony patches into private fields. The companion may reference Kerbalism directly because it is a hard dependency of that separate package.

### DepotLinkKerbalism companion

Create a separate sibling source/package root for `DepotLinkKerbalism`, with:

- `DepotLinkKerbalism.dll` targeting .NET Framework 4.8.1;
- non-copying references to KSP, `DepotLink.dll`, and `Kerbalism.dll`;
- KSP assembly dependency metadata for DepotLink and Kerbalism;
- `GameData/DepotLinkKerbalism/Plugins/DepotLinkKerbalism.dll`;
- no copied Kerbalism or DepotLink binaries;
- a dedicated test assembly with fake DepotLink and fake Kerbalism scheduling ports.

The companion owns the pending reservation state, Kerbalism broker registration, payload commit/refund sequence, compatibility checks, and companion telemetry.

## Transaction state machine

Use one stable transaction ID per planned exporter/importer/resource match. A request is immutable after submission.

1. **Planned**
   - Core supplies payload units, density, both terminal handles, throughput budget, and EC-per-tonne costs.
   - Companion revalidates endpoint identity and creates no physical mutation.

2. **EC requested**
   - Submit one Kerbalism consumption request to each endpoint for `planned tonnes * endpoint EC/t` under the DepotLink broker.
   - If EC/t is zero, that endpoint is immediately fulfilled.
   - Deduplicate by transaction ID plus endpoint; repeated runtime flushes must not submit the same demand twice.

3. **EC resolving**
   - Each endpoint reports actual fulfilled EC during its next Kerbalism simulation turn.
   - Loaded and unloaded endpoints may report on different physics ticks.
   - Until both reports exist, UI state is `waiting` with an exact reason such as `waiting for exporter power` or `waiting for importer simulation`.

4. **Cargo amount resolved**
   - Convert each EC fulfillment back to a supported cargo mass.
   - Take the minimum of planned mass, exporter EC-supported mass, importer EC-supported mass, current exporter surplus, current importer room/target demand, and remaining transaction limits.
   - Zero common mass cancels the transaction and refunds both EC fulfillments.

5. **Atomic payload commit**
   - Capture exporter and importer payload checkpoints through their existing `IVesselResourcePort`s.
   - Remove payload from exporter and add the observed removable amount to importer.
   - Apply DepotLink's existing request-relative mutation check, accepting ordinary KSP floating-point loss.
   - Acknowledge both signed payload deltas to Kerbalism under the DepotLink broker before releasing checkpoints.
   - If either physical mutation or either acknowledgement fails, roll back both payload checkpoints, acknowledge the rollback, refund all fulfilled EC, and publish a stable failure stage.

6. **EC refund**
   - Refund fulfillment above the EC cost of the actual committed cargo through Kerbalism under the same broker with a positive signed amount.
   - Capacity-clamped refund is acceptable only when the vessel is already full; record `refunded` and `refund-dumped` separately so the reason is observable.

7. **Completed**
   - Return actual cargo units/tonnes and actual net EC cost to core.
   - Core updates activity, ETA, fairness accounting, logs, and snapshots only from committed cargo.

8. **Expired/cancelled**
   - Pending requests have a bounded universal-time and real-time lifetime.
   - Scene teardown, vessel destruction, changed vessel identity, changed policy, or timeout cancels and refunds before discarding state.
   - Persist unresolved fulfilled EC reservations in a companion `ScenarioModule`; on load, revalidate and either continue or refund. Never guess a cargo commit from incomplete state.

## Atomicity and failure rules

- KSP and Kerbalism execute this on the Unity main thread; no lock-based concurrency layer is required.
- Atomicity is logical: validate all four effects, checkpoint both payload endpoints, commit payload, reconcile both caches, or restore both checkpoints.
- EC is reserved before payload and may be resolved on different ticks, but every non-committed amount has an explicit refund path.
- Never call Kerbalism `Consume` on the exporter and `Produce` on the importer as proof of a payload transfer. Those calls are independently clamped.
- Never publish committed cargo from requested quantities. Use observed payload mutation and fulfilled EC only.
- Any rollback failure, duplicate transaction ID with different content, incompatible Kerbalism seam version, or failed cache acknowledgement latches the companion backend read-only for the session.
- A session latch stops new reservations, attempts refunds for existing reservations, and presents one bounded diagnostic rather than repeating mutations.

## Telemetry

Companion transaction records expose:

- transaction ID, body, resource, endpoint handles;
- planned cargo and EC;
- exporter/importer EC requested, fulfilled, and refunded;
- cargo committed;
- current stage and stable wait/failure code;
- creation, last-progress, and expiry UT.

Use `ResourceBroker.GetOrCreate("DepotLink", BrokerCategory.VesselSystem, "DepotLink")`. Kerbalism supply telemetry receives payload and EC signed activity through that broker. DepotLink logs distinguish `requested`, `fulfilled`, `committed`, `refunded`, `refund-dumped`, `curtailed`, and the exact failed stage.

The normal path must generate no unsupported-producer coherency warning and must not call `ResourceCache.Purge`.

## Dependency-ordered implementation

### Gate 0 - freeze contracts and test doubles (common dependency)

1. Write immutable backend, pending-transaction, and telemetry DTOs in DepotLink core.
2. Write the generic Kerbalism external-consumption and mutation-acknowledgement API contract.
3. Build fake schedulers that can independently delay exporter and importer fulfillment.
4. Freeze transaction IDs, idempotency rules, timeout behavior, and stable status codes.

Stop here for review before production mutation code. This gate is the common dependency for all later work.

### Lane A - DepotLink core backend boundary

May proceed after Gate 0 and in parallel with Lane B.

1. Wrap the current `ExchangeCommitter` as the default synchronous backend.
2. Inject the selected backend into `DepotLinkRuntimeService`.
3. Add deferred-EC planning capability without changing default stock planning.
4. Project pending/completed backend results into existing snapshots and diagnostics.
5. Remove `KerbalismResourceCacheAdapter` and all Kerbalism reflection from core only after the companion path passes integration tests.

Owned areas: DepotLink API/contracts, transaction composition, runtime service/composition, core/runtime tests. Do not touch Kerbalism or companion files.

### Lane B - Kerbalism generic seam

May proceed after Gate 0 and in parallel with Lane A.

1. Generalize the reservation mechanics proven by `LoadedCommandResource` without changing ModuleCommand behavior.
2. Add external request registration, idempotent token handling, and fulfillment callbacks around `VesselResources.Sync`.
3. Add mutation acknowledgement and broker recording to `ResourceInfo`/`ResourceCache`.
4. Cover loaded and unloaded resource sets, producer headroom, precision, acknowledgement, and purge-free next-sync behavior.

Owned areas: Kerbalism `Resource.cs`, a new generic external-request source file, project compile list, and focused Kerbalism tests/harness. Do not add DepotLink references.

### Lane C - companion scaffold

May begin packaging after Gate 0; transaction implementation waits for both Lane A and Lane B contracts.

1. Create the separate assembly/package and dependency metadata.
2. Register the settlement backend factory and DepotLink broker.
3. Implement the pending state machine, endpoint request correlation, payload checkpoint commit, acknowledgement, and refund.
4. Implement companion scenario persistence and session fail-closed latch.
5. Add package verification that forbids copied dependency DLLs.

### Join - integration and removal of legacy behavior

1. Run core stock-backend regressions with Kerbalism absent.
2. Run companion fake-scheduler tests across all fulfillment orders.
3. Build against the exact Kerbalism DLL produced by Lane B.
4. Deploy all three reviewed artifacts together: Kerbalism hook build, DepotLink core build, and companion package.
5. Only after live success, remove the core reflection/purge adapter and mark cache purge recovery-only.

## Automated verification matrix

At minimum cover:

| Endpoints | Fulfillment | Expected result |
| --- | --- | --- |
| loaded / loaded | both full | one atomic commit, no refund |
| loaded / unloaded | unloaded resolves later | one pending transaction, then commit |
| unloaded / loaded | loaded resolves first | same result independent of order |
| unloaded / unloaded | turns separated | no duplicate reservation; commit after both |
| any | exporter EC partial | cargo scales to exporter fulfillment |
| any | importer EC partial | cargo scales to importer fulfillment |
| any | one endpoint zero EC | no cargo; fulfilled side refunded |
| any | payload changes while EC waits | revalidate, curtail, refund excess |
| any | importer becomes full | no cargo; both EC sides refunded |
| any | acknowledgement fails | payload rollback, refund, session latch if recovery fails |
| any | save/load while pending | resume or refund exactly once |
| any | policy cleared while pending | cancel and refund; no later cargo |
| stock backend | Kerbalism absent | current synchronous behavior unchanged |

Property tests should randomize request sizes, endpoint order, partial fulfillment, policy cancellation, and mutation failures. Assert payload conservation, nonnegative/non-overfull tanks, no duplicate EC charge, and idempotent retry.

## Manual KSP verification

Use a disposable sandbox save and capture fresh `KSP.log` plus save snapshots:

1. Loaded terminal with a Kerbalism reactor, small EC battery, and transport demand whose interval cost exceeds battery capacity. At high warp, generation should cover transport without the battery draining permanently.
2. Same vessel with reactor disabled. Cargo must wait or scale to stored EC and show the exact endpoint reason.
3. Orbit loaded exporter / surface unloaded importer, then reverse roles.
4. Both endpoints unloaded; remain in tracking station long enough for both background turns.
5. Switch focus immediately after a commit and compare stock tanks, Kerbalism monitor, DepotLink UI, and save snapshots.
6. Save/reload while one endpoint reservation is fulfilled and the other is pending; verify exactly one continuation or refund.
7. Force a payload mutation or acknowledgement failure and verify conservation, refund, bounded log output, and fail-closed behavior.

Acceptance requires no unsupported Kerbalism producer warning, no normal-path cache purge, no EC duplication/loss beyond explicitly reported full-capacity refund dumping, and exact payload conservation within the existing relative mutation tolerance.

## Stop conditions

- Stop if the generic Kerbalism seam cannot report per-request fulfillment; aggregate `Deferred` is not sufficient evidence.
- Stop if the companion would need reflection or Harmony access to private `ResourceInfo` state; add or revise the explicit Kerbalism API instead.
- Stop if pending reservations cannot be made idempotent across save/load before enabling them in production.
- Stop if default DepotLink behavior changes with Kerbalism absent.
- Stop deployment if any tested order can charge EC twice, commit asymmetric cargo, leave a cache disagreement after focus switch, or trigger an unsupported-producer warning.
