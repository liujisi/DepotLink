# Exchange redesign common contract gate

## Objective

Freeze the shared API, domain, persistence, and execution boundaries required to replace the implemented warehouse prototype with a matched many-to-many exchange. This gate must land before runtime and UI implementation can proceed independently.

## Evidence and root cause

The live prototype proved loaded/unloaded mutation, elapsed-time throughput, same-SOI operation, multi-SOI isolation, resource definition discovery, and conservation through a persistent broker ledger. The approved gameplay model has since changed:

- DepotLink must not own resource inventory.
- Every export must be matched to a contemporaneous import.
- A vessel resource has one persistent Import or Export role, not mode/units/target/deadband/priority fields.
- The management UI no longer presents broker balances or separate Overview and Configure trees.

The current shared contract encodes the obsolete design in all of these places:

- `IBrokerStore`, `BrokerLedger`, `BodyBrokerSnapshot`, and `BrokerResourceSnapshot` own or expose stored resource amounts.
- `TerminalPolicy` and `PolicyUpdate` expose mode, threshold kind, target, deadband, and priority.
- `TerminalSnapshot` exposes policies separately from vessel resources, forcing the UI to join two collections.
- `BrokerStateSerializer` persists `BODY/RESOURCE/amount` values.
- `TransactionPlanner` stages exports into a virtual broker before satisfying imports.
- `TransactionCommitter` mutates one vessel and the broker rather than an exporter/importer pair.

Do not implement the new UI against those obsolete shapes.

## Decisions already made

### Resource policy

Replace `PolicyMode`, `ThresholdKind`, and the existing `TerminalPolicy` fields with:

```text
ResourceRole
  Import
  Export

ResourcePolicy
  ResourceName       exact internal KSP name
  Role               Import or Export
  TargetPercent      finite 0.0 through 1.0
```

- No policy object means no role.
- Import defaults to `TargetPercent = 1.0`.
- Export defaults to `TargetPercent = 0.0`.
- Import requests `target * accessibleCapacity - accessibleAmount` when positive.
- Export offers `accessibleAmount - target * accessibleCapacity` when positive.
- Import and Export are mutually exclusive by dictionary key.
- No priority is stored or exposed.

### Command facade

Keep the mutation boundary narrow:

```text
SetTerminalEnabled(TerminalHandle, bool)
SetResourcePolicy(TerminalHandle, ResourcePolicyUpdate)
ClearResourcePolicy(TerminalHandle, resourceName)
FlushToNow()
```

`SetResourcePolicy` must flush elapsed time under the previous role before validating and saving the new role. The command accepts only an exact resource name currently present and exchange-eligible on that terminal.

### Immutable snapshot

Replace warehouse-specific body/resource DTOs with exchange state:

```text
DepotLinkSnapshot
  UniversalTime
  RuntimeStatus
  Sois[]
  Terminals[]
  Diagnostics[]

SoiExchangeSnapshot
  BodyName
  Resources[]

ExchangeResourceSnapshot
  ResourceName
  OfferedUnits
  RequestedUnits
  MatchedUnits
  UnfulfilledOfferUnits
  UnfulfilledRequestUnits

TerminalResourceSnapshot
  ResourceName
  AccessibleAmount / AccessibleCapacity
  TotalAmount / TotalCapacity
  Eligible / StatusCode
  Optional Role / TargetPercent
  OfferedUnits / RequestedUnits / MatchedUnits
  ExchangeStateCode
```

`TerminalSnapshot` keeps identity, body, vessel, automation, terminal eligibility, throughput, location, situation, and terminal activity. It no longer needs a separate policy collection because policy and current exchange state are projected onto each resource row.

Required resource state codes:

- `inactive`
- `fulfilled`
- `offering`
- `requesting`
- `unfulfilled-offer`
- `unfulfilled-request`
- `blocked`
- `ineligible-resource`

Codes are stable and non-localized. Presentation resolves them to localized text and icons.

### Scenario persistence

The exchange persists no resource balance. Scenario schema version 2 contains only runtime continuity data such as `lastProcessedUT`.

Terminal policy schema version 2 stores:

```text
POLICY
{
  resource = LiquidFuel
  role = Export
  targetPercent = 0
}
```

The prototype is pre-release and receives a clean-break migration:

- Do not silently discard a non-zero version-1 broker balance.
- Version-1 state with no balance may migrate automatically by retaining valid `lastProcessedUT` and saving version 2.
- Version-1 state with a non-zero balance must fail closed with `legacy-broker-balance` until the user has backed up and explicitly reset that test state.
- Old mode/units/deadband/priority policies are not automatically guessed into the new one-role model.
- Before deploying the exchange build to `DepotLinkTest`, back up the save and explicitly remove or reset its legacy DepotLink scenario balances and terminal policy nodes.
- Do not deploy the exchange build over any other save containing DepotLink state without inspecting it first.

## Required invariants

- No persistent resource amount exists outside vessels.
- Every successful exchange removes and adds exactly the same resource units.
- Matches never cross body internal names.
- A terminal cannot match with itself.
- Both terminals consume throughput and EC for the same matched mass.
- Unused throughput is discarded at the end of the processing interval.
- Policy changes never retroactively apply to earlier elapsed time.
- Loaded and unloaded vessels use the same planner and policy semantics.
- Resource/cache mutation failures remain fail-closed.
- UI code reads immutable snapshots and mutates only through the service facade.

## Ownership and execution order

### Gate owner, sequential

Own these shared files first:

- `src/DepotLink/Domain/TerminalPolicy.cs` or its replacement
- `src/DepotLink/Api/Contracts.cs`
- `src/DepotLink/Persistence/TerminalPolicySerializer.cs`
- `src/DepotLink/Runtime/RuntimeModels.cs` interface shapes only
- `tests/DepotLink.Foundation.Tests/Program.cs`
- `tests/DepotLink.Testing/FakeDepotLinkService.cs`

The gate owner freezes names, validation, serialized form, snapshot constructors, fake-service commands, and compatibility behavior. It must not implement the exchange allocator or window renderer.

### After the gate

Runtime and UI may proceed in parallel only with disjoint ownership:

- Runtime owns transaction/domain execution, scenario state, discovery adapters, runtime service, runtime/core tests, and logging.
- UI owns `src/DepotLink/UI/**`, UI localization, UI tests, and packaged UI icon assets.
- Neither lane edits the frozen shared contract independently. Contract changes return to the root for one coordinated amendment.

## Verification for the gate

Run both configurations after shared tests are rewritten:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Debug -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -RunTests
```

Foundation tests must prove:

- Import and Export targets accept inclusive 0% and 100%.
- NaN, infinity, out-of-range percentages, empty resource names, and invalid roles are rejected.
- Policy serialization is deterministic and last valid duplicate wins with a warning.
- No priority, units, deadband, or Maintain fields survive in the new serialized form.
- Snapshot validation rejects negative/non-finite exchange quantities and inconsistent resource names.
- Default import/export command updates are 100% and 0% respectively.
- Legacy non-zero broker state is detected rather than silently erased.

## Acceptance criteria

- The approved design and code contracts contain no warehouse balance concept.
- The UI can render all required global and terminal states from one immutable snapshot without reading planner internals.
- The runtime can represent a paired exporter/importer match without an `IBrokerStore`.
- Old saves cannot lose abstract broker inventory silently.
- Runtime and UI ownership is disjoint after this gate.

## Stop conditions and open uncertainties

Stop and return to the root if:

- A required UI state cannot be expressed without adding a shared snapshot field.
- Atomic paired rollback cannot be represented through the resource-port checkpoint interface.
- A proposed migration silently destroys a non-zero ledger balance.
- Implementation reintroduces stored inventory, routes, queues, priorities, or accumulated throughput.

## Relevant pre-existing changes

The integration branch already contains validated warehouse-prototype fixes and documentation commits through `3366d79`. Preserve that history. Replace obsolete behavior with focused commits; do not rewrite or discard the earlier evidence, because it remains useful for loaded/unloaded adapters, throughput, SOI eligibility, and conservation regression design.
