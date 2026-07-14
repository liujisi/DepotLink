# Common foundation execution plan

## Objective

Create the smallest buildable KSP plugin scaffold and freeze the contracts required by all parallel lanes. Do not implement transfers, toolbar rendering, live vessel scanning, Kerbalism behavior, or final balance here.

## Stable names

- Product/package/folder: `DepotLink`
- Assembly and root namespace: `DepotLink` / `DepotLink.dll`
- Scenario: `DepotLinkScenario`
- PartModule: `ModuleDepotLinkTerminal`
- Settings node: `DEPOTLINK_SETTINGS`
- Localization prefix: `#LOC_DepotLink_`
- Runtime package: `GameData/DepotLink`

## Repository scaffold

```text
DepotLink/
  DepotLink.sln
  Directory.Build.props
  scripts/build.ps1
  scripts/deploy.ps1
  scripts/verify-package.ps1
  src/DepotLink/
    Api/
    Configuration/
    Domain/
    Infrastructure/
    Modules/
    Persistence/
  tests/DepotLink.Foundation.Tests/
  GameData/DepotLink/
    DepotLink.cfg
    Localization/en-us_core.cfg
    Plugins/.gitkeep
```

Use an SDK-style project targeting .NET Framework 4.8.1 and C# 7.3 if the installed developer pack supports it. Implicit source inclusion avoids `.csproj` merge conflicts. Otherwise use a classic project with isolated wildcard imports.

References are `Private=False` and limited initially to `Assembly-CSharp`, `UnityEngine`, `UnityEngine.CoreModule`, and `UnityEngine.IMGUIModule`. Do not reference Kerbalism or another mod.

Tracked build files accept an explicit `KspRoot`; they do not hardcode this machine's Steam path. Builds write to `artifacts/`, never live GameData. The deploy script is narrow, prints source/destination and hashes, and refuses to deploy while KSP is running.

## Persistence schema

Scenario state stores only authoritative accounting:

```text
version = 1
lastProcessedUT = 123456.789
BODY
{
  name = Mun
  RESOURCE
  {
    name = LiquidFuel
    amount = 1234.5
  }
}
```

Rules:

- Body key is internal `CelestialBody.name`; resource key is exact case-sensitive definition name.
- Numbers use invariant-culture doubles and must be finite and non-negative.
- Save body/resource nodes in ordinal order and omit values below a persistence epsilon.
- Duplicate entries warn; last valid value wins; the next save is canonical.
- Unknown body/resource nodes are preserved where practical so temporarily removed planet/resource mods do not destroy deposits.
- A future unsupported schema disables mutation and preserves raw state instead of rewriting it empty.
- First load initializes `lastProcessedUT` to current UT; it grants no retroactive throughput.

Terminal state lives on the physical PartModule:

```text
automationEnabled = False
POLICY
{
  resource = LiquidFuel
  mode = ExportSurplus
  thresholdKind = Percent
  target = 0.50
  deadband = 0.05
  priority = 0
}
```

- Modes: `Off`, `ExportSurplus`, `ImportTarget`, `Maintain`.
- Thresholds: `Units`, `Percent`; percentages persist as 0..1 fractions.
- Invalid values fail closed to `Off`.
- Unknown resources and valid rules are retained.
- `OnLoad` clears previous collections before parsing to survive repeated KSP lifecycle calls.
- Configuration, not save state, supplies `throughputTonsPerDay` and `electricChargePerTon`.

## Shared contracts

Create immutable DTOs for body accounts, resources, terminals, rules, eligibility status, and last transaction diagnostics.

Expose one narrow facade:

```csharp
public interface IDepotLinkService
{
    DepotLinkSnapshot GetSnapshot();
    ValidationResult SetTerminalEnabled(TerminalHandle terminal, bool enabled);
    ValidationResult SetPolicy(TerminalHandle terminal, PolicyUpdate update);
    ValidationResult RemovePolicy(TerminalHandle terminal, string resourceName);
    void FlushToNow();
}
```

Every command that changes a policy must flush the old policy to current UT first. This prevents new settings from receiving elapsed throughput retroactively.

Internal seams reserved for later lanes:

- `IBrokerStore`
- `ITerminalCatalog`
- `IVesselResourcePort`
- `ITransferEngine`
- `IResourceEligibility`
- `IResourceCacheInvalidator`
- `IClock`

Use a small composition root, not a dependency-injection framework. All mutation remains on the Unity main thread.

## Settings and localization

`DepotLink.cfg` defines schema version, homeworld default, persistence epsilon, body overrides, and exact resource overrides. Baseline eligibility still requires positive finite density and transferable stock mode; config cannot force a pseudo-resource into the broker.

Localization ownership is split to avoid conflicts:

- Foundation: `en-us_core.cfg`
- UI: `en-us_ui.cfg`
- Content: `en-us_parts.cfg`

No player-facing literal text in code or part configuration.

## Tests

- Deposit/withdrawal clamps and non-negative balances.
- Body and resource isolation.
- Immutable snapshots cannot mutate backing state.
- Policy validation for every mode/threshold combination.
- Maintain boundary semantics.
- Repeated load does not duplicate policies.
- Canonical save is deterministic and idempotent.
- Invalid/future schema fails closed without data loss.
- Debug and Release builds succeed from documented parameters.
- Package contains no KSP/Unity assemblies or generated output.
- Minimal in-game smoke test creates exactly one scenario, round-trips state through save/reload/scene change, moves no resources, and adds no log exception.

## Stop and merge criteria

- Contracts compile and are reviewed by every later lane.
- Scenario and PartModule serialization round-trip canonically.
- Settings and core localization load.
- Build/package verification and `git diff --check` pass.
- Minimal in-game persistence smoke test passes.
- Commit remains foundation-only; suggested message: `Establish DepotLink foundation contracts`.

Merge `foundation/contracts` to `main`, record that exact branch point, and only then create feature worktrees. Any later contract change is a dedicated integration-owned commit distributed to every active worktree before work continues.
