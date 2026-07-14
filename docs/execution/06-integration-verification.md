# Integration, verification, and balance plan

## Integration sequence

1. Merge transaction engine into `integration/runtime` and run its pure tests.
2. Wire scheduler, terminal discovery, persistence, resource access, and cache invalidation.
3. Merge UI and replace the fake facade with the real service.
4. Merge terminal content, ReStock handling, localization, and packaging.
5. Review source, config, focused diffs, and compiled identity/IL.
6. Deploy from the integration checkout only.
7. Run runtime matrix and collect evidence.
8. Tune balance after correctness gates pass.

## Automated and static gates

- Debug and Release build from a clean checkout.
- All foundation and transaction tests pass deterministically.
- Package allowlist and zip-root checks pass.
- DLL name, assembly identity, version, and key compiled methods match source.
- No KSP/Unity/mod dependency copied into the package.
- `git diff --check`, focused diff, and clean worktree.
- Final part/config names verified through installed configs and ModuleManager cache.

## Live gameplay matrix

### Core movement

- Loaded landed exporter to unloaded orbital importer, then reverse loaded state.
- Both terminals unloaded from Tracking Station and Space Center.
- LiquidFuel/Oxidizer, Ore, RocketParts, one CRP resource, and mixed densities.
- Locked/unlocked tanks, full importer, empty exporter, broker shortage, and partial EC.
- Several equal-priority consumers and different-priority consumers.
- Several resources competing for one terminal budget.
- Verify actual tonnes never exceed elapsed throughput.
- Verify unused capacity does not accumulate after idle time.

### State and persistence

- Mun and Minmus accounts remain isolated; Kerbin remains disabled.
- Landed, splashed, stable orbit, atmosphere-crossing orbit, suborbital, escaping, and prelaunch states.
- Pause, scene change, quicksave/load, normal save/load, revert, and game restart.
- Vessel rename, docking, multiple-terminal pause, undocking recovery, destruction, and SOI transition.
- Edit policies after long elapsed time and prove no retroactive new-policy transfer.
- Inspect saved scenario and terminal policy nodes for canonical state.

### Kerbalism

- Loaded/unloaded combinations and many unloaded vessels.
- Moderate and maximum time warp over multiple game days.
- Immediate focus switch after background movement; physical tanks and Kerbalism monitor agree.
- No stale cache, unsupported-broker warp warning, or new exception.
- Food, Water, and Oxygen maintain policies as explicit high-risk tests.

If life-support ordering fails while industrial resources pass, do not claim support. Stop for a scheduling fix or an explicit first-release blacklist decision.

### UI/content/package

- Toolbar lifecycle and input locks in every supported scene.
- Multi-SOI navigation, long lists, blocked reasons, stale handles, and save/load rule edits.
- Stock and ReStock model loading, attachment/collider behavior, and localized strings.
- Sandbox and career saves; new and existing saves.
- Fresh package extraction into a clean test copy.

## Evidence to retain

- Exact source commit and branch.
- Build command/output and package manifest.
- DLL identity/version and SHA-256.
- Focused config/cache excerpts.
- Fresh bounded `KSP.log` searches for `[DepotLink]`, exceptions, missing assets/localization/modules, Kerbalism cache/resource warnings, and unsupported brokers.
- Before/after broker and vessel amounts demonstrating conservation.
- Save excerpts for broker/policy persistence.
- Test checklist with actual results, not inferred results.

## Balance pass

Only after correctness:

- Compare rated throughput with the user's existing tanker payload and cadence.
- Tune mass, cost, entry cost, tech node, EC/tonne, and tonnes/day together.
- Test whether one terminal per major outpost/station is sufficient without encouraging lander installation.
- Revisit Kerbin only as a separate design task involving Funds-based launch cost.

## Release gate

No release while any test shows duplication, loss, negative/overfull tanks, order-dependent fairness, retroactive throughput, stale Kerbalism state, ineligible-state transfer, or non-canonical persistence.

After successful runtime evidence, create issue-focused integration/release commits, clean merged worktrees, build the final zip/checksum, and only then tag a version.
