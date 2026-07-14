# DepotLink

DepotLink is a KSP 1 prototype that automates established surface-to-orbit logistics through direct matched offer/request exchanges. Heavy terminals export vessel surpluses and satisfy configured stock targets, subject to per-terminal mass throughput and operating ElectricCharge.

## Status

The approved direct matched exchange and fixed progressive-disclosure UI are implemented. The optional Kerbalism companion schedules transport ElectricCharge through Kerbalism before DepotLink commits payload; its positive loaded-vessel rate probe and the core mod's linear multi-terminal scaling have been validated in game. Docking policy reconciliation, final art, and the public release regression pass remain in the durable backlog in [`docs/issues.md`](docs/issues.md).

- Issue tracker and validation ledger: [`docs/issues.md`](docs/issues.md)
- Approved design: [`docs/architecture/approved-design.md`](docs/architecture/approved-design.md)
- Dependency graph and execution waves: [`docs/execution/00-overview.md`](docs/execution/00-overview.md)
- Common foundation: [`docs/execution/01-foundation.md`](docs/execution/01-foundation.md)
- Transaction engine: [`docs/execution/02-transaction-engine.md`](docs/execution/02-transaction-engine.md)
- Runtime and Kerbalism integration: [`docs/execution/03-runtime-kerbalism.md`](docs/execution/03-runtime-kerbalism.md)
- Management UI: [`docs/execution/04-management-ui.md`](docs/execution/04-management-ui.md)
- Terminal content and packaging: [`docs/execution/05-terminal-content-packaging.md`](docs/execution/05-terminal-content-packaging.md)
- Integration and verification: [`docs/execution/06-integration-verification.md`](docs/execution/06-integration-verification.md)
- Worktree strategy: [`docs/execution/07-worktrees.md`](docs/execution/07-worktrees.md)
- Exchange contract gate: [`docs/execution/09-exchange-contract-gate.md`](docs/execution/09-exchange-contract-gate.md)
- Exchange runtime handoff: [`docs/execution/10-exchange-runtime-handoff.md`](docs/execution/10-exchange-runtime-handoff.md)
- Fixed-panel UI handoff: [`docs/execution/11-fixed-panel-ui-handoff.md`](docs/execution/11-fixed-panel-ui-handoff.md)
- Kerbalism production companion: [`docs/execution/13-kerbalism-ec-probe.md`](docs/execution/13-kerbalism-ec-probe.md)

## Foundation build

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Debug -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\verify-package.ps1 -Configuration Release
```

Build and deployment scripts that need the game installation accept `-KspRoot`; when omitted, they use `DEPOTLINK_KSP_ROOT` and fail with an actionable message if it is not set. They do not probe a machine-specific Steam installation. Builds also accept `-MSBuildPath`; MSBuild resolution uses `DEPOTLINK_MSBUILD_PATH`, then `MSBuild.exe` on `PATH`, then `vswhere` under the standard `ProgramFiles(x86)` Visual Studio installer location.

Direct MSBuild callers can provide `/p:KspManagedDir=...` (or `DEPOTLINK_KSP_MANAGED_DIR`) without setting `KspRoot`. The Kerbalism companion also accepts explicit `/p:KerbalismDll=...`, `/p:HarmonyDll=...`, and `/p:DepotLinkDll=...` values, or the corresponding `DEPOTLINK_KERBALISM_DLL`, `DEPOTLINK_HARMONY_DLL`, and `DEPOTLINK_CORE_DLL` environment variables. Builds and package staging remain under `artifacts/` and never deploy automatically.
