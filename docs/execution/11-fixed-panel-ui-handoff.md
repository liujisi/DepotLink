# Fixed-panel management UI implementation handoff

## Objective

Replace the current large, resizable, multi-scroll Overview/Configure window with one compact fixed-width panel that shows one information level at a time:

```text
Global collapsible terminal tree
  -> Terminal resource/action list
      -> Resource target settings
```

Use Kerbalism's restrained telemetry language as inspiration without copying its implementation or taking a dependency. Build against the immutable exchange snapshot and fake service frozen by `09-exchange-contract-gate.md`.

## Evidence and root cause

The first live UI exposed the following structural failures:

- A permanent filter strip collapsed labels horizontally.
- SOI, broker resources, terminal groups, terminal details, and policy form were visible together.
- Overview and Configure rendered the terminal hierarchy twice.
- Four separate scroll states created nested/unintuitive navigation.
- Terminal and resource states were concatenated into long `A | B | C | D` sentences.
- Every policy field remained visible even when the player only needed a stock action.
- Generic `Ready` text did not distinguish fulfilled, offering/requesting, unmatched, or blocked resource states.

The approved exchange model removes broker balances and simplifies a resource to one Import or Export role with one percentage target. The UI should expose that simplicity directly.

## Decisions already made

### Window host

- Stock `ApplicationLauncher` and IMGUI remain.
- Fixed base width: 420 UI units, centrally scaled. No resize handle or user width/height resizing.
- Visible height follows current content until 70% of screen height.
- Beyond the maximum, exactly one scroll view wraps the current page content. No nested scroll views.
- Window is fixed to the stock `ApplicationLauncher` edge and always clamped on-screen.
- Title, Back, and Close remain outside the content scroll.
- Visible Back and right-click both navigate up one level. Right-click on the global view does nothing.
- Input/camera lock remains active while hovered or editing and is always released on hide, destroy, or scene transition.

### Global view

- List only SOIs that contain at least one terminal. There is no broker-only or empty-SOI row.
- Each SOI is a left-aligned collapsible header with an ASCII-safe or packaged chevron.
- Clicking the SOI row toggles its terminal children. Expansion state remains in memory when navigating into a terminal and back; persistence across game restart is deferred.
- Terminal rows are indented below the SOI.
- Orbit/Surface situation icon appears immediately left of vessel name.
- Three fixed right-aligned icon slots are reserved in this order: Export, Import, Warning.
- SOI icons aggregate visible descendants. Hover lists affected resources and states.
- Do not display total terminal count, throughput, UT, adapter state, or prose status in the default list.

### Icons and semantic color

Package a small self-contained monochrome icon set; do not depend on Kerbalism assets or Unicode arrows.

Required glyphs:

- Import: common bottom tray with arrow entering downward.
- Export: same tray with arrow leaving upward.
- Orbit
- Surface
- Warning/blocked
- Fulfilled/check
- Settings
- Back, Close, Expanded, Collapsed if stock skin assets are not proven suitable

Import and Export must share geometry and differ only by arrow direction. Prepare transparent 32x32 source PNGs displayed at 16x16 with 24x24 hit areas. Load through `GameDatabase`; tint via GUI color rather than packaging colored variants.

Semantic tint:

- Export: cyan/blue
- Import: violet
- Blocked: yellow
- Fulfilled: neutral gray
- Critical failure: red
- Disabled/unconfigured action: dim neutral

Shape and tooltip remain authoritative; color is supplementary.

### Terminal resource view

- Header shows vessel name, localized body name, and compact automation toggle.
- Each exchange-eligible resource occupies one compact row: localized name, stock percentage, Import action, Export action, and conditional Settings.
- Exact accessible/total amounts, role, target, match state, throughput, and blocking reason live in the row/action tooltips.
- Import click immediately sets persistent Import at 100%.
- Export click immediately sets persistent Export at 0%.
- Clicking the active role again clears it.
- Clicking the opposite role switches it and applies that role's default target.
- Settings appears only while a role exists.
- Active unmatched/matched role uses its semantic color. A configured role at target is gray/fulfilled.
- Ineligible resources may remain visible as non-actionable rows with one concise reason tooltip. DL-008 technical pseudo-resource hiding remains deferred.

### Resource settings view

- Settings replaces the resource list; it does not expand inline.
- Show resource name, terminal/body context, current accessible amount/capacity and percentage, active role icon/name, and one 0-100% target slider.
- Label Import target as `Fill to`; label Export target as `Drain to`.
- Slider snaps to 1% and previews locally while dragging.
- Queue the service mutation on mouse release, not for every IMGUI event/frame.
- On rejection, restore the last accepted value and show one concise localized failure message.
- Include Reset to role default and Stop transfer actions.
- No units mode, dual slider, deadband, Maintain, priority, or free-form numeric input.

### Tooltips

Every non-obvious icon has a useful tooltip. Tooltips must add evidence, not repeat labels.

Examples:

```text
OFFERING
Liquid Fuel      321 units
Oxidizer          98 units
Limited by        throughput
```

```text
REQUESTING
Liquid Fuel       62 units
Matched            0 units
Waiting for        eligible exporter
```

Tooltips size to content, prefer above the pointer, flip below when needed, and clamp to the panel/screen. No essential action exists only in a tooltip.

## Owned files or modules

- `src/DepotLink/UI/DepotLinkManagementWindow.cs` substantial replacement
- `src/DepotLink/UI/ManagementViewModel.cs`
- `src/DepotLink/UI/PresentationModels.cs`
- `src/DepotLink/UI/UiCodeMapping.cs`
- `src/DepotLink/UI/KspUiPresentationResolver.cs`
- `src/DepotLink/UI/WindowInteraction.cs`
- `src/DepotLink/UI/DepotLinkUiController.cs` only for page state, refresh, and right-click/back coordination
- `src/DepotLink/UI/PolicyDraft.cs` removal/replacement with target-slider draft
- `src/DepotLink/UI/TerminalPolicyEditorState.cs` removal/replacement with page/selection state
- new narrow UI helpers under `src/DepotLink/UI/` for metrics, icons, tooltips, and row projection
- `GameData/DepotLink/Localization/en-us_ui.cfg`
- new icon assets under `GameData/DepotLink/Icons/`
- `tests/DepotLink.UI.Tests/Program.cs`
- `tests/DepotLink.Content.Tests/Verify-Content.ps1` only for expected packaged icon validation

Do not edit runtime/transaction/persistence files. Shared snapshot/command changes return to the root contract owner.

## Required invariants

- Rendering consumes immutable view data only.
- Commands use `IDepotLinkService`; UI never changes vessel resources or module nodes directly.
- State-changing callbacks remain deferred out of unsafe IMGUI layout/repaint phases.
- Selecting/collapsing/navigation cannot accidentally trigger a role command.
- Resource actions use exact internal names while displaying localized names.
- Empty SOIs never appear.
- SOI/terminal text is left aligned and status slots are right aligned with stable positions.
- Exactly one resource role may exist per terminal/resource.
- Only one current page scrolls; no nested scroll.
- Right-click navigation never leaks a click into KSP and never fires while another UI control owns/consumes the event.
- Window position remains on screen at every supported resolution/UI scale.

## Non-goals and out-of-scope files

- No warehouse/broker page.
- No separate SOI detail page.
- No Overview/Configure tabs.
- No persistent filter strip, search, sorting, detachable panels, bulk edit, history, or priorities.
- No terminal balance, part art, mass/cost, or runtime allocator changes.
- No retained-mode/uGUI rewrite.
- No Kerbalism dependency or copied assets.
- No final pseudo-resource filter decision.

## Ordered implementation steps

### 1. Replace the UI state model before drawing

Introduce a small navigation state:

```text
ManagementPage
  Global
  Terminal
  ResourceSettings

selectedTerminal
selectedResourceName
expandedSois
acceptedTargetDraft
```

Project the frozen snapshot into:

- SOI groups containing terminals only
- terminal rows with left situation and aggregate icon states
- resource rows with exact command identity, stock percentage, role, target, state, and tooltip data

Keep feature-specific models. Do not build a generic retained UI framework.

### 2. Centralize compact metrics and styles

Add one metrics/style owner with base values such as:

```text
PanelWidth       420
TitleHeight       24
RowHeight         24
IconSize          16
IconHitSize       24
SectionGap         4
PanelPaddingX      6
MaxHeightRatio   0.70
```

Apply UI scale at the window/style boundary. Feature drawing code must not scatter raw dimensions.

### 3. Implement fixed window measurement and navigation

- Remove resize state, resize label, requested-size logic, minimum 720x420 clamp, Overview/Configure tabs, permanent filters, and Refresh text button.
- Compute desired content height from visible row count/page, capped by screen ratio.
- Create one scroll view only when desired content exceeds the cap.
- Preserve title symmetry with equal-width Back/empty left slot and Close right slot.
- Add visible Back and safe right-click-up behavior.
- Preserve periodic refresh outside `OnGUI` and scene-safe input lock cleanup.

### 4. Implement the global collapsible tree

- Sort SOIs by localized display name and terminals by localized vessel name.
- Exclude SOIs without terminals.
- Draw left-aligned SOI row with chevron and right icon slots; no count.
- Draw indented terminal rows only when expanded.
- Resolve PRELAUNCH to Surface icon but retain blocked warning/tooltip through terminal eligibility.
- Aggregate terminal states into SOI icon tooltips without producing long visible text.

### 5. Add and validate the icon atlas

- Create monochrome transparent assets with identical stroke weight.
- Verify Import/Export at displayed 16x16 and at multiple KSP UI scales.
- Import/export use a common bottom tray; Export arrow exits upward, Import arrow enters downward.
- Use 24x24 hit rects and 16x16 visual rects.
- Load once and cache. Missing asset uses a concise text fallback and one bounded log warning, not an exception loop.
- Update package/content checks for all required files.

### 6. Implement terminal resource actions

- Draw one compact row per resource without nested boxes.
- Display localized name and integer stock percent; exact quantities go to tooltip.
- Role buttons occupy fixed Import/Export slots.
- Settings occupies a fixed slot but is blank while no role exists.
- Queue default role commands immediately on left click.
- Same-role click clears; opposite click switches.
- Prevent row/status hover/collapse events from issuing commands.
- Automation toggle uses the same service and command-feedback path.

### 7. Implement resource settings page

- One native single-thumb `GUILayout.HorizontalSlider`; KSP/Unity IMGUI has no stock dual-handle min/max control.
- Maintain a local draft during drag and submit on mouse release.
- Reset uses 100% for Import and 0% for Export.
- Stop clears the role and returns to terminal resources.
- Successful command refreshes from the service snapshot; failure restores accepted state.

### 8. Implement one tooltip service

- Accept aligned lines and optional severity.
- Calculate size once per content change, not every frame if unchanged.
- Clamp to screen and avoid the pointer.
- Localize all labels and reason text.
- Never use raw internal state codes as visible text.

### 9. Remove obsolete UI code after replacement tests pass

Delete or retire:

- `ManagementFilters`
- broker-resource table presentation
- overview/configure tab state
- multiple body/resource/terminal/configuration scroll vectors
- `PolicyDraft` text parsing
- `TerminalPolicyEditorState` mode/deadband/priority behavior
- resize handle logic
- long activity and runtime status sentences from the default view

Retain structured runtime diagnostics in snapshots/tooltips where useful.

## Verification commands or checks

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Debug -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -RunTests
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\verify-package.ps1 -Configuration Release
git diff --check
```

UI tests must prove:

- empty SOIs omitted
- localized SOI ordering and preserved collapse state
- left situation icon mapping for orbit/surface/prelaunch
- stable Export/Import/Warning slot ordering
- SOI aggregation of active, fulfilled, unmatched, and blocked resources
- tooltip resource lists and localized reasons
- Import click sends exact name/Import/100%
- Export click sends exact name/Export/0%
- active-role click clears; opposite-role click switches
- Settings visible only when configured
- slider clamps 0-100, previews locally, and submits only on release
- rejected command restores accepted target
- visible Back and right-click page transitions
- global right-click no-op
- fixed width and height cap calculation
- one-scroll-only behavior for long SOI and resource lists
- input lock always released on hide/destroy/scene change
- missing icon fallback bounded and non-fatal

## Manual UI acceptance

Test at minimum 1600x900 and one smaller resolution with KSP UI scaling variants:

1. Open from Flight, Space Center, and Tracking Station.
2. Confirm fixed width, natural height, no resize affordance, and no scrollbar in the two-terminal/five-resource case.
3. Confirm a 30-resource terminal uses one content scrollbar and keeps title/back fixed.
4. Collapse/expand multiple SOIs; navigate into a terminal and back; confirm state remains.
5. Hover every global status icon and verify resource lists and reasons.
6. Start Import/Export from resource rows, switch roles, clear roles, and inspect fulfilled gray state.
7. Open Settings, drag target, reject one command with a stale handle, and confirm rollback to accepted UI value.
8. Navigate with visible Back and right-click without affecting the underlying vessel/camera.
9. Change scenes/open-close repeatedly and check input locks and toolbar registration.
10. Exit cleanly and inspect fresh `KSP.log` for UI exceptions or repeated missing-asset warnings.

## Acceptance criteria

- The default window contains no long technical sentences, broker balance page, duplicate hierarchy, or nested scrolling.
- Global rows are left-aligned with right-aligned stable icon slots.
- A player can identify offers, requests, fulfillment, and blocking within two seconds.
- Starting the default Import or Export role takes one click.
- Customizing a target takes one gear click and one slider.
- Dozens of resources remain manageable in one list.
- UI state remains consistent with the service snapshot after every accepted/rejected command.

## Stop conditions and open uncertainties

Stop and return to the root if:

- the common snapshot cannot distinguish active, fulfilled, unmatched, partial, and blocked states
- stock KSP textures cannot be redistributed or reliably resolved; package self-owned assets instead
- fixed-width content cannot fit at supported localization/UI scales without truncating actions
- right-click navigation conflicts with slider/button event ownership
- UI implementation requires transaction or persistence changes outside the frozen facade
- the configured `execution` role cannot be spawned and verified as Lunar/Max

## Relevant pre-existing or concurrent changes

- Preserve gender-marker removal, PRELAUNCH grouping, exact internal resource selection, automation feedback, and input-lock cleanup already present on `integration/runtime`.
- The runtime lane owns exchange planning, persistence, logging, and snapshot population.
- DL-003 logging aggregation is runtime-owned.
- DL-008 pseudo-resource visibility remains deferred.
- This handoff is the authoritative visual specification.
