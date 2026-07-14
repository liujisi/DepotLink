# Approved DepotLink design

## Player goal

DepotLink removes repetitive tanker piloting after the player has invested in permanent logistics infrastructure. It coordinates a many-to-many resource exchange between eligible terminals in one celestial-body SOI. It does not own inventory, pair terminals into routes, or simulate vehicles.

This exchange design supersedes the implemented prototype's persistent per-SOI warehouse ledger.

## Frozen exchange rules

- A transfer requires a live exporter and importer for the same exact resource name in the same SOI.
- DepotLink never owns or persists resource inventory.
- Excess stock remains on the exporting vessel until matched demand exists.
- Nothing transfers across SOIs.
- Terminals are not paired by the player. Matching is many-to-many and recalculated from current stock every processing interval.
- There is no commissioning delay, first-flight proof, delivery queue, or resource-in-transit state.
- Per-vessel terminal-stack tonnes per Kerbin day is the sole time constraint. Both sides consume their own throughput budget for matched cargo.
- Unused throughput never accumulates.
- Both terminals consume ElectricCharge in proportion to actual cargo mass moved. ElectricCharge itself is not exchangeable.
- Resources are conserved exactly: exporter decrease equals importer increase in every committed match.
- Equal contenders share constrained supply or demand proportionally. User-configurable priority is not part of the first exchange version.
- Kerbin exchange is disabled by default.
- All terminal parts on one vessel form one logical terminal and one UI row. Their rated throughput adds linearly: the current 25 t/day part provides 25, 50, 75... t/day when stacked. ElectricCharge remains a per-tonne cost and is not multiplied merely because more terminal parts are installed.

## Eligible vessel states

- Landed
- Splashed
- Stable orbit whose periapsis clears atmosphere or terrain

Prelaunch, flying, suborbital, escaping, EVA, debris, flags, asteroids, and space objects are ineligible.

## Resource role

Each terminal stores at most one role per exact resource name:

- `Import`: request resource when vessel stock is below its target percentage.
- `Export`: offer resource when vessel stock is above its target percentage.
- No saved role means the resource is inactive.

Import and Export are mutually exclusive for a resource on one terminal.

- Clicking Import creates an immediately active persistent role with a default target of 100%.
- Clicking Export creates an immediately active persistent role with a default target of 0%.
- A settings page may override the target percentage from 0% through 100%.
- A fulfilled role remains configured and resumes automatically when stock crosses its target again.
- Clicking the active role again clears it; clicking the opposite role switches it.
- Targets use current accessible, flow-enabled vessel capacity. Locked tanks are excluded.
- There are no unit thresholds, deadbands, Maintain mode, or priorities in the first exchange version.

## Resource eligibility

A resource must exist, have positive finite density, permit stock transfer, have accessible storage on the vessel, and not be blacklisted. ElectricCharge, WasteHeat, IntakeAir, and known pseudo-resources are disabled. Modded physical resources are eligible without hardcoded plugin dependencies.

The management UI excludes resources marked ineligible by the runtime; this is presentation-only and the exchange contract still rejects them.

## Management UI

- The main window is one fixed-width, non-resizable IMGUI panel attached to the stock `ApplicationLauncher`.
- Height follows visible content up to 70% of the screen; only the current content region scrolls beyond that limit.
- The global view is a left-aligned terminal tree grouped beneath collapsible SOI rows. Empty SOIs are omitted.
- Terminal rows show a Surface or Orbit icon on the left and fixed right-aligned Export, Import, and Warning status slots.
- Export uses a tray with an arrow leaving upward; Import uses the same tray with an arrow entering downward.
- Semantic icon color: Export blue/cyan, Import violet, Blocked yellow, Fulfilled gray, critical failure red, disabled dim gray. Shape and tooltip remain authoritative.
- Hovering a status icon lists affected resources and precise state.
- Selecting a terminal replaces the global list with compact resource rows.
- Each resource row shows name, stock percentage, observed job status/approximate ETA, Import action, Export action, and a settings gear only when a role exists. The status column is fixed before the action slots.
- Settings replace the resource list with one target slider. There is no inline expanding policy form.
- A visible Back action and right-click both navigate up one level.
- The PAW remains concise: automation toggle, state, and Open DepotLink.

## Deferred decisions

- Final cost, entry cost, throughput, and EC-per-tonne balance.
- Whether Kerbin can later be enabled with a Funds fee.
- Final terminal model and textures.
- Whether observed scarcity justifies user-configurable priority.
- Bulk role operations and transfer history.
