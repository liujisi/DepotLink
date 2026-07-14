# Terminal content, art, localization, and packaging plan

## Parallel content lane

- Branch: `feature/terminal-content`
- Worktree: a sibling `DepotLink-content` checkout
- Start condition: foundation field names, PartModule, localization families, and package layout merged.
- Owned paths: `GameData/DepotLink/Parts/**`, content textures/model sources, `en-us_parts.cfg`, and content tests.

## Prototype part

- Internal name: `DepotLinkTerminal250`
- Title: `DL-250 DepotLink Logistics Terminal`
- Manufacturer: `DepotLink`
- Category: Utility
- Size/bulkhead: size 2 / 2.5 m
- Provisional mass: 5 t
- Provisional tech: `experimentalScience`
- Provisional throughput: 25 t per 21,600-second Kerbin day
- No resource tanks, converter, heat, inventory, or cargo module
- Exactly one `ModuleDepotLinkTerminal`
- Stack top/bottom and appropriate surface attachment

Reference the stock Convert-O-Tron 250 through `MODEL`; do not copy or redistribute Squad `.mu` or textures.

ReStock compatibility is a prototype gate. This install replaces/blacklists the stock ISRU path, so test a narrow `DepotLink.restockwhitelist` for only the required model path or a tested `:NEEDS[ReStock]` alternative. Do not assume the stock reference survives ReStock.

The base `PART` must not require ModuleManager. Optional compatibility patches may use narrow `:NEEDS[...]` guards.

## Part verification

- Appears once in the intended category/tech node.
- Correct localized metadata, mass, cost, entry cost, tags, nodes, and collider behavior.
- Model loads with stock and ReStock configurations.
- No inherited ISRU converter or heat modules.
- Multiple-enabled-terminal warning works in editor and flight.
- Policy nodes survive craft/save serialization.
- Final ModuleManager cache has one intended part and exactly one terminal module.
- Fresh log has no missing model, texture, localization, animation, or module messages.

## Art phases

Prototype:

- Stock model reference.
- Original 38x38 transparent toolbar icon with a readable depot/link silhouette.
- Retain a scalable source asset.

Polish after mechanics:

- Original size-2 industrial terminal with distinct freight/data hardware and DepotLink branding.
- Optional activity emissive driven by actual terminal state.
- Commit Blender sources and export instructions.
- Validate nodes, bounds, collider, texture memory, and any animation before replacing the prototype.

No Blender/Unity export toolchain is currently assumed available; its setup is a separate approved task.

## Localization split

- Foundation: `en-us_core.cfg`
- UI: `en-us_ui.cfg`
- Content: `en-us_parts.cfg`

All part metadata, PAW labels, statuses, errors, and units use `#LOC_DepotLink_*`. English is required for the prototype; additional languages follow UI stabilization.

## Packaging lane

Packaging may run as `chore/packaging` after foundation or remain integration-owned if concurrency is limited.

Runtime package:

```text
GameData/DepotLink/
  Plugins/DepotLink.dll
  Parts/DepotLinkTerminal.cfg
  Localization/*.cfg
  Textures/toolbar.png
  DepotLink.restockwhitelist
  DepotLink.version
  LICENSE
  README.md
```

Do not bundle Squad assets, KSP assemblies, ModuleManager, ToolbarController, ClickThroughBlocker, source, PDBs, logs, caches, screenshots, or backup files.

The user must choose a code/art license before public release. Document that stock art is referenced from the installed game and not redistributed, add required notices, and include a KSP/Take-Two trademark disclaimer.

Build/package flow:

1. Reproducible Release build to repository-local artifacts.
2. Stage the exact GameData subtree outside live KSP.
3. Verify zip root and file allowlist.
4. Inspect DLL identity/version and absence of copied dependencies.
5. Produce zip and SHA-256.
6. Fresh extraction test.
7. Add changelog/tag/optional CKAN only after runtime compatibility is stable.

## Stop and merge criteria

- Content works with stock and this ReStock install.
- Part/cache/log acceptance passes without transaction behavior claims.
- Packaging creates an exact, dependency-clean staged tree.
- Content and packaging remain within owned paths and do not deploy from feature worktrees.
- Focused diffs, build checks, `git diff --check`, and clean worktrees pass.
