# WarbandContextMenu work items

Status legend: **done** · **next** · **blocked** · **later**. Order is the recommended execution order; dependencies are
listed explicitly. Every item links to the plan (`docs/PLAN.md`) and research (`docs/RESEARCH.md`).

## Epic A — Scaffold and research (done)

### WCM-001 Scaffold cloned from WarbandKillFeed — done

- Project layout, `deploy.ps1`, offline xUnit tests, in-game harness, config loader, `Module/`.
- Renamed to `WarbandContextMenu`; kill-feed logic removed.
- Acceptance: `dotnet build src/WarbandContextMenu` and `dotnet test tests/WarbandContextMenu.Tests` pass with 0
  warnings; in-game test module builds.
- Evidence: 9/9 offline tests, both builds 0 warnings (2026-11-30).

### WCM-002 Research: text boxes and campaign map — done

- `docs/RESEARCH.md` with `file:line` citations for `ContextMenuBrushWidget`, `EditableTextWidget`, `MapScreen`,
  `MapView`, and input handling.

## Epic B — Menu component (shared)

### WCM-010 Spike: host a static context menu on the map — next

Prove the risky parts before building actions.

- Add `ContextMenuLayer` + `Module/GUI/Prefabs/WarbandContextMenu.xml` (the `RESEARCH §1.2` shape) and a
  `WarbandMapContextMenuView : MapView` that loads it and opens it at the cursor on a right-click **tap**.
- Acceptance: in a campaign, a quick right-click shows the vanilla-styled menu at the cursor with 2 hardcoded items; a
  right-button **hold or drag still rotates the camera** and never opens the menu; the menu closes on click elsewhere /
  `Exit` / item click.
- Files: `ContextMenuLayer.cs`, `ContextMenuViewModel.cs`, `ContextMenuItemViewModel.cs`,
  `Map/WarbandMapContextMenuView.cs`, `Module/GUI/Prefabs/WarbandContextMenu.xml`.
- Depends on: WCM-001.

### WCM-011 Menu prefab, brushes and view model — done (text-box MVP)

- Prefab `Module/GUI/Prefabs/WarbandContextMenu.xml` (`ContextMenuBrushWidget` + `ListPanel` + row template),
  self-contained brushes in `Module/GUI/Brushes/WarbandContextMenu.xml`, `ContextMenuViewModel` and
  `ContextMenuItemViewModel`.
- Acceptance: colours come from `ContextMenuConfig` (`colors.text`); a disabled row is 50% alpha. In-game look is
  **unverified** until WCM-041 runs.
- Files: prefab, brushes, `ContextMenuViewModel.cs`, `ContextMenuItemViewModel.cs`.
- Depends on: WCM-010 (host spike).

### WCM-012 Target picking on the map — next

- Implement `MapTargetPicker`: `MapScreen.GetCursorIntersectionPoint` → raycast → entity → `PartyBase` /
  `Settlement` / terrain. Cache the entity→object map if needed.
- Acceptance: hovering a party/settlement/terrain reports the right `MapMenuTarget` in the test seam; empty clicks
  report terrain.
- Files: `Map/MapTargetPicker.cs`, `Map/MapMenuTarget.cs`.
- Depends on: WCM-010.
- Risk: **highest** — no public hovered-entity getter (`RESEARCH §3.5`). If blocked, fall back to the entity
  of the closest raycast hit and a `GameEntity` id lookup.
- Blocked-by: none; start alongside WCM-010.

## Epic C — Campaign map menu

### WCM-013 Map actions registry — next

- `MapMenuActions` builds items per target and executes them with vanilla APIs:
  - Party: Talk (if conversation possible), Attack/Encounter, Follow, Open encyclopedia.
  - Settlement: Enter (if allowed), Open encyclopedia, Show on map.
  - Terrain: Set move target, Add waypoint.
- Acceptance: each action performs its vanilla effect; unsupported actions are hidden or disabled, never thrown.
- Files: `Map/MapMenuActions.cs`.
- Depends on: WCM-012.
- Notes: gate with `CampaignUIHelper.GetMapScreenActionIsEnabledWithReason` where possible; wrap every handler in
  try/catch and log `[WarbandContextMenu]`.

### WCM-014 Map host lifecycle and gating — next

- `WarbandContextMenuBehavior : CampaignBehaviorBase` attaches the view once `MapScreen.Instance` exists; removes it on
  finalize; suspends on map conversation; gates with `IsInMenu`, `IsOverlayContextMenuEnabled`, `IsInArmyManagement`,
  `IsMapCheatsActive`, `IsMapIncidentActive`, `IsMarriageOfferPopupActive`, `IsHeirSelectionPopupActive`.
- Acceptance: entering/leaving the map repeatedly never doubles the view; a vanilla overlay blocks our menu; a
  right-button hold still rotates the camera.
- Files: `WarbandContextMenuBehavior.cs`, `Map/WarbandMapContextMenuView.cs`.
- Depends on: WCM-010.
- Research: `RESEARCH §3.4`, `§3.6`.

## Epic D — Text-box menu

### WCM-020 Text-box host — done (MVP, in-game unverified)

- `TextBoxContextMenuController` is ticked from `OnApplicationTick`; it finds the `EditableTextWidget` under the
  cursor (`EventManager.HoveredWidget` / `FocusedWidget`) on the top screen's Gauntlet layers, and `ContextMenuLayer`
  hosts the prefab. Works on the map chat and mission chat; other screens share the same path.
- Acceptance: right-click over the chat input opens the menu; right-click elsewhere does not. **Unverified in game.**
- First in-game smoke test (2026-11-30): the menu rendered on the **encyclopedia search bar**, but clicks passed through
  and it never closed because the layer's `InputUsageMask` was `Invalid` (`RESEARCH §4`). Fixed with
  `ContextMenuLayer.SetMenuInput(true/false)`; retest pending.
- Files: `Text/TextBoxContextMenuController.cs`, `ContextMenuLayer.cs`, submodule wiring.
- Depends on: WCM-011.

### WCM-021 Clipboard operations — done (in-game unverified)

- `EditableTextOperations`: cached reflection for `CopyText`, `PasteText`, `DeleteText` and `EditableText.SelectAll`;
  Cut / Copy / Paste / Select all / Clear; the selection is captured when the menu opens so a focus change cannot
  lose it; obfuscated fields are rejected by the host. Paste deletes the captured selection first, like Ctrl+V.
- Acceptance: Paste inserts clipboard text, Cut removes the selection, Select all selects everything. **Unverified in
  game.**
- First in-game smoke test: the rows could not be clicked because of the missing `InputUsageMask` (WCM-020); the fix is
  deployed, retest pending.
- Files: `Text/EditableTextOperations.cs`.
- Depends on: WCM-020.

### WCM-022 Text-box item set and localization — done (English), localization later

- Items are Cut / Copy / Paste / Select all / Clear, with state-driven enablement (selection for Cut/Copy, clipboard
  for Paste, text for Select all/Clear). Labels are plain English for now; `TextObject` ids are a later item.
- Acceptance: state-driven enablement works. **Unverified in game.**
- Depends on: WCM-021.

### WCM-023 Bug: CTD on right-click during a loading freeze — next

- Symptom: the game closes with no error window (no BEW, no ButterLib report) when the player right-clicks while the
  game is frozen, e.g. character creation while DADG loads `banner_editor_scene` (asset load / shader compile). Seen
  twice on 2026-12-01 (18:50 and 19:12).
- Evidence: Windows Application log event 1000, both times identical: `TaleWorlds.Native.dll`, exception
  `0xc0000409` (fail-fast, stack buffer overrun), fault offset `0x9da840`. `rgl_log` stops right after
  `Scene_view::clear_all(banner_editor_scene)`. A fail-fast ends the process immediately, so no managed handler
  runs and no game dump is written.
- Likely mechanism (not proven): the right-click is queued during the freeze; on the first tick after it,
  `TextBoxContextMenuController.Tick` opens the menu while the screen and its layers are still mid-transition. Two
  suspects on that path:
  1. `EditableTextOperations.ClipboardHasText()` → `Input.GetClipboardText()`, a native clipboard read done on every
     right-click only to enable or grey out Paste (vanilla `EditableTextWidget.PasteText` uses the same call).
  2. `screen.AddLayer(...)` for the menu layer on a screen that has just loaded/cleared a scene.
- Fix (defensive, covers both suspects):
  - ignore a right-click when the previous frame was long (`dt` above ~0.5 s) or the top screen / its layers changed
    within the last few ticks;
  - replace `ClipboardHasText()` with Win32 `IsClipboardFormatAvailable(CF_UNICODETEXT)` (no data copy); for Paste,
    read the clipboard through Win32 on the managed side, cap the length, then insert it with the same sanitising as
    vanilla (`[<>]` → space, control characters removed).
- Progress (2026-12-03): both halves implemented, **unverified in game**.
  - `StallGuard` (`ContextMenuRules.cs`, offline-tested): a frame longer than 1/3 s (below 3 FPS, wall clock) or a
    change of top screen / layer count blocks opening for the next 5 ticks.
  - `ClipboardHasText()` now uses Win32 `IsClipboardFormatAvailable`; Paste itself still uses the vanilla path.
  - The menu layer is now one global layer created once (WCM-015), so no native view is created or destroyed during
    screen transitions.
- To pin down the exact cause: enable Windows Error Reporting `LocalDumps` for
  `TaleWorlds.MountAndBlade.Launcher.exe` (machine-wide, admin) and inspect the stack in the next dump.
- Acceptance: right-clicking repeatedly during the character-creation banner-editor load no longer crashes; the
  menu still opens normally once the game is responsive.
- Files: `Text/TextBoxContextMenuController.cs`, `Text/EditableTextOperations.cs`.
- Depends on: WCM-021.

## Epic G — Screen menus and the shared host (2026-12-03, all unverified in game)

### WCM-015 Global host — done

- `ContextMenuHost : GlobalLayer` (registered once in `OnBeforeInitialModuleScreenSetAsRoot`) replaces the per-screen
  text-box controller. It polls in `OnEarlyTick`, which runs before widgets process the frame's clicks
  (`ScreenManager.cs:273-281`), opens on the right-button press, and makes its layer hit-testable through a full-screen
  `ClickCatcher` so the release and outside clicks go to the menu, not the screen below (`ScreenManager.cs:564-611`).
  That suppresses vanilla `Command.AlternateClick` actions on the same click.
- `AlternateClickGuard` resets a vanilla `ButtonWidget` left in "handling alternate click" once the menu closes.
- `BoundViewModel.Find<T>` resolves a widget to its view model on both Gauntlet back ends (`GeneratedWidgetData`,
  `GauntletView._viewModel`, generated `_datasource_Root*` fields; ambiguous matches return null).
- Providers: `TextBoxMenuProvider`, `InventoryMenuProvider`, `SaveLoadMenuProvider`, `PortraitMenuProvider`,
  `SettlementNameplateMenuProvider`; the 3D map is `MapMenuSource` (tap on release). A provider that throws a
  type-load error is disabled for the session.
- Research and verification notes behind this design: `docs/RESEARCH.md` §1-4 plus the 2026-12-03 workflow run
  (not committed).

### WCM-016 Campaign map menu — done (supersedes the WCM-010/012/013 plan)

- Party: Follow / Stop following (`SetMoveEscortParty`), Go to here (`SetMoveEngageParty`, the vanilla click), Open in
  encyclopedia when the leader hero has a page. Settlement: Go to here (`SetMoveGoToSettlement`), Mark / Unmark
  location (`VisualTrackerManager`, saved), Open in encyclopedia (towns, castles, villages). Terrain: Go to here
  (`MapState.ProcessTravel`).
- Gates mirror `MapScreen.HandleLeftMouseButtonClick` and `CampaignUIHelper.GetMapScreenActionIsEnabledWithReason`;
  rows are re-checked at click time. Time control follows `BannerlordConfig.MapDoubleClickBehavior`.
- Settlement and party nameplates get the same menus through the widget path.
- Acceptance: a quick right tap opens the menu, a hold/drag still rotates the camera, a click outside does not issue a
  move order. **Unverified in game.**

### WCM-017 Inventory menu — done

- List rows: Preview / Buy / Buy x10 / Buy all / Sell / Sell x10 / Sell all / Encyclopedia (the vanilla right-click).
  Equipped items: Preview / Buy / Sell. Words follow the mode (Trade, Loot/Stash, Default) using vanilla strings.
- Transfers go through `SPItemVM.ExecuteBuy/ExecuteSell(n)` with the stack modifiers cleared; amounts are re-read at
  click time and never 0. The concept fields are cleared while the menu is open as a second guard against the
  vanilla concept page. **Unverified in game.**

### WCM-018 Save / load menu — done

- Load (or Overwrite when saving) / Delete / Open save folder; the row is selected on right-click. Vanilla
  confirmation popups are kept. **Unverified in game.**

### WCM-019 Overlay portrait menu — done

- Hero: Talk (vanilla Quick conversation, with the talk-permission event), Visit (opens the hero's location; disabled
  when the access model would ask for a bribe or the arena is closed), Open in encyclopedia, one row per related quest
  (`CampaignUIHelper.GetQuestsRelatedToHero`, opens the quest log on it). Party / settlement portraits: Open in
  encyclopedia. Works for the settlement, army and encounter overlays. **Unverified in game.**

## Epic E — Config and UX

### WCM-030 Config wiring — partial (text box wired)

- `textBoxEnabled` and `colors.text` are wired into the text-box menu. `mapEnabled`, `mapRequiresCtrl` and the tap
  thresholds still need the map host.
- Acceptance: toggling `textBoxEnabled` hides the text-box menu after a restart; the shipped JSON still matches the
  defaults (offline test).
- Files: `TextBoxContextMenuController.cs`, `ContextMenuConfig.cs` (already).
- Depends on: WCM-014 (map part), WCM-020 (done).

### WCM-031 Input and modifier polish — later

- Tap-vs-hold tuning: track right press duration and cursor movement, open on a tap within `mapTapMaxMilliseconds` /
  `mapTapMaxMovementPixels`, leave holds and drags to the camera; optional Ctrl gate (`mapRequiresCtrl`, off by
  default); close on `Exit`; never block the camera while the menu is closed; gamepad `Exit` closes.
- Acceptance: documented matrix in `PLAN §6` holds in game, and the tap thresholds are configurable and clamped.
- Depends on: WCM-014.

## Epic F — Tests and docs

### WCM-040 Offline tests — next

- Extend `ContextMenuConfigTests` with surface gating edge cases; add pure tests for any action-enablement helper that
  can be game-free.
- Acceptance: `dotnet test` green; the shipped JSON test still enforces defaults.
- Files: `tests/WarbandContextMenu.Tests/ContextMenuConfigTests.cs`.

### WCM-041 In-game tests — done (2026-12-04)

- Ten unattended tests drive the game with real OS input (`docs/TESTING.md` §4). Full run `20261204-000303`:
  10/10 pass, no crash, clean `rgl_log`.
- The runs found two mod bugs, both fixed:
  - After a menu on a Gauntlet widget the source layer kept `EventManager._mouseAlternateIsDown`, which freezes its
    hover (the next right-click on that layer used a stale widget). `AlternateClickGuard` now sends the missing
    release with `isFromInput: false`.
  - The inventory item tooltip can open under the cursor (equipped items); the provider now finds the item widget
    under the cursor geometrically when the hovered widget is the tooltip.

The original plan for this item follows.

- Add `map_menu_opens`, `map_menu_executes`, `textbox_menu`, `gating` to the harness; add a `MapWait` step helper and
  use `CreationDriver` to reach the map.
- Acceptance: `tools\Invoke-ContextMenuTest.cmd` reports PASS for all, with each menu item's effect asserted.
- Files: `tests/WarbandContextMenuTests/src/Tests/*`, `src/Driver/*`, `WarbandContextMenuTestsSubModule.cs`.
- Depends on: WCM-013, WCM-021, WCM-030.
- Note: use internal seams instead of synthesised mouse input (`PLAN §7`).

### WCM-042 Docs — later

- Keep `docs/RESEARCH.md`, `docs/PLAN.md`, `docs/TESTING.md` current; record the installed-build version and any API
  that differs from the indexed tree.
- Acceptance: every "unverified" note is either confirmed or still explicitly marked.

## Dependency graph

```mermaid
flowchart TD
    A[WCM-001 scaffold done] --> B[WCM-010 map host spike]
    A --> C[WCM-011 menu prefab + VM]
    B --> D[WCM-012 target picking]
    C --> E[WCM-013 map actions]
    D --> E
    B --> F[WCM-014 map lifecycle + gating]
    C --> G[WCM-020 text-box host]
    G --> H[WCM-021 clipboard ops]
    H --> I[WCM-022 item set]
    E --> J[WCM-030 config wiring]
    G --> J
    F --> K[WCM-031 input polish]
    J --> L[WCM-041 in-game tests]
    H --> L
    E --> L
    L --> M[WCM-042 docs]
```
