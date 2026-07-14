# Management UI execution plan

> Historical warehouse-prototype plan. Superseded for new implementation by `09-exchange-contract-gate.md` and `11-fixed-panel-ui-handoff.md`.

## Objective and ownership

Build a body-first management interface without reading or mutating simulation collections directly.

- Branch: `feature/management-ui`
- Worktree: a sibling `DepotLink-ui` checkout
- Start condition: foundation facade, snapshots, fake service, and localization conventions merged.
- Owned paths: `src/DepotLink/UI/**`, toolbar icon/source, `Localization/en-us_ui.cfg`, and UI-specific tests.

## Information architecture

```text
All SOIs
|- Kerbin [disabled]
|- Mun [shortage]
|  |- Account resources
|  |- Surface terminals
|  `- Orbital terminals
`- Minmus [blocked terminal]
```

Left sidebar:

- Bodies with a terminal or non-empty balance.
- Localized body name, terminal count, and text/icon warning.
- Filters for current body, shortages, blocked terminals, and active transfers.

Selected body:

- Broker status, total rated throughput, recent use, and pending demand.
- Resources table: localized resource, units, equivalent mass, offered surplus, demand, and shortage state.
- Terminals table grouped Surface/Orbit: vessel, situation, enabled/blocked state, throughput, recent activity, and concise reason.

Configuration view:

- Automation enabled.
- Mode, units/percentage, target, deadband, and priority.
- Accessible amount/capacity versus total capacity when locked tanks exist.
- Stale or unavailable resources remain visible but cannot move.

Status cannot rely on color alone.

## UI-1 functional prototype

- Stock `ApplicationLauncher` only.
- IMGUI resizable/scrollable window in Flight, Space Center, and Tracking Station.
- Editor window only for craft terminal defaults; global broker management may remain hidden/read-only.
- Render immutable snapshots. Refresh outside `OnGUI`.
- Route all edits through `IDepotLinkService`; commands flush throughput before policy mutation.
- Acquire input locks while interacting with the window and always release them on hide, destroy, or scene change.
- Keep PAW concise: enabled toggle, current status/body, rated/recent throughput, and `Open DepotLink`.
- No charts, history, routes, drag/drop, bulk edit, external toolbar framework, or custom Unity prefab.

Develop first against the fake service with at least four bodies, long resource lists, shortages, blocked terminals, stale handles, and errors. Connect real read-only snapshots before enabling commands.

## UI acceptance

- Toolbar button appears exactly once and unregisters cleanly.
- Repeated open/close and scene changes leak no callbacks or input locks.
- Three or more SOIs remain understandable without horizontal scrolling.
- Selecting Mun cannot show Minmus resources or terminals.
- Surface/orbit distinction and blocked reasons are explicit.
- Numeric validation rejects invalid values without corrupting the last valid policy.
- Rule edits round-trip through save/load.
- Rename, docking, undocking, destruction, and stale handles fail gracefully.
- Large resource/terminal sets scroll without simulation work in `OnGUI`.
- All visible strings are localized and fresh `KSP.log` has no new UI exception.

## UI-2 polish, after gameplay validation

- Persist window position/size, selected body, filters, and sort.
- Compact all-SOI overview, search, sorting, tooltips, and better status icons.
- Copy rules to selected terminals as the first bulk action.
- KSP UI-scale and expanded-localization testing.
- Revisit ToolbarController/ClickThroughBlocker only if stock behavior proves inadequate.

Polish may not alter transaction semantics or introduce routes, queues, history-dependent throughput, or direct resource writes.

## Stop and merge criteria

- Fake-service matrix passes, then real read-only service passes.
- Commands use only the facade and handle stale targets.
- UI-owned paths only; shared contract requests go to integration owner.
- Focused diff, UI tests, build, `git diff --check`, and clean worktree pass.
- Feature worktree never deploys to live GameData.
