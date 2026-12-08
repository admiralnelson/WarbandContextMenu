# WarbandContextMenu plan

Status (2026-11-30): scaffold in place and building; research in `docs/RESEARCH.md`; backlog in `docs/WORKITEMS.md`.
This document is the design. Every vanilla claim cites `docs/RESEARCH.md` (which cites `file:line`), not the game
binary directly.

## 1. Goal

Add a Warband-style **right-click context menu** to Bannerlord in two places:

1. **Text boxes** — the chat input, search bars and popup text queries: Cut / Copy / Paste / Select all / Clear.
2. **Campaign map** — right-click (Ctrl+right by default) on a party, settlement or terrain to run actions on it.

Non-goals: replacing the vanilla encounter/army/settlement overlays, changing the map bar, multiplayer-specific
menus, and any Harmony patching (the design is pure view/layer attachment).

## 2. Constraints from the research

- The game already ships the menu chrome: `ContextMenuBrushWidget` + `ContextMenuItemWidget` + a row VM + a prefab
  contract (`RESEARCH §1`). Reuse it; do not draw our own menu.
- Text boxes (`EditableTextWidget`) have **no** right-click menu and use left-button-only mouse handling; clipboard is
  keyboard-only (`RESEARCH §2.1`). We must add the trigger and call the protected clipboard methods.
- On the map, a **right-button hold/drag rotates the camera** (`MapCameraView.cs:1005`), but a **quick right-click tap**
  has no vanilla meaning. The menu triggers on a tap and leaves holds to the camera; there is no generic map context
  menu (only the party/settlement overlays, `RESEARCH §3.1`), so we host our own layer on the map.
- A mod can ship `Module/GUI/Prefabs` and `Module/GUI/Brushes`, and custom `Widget` subclasses in an assembly that
  references `TaleWorlds.GauntletUI` are auto-registered (`RESEARCH §4`).

## 3. Architecture

```
src/WarbandContextMenu/
  WarbandContextMenuSubModule.cs     loads config; registers the campaign behaviour (done)
  ContextMenuConfig.cs               config record + tolerant loader (done)
  ContextMenuRules.cs                pure rules for the offline tests (done)
  ContextMenuViewModel.cs            NEW  IsActivated, Items, colour bindings, Activate(items)
  ContextMenuItemViewModel.cs        NEW  Text, IconState, IsEnabled, Hint, Execute()
  ContextMenuLayer.cs                NEW  owns GauntletLayer + LoadMovie(prefab, VM); Open/Close
  WarbandContextMenuBehavior.cs      NEW  CampaignBehaviorBase; attaches the map view, gates by map state
  Map/WarbandMapContextMenuView.cs   NEW  MapView; reads Ctrl+right, picks target, fills items, opens
  Map/MapTargetPicker.cs             NEW  raycast -> MapMenuTarget (party / settlement / terrain)
  Map/MapMenuTarget.cs               NEW  discriminated target + actions it supports
  Map/MapMenuActions.cs              NEW  action registry; world effects via vanilla APIs
  Text/TextBoxMenuHost.cs            NEW  finds the EditableTextWidget under the cursor on any screen
  Text/EditableTextOperations.cs     NEW  cached Cut/Copy/Paste/SelectAll over EditableTextWidget
  Text/WarbandTextBoxMenuView.cs     NEW  MissionView/MissionScreen host for text boxes in missions
Module/
  GUI/Prefabs/WarbandContextMenu.xml NEW  ContextMenuBrushWidget + ListPanel + ItemTemplate
  GUI/Brushes/WarbandContextMenu.xml NEW  optional brushes (else reuse native Scoreboard.ContextMenu.*)
  warbandcontextmenu.json            config (done)
```

### 3.1 Map flow

```mermaid
flowchart TD
    A[CampaignBehaviorBase TickEvent] --> B{MapScreen.Instance and not attached?}
    B -- no --> A
    B -- yes --> C[AddMapView WarbandMapContextMenuView]
    C --> D[CreateLayout: GauntletLayer + LoadMovie]
    D --> E[OnMapScreenUpdate each frame]
    E --> F{MapEnabled and right released as a tap and no vanilla overlay?}
    F -- no --> E
    F -- yes --> G[MapTargetPicker raycast under cursor]
    G --> H[Build items for party / settlement / terrain]
    H --> I[ContextMenuLayer.Open items at cursor]
    I --> J{Item clicked or Exit / click elsewhere}
    J -- item --> K[MapMenuActions.Execute]
    J -- close --> E
```

### 3.2 Text-box flow

Implementation (done, in-game unverified): `Text/TextBoxContextMenuController.cs` (ticked from
`WarbandContextMenuSubModule.OnApplicationTick`, finds the text box under the cursor on the top screen's Gauntlet
layers), `Text/EditableTextOperations.cs` (cached reflection over the protected clipboard methods, selection captured
at open), `ContextMenuLayer.cs` (order 15400, above the chat log at 15300) and the prefab. Items: **Cut, Copy, Paste,
Select all, Clear**, with enablement from the captured selection, the clipboard and the text.

```mermaid
flowchart TD
    A[Host view tick] --> B{TextBoxEnabled and Right pressed?}
    B -- no --> A
    B -- yes --> C[TextBoxMenuHost: HoveredWidget / FocusedWidget -> EditableTextWidget]
    C --> D{found and not obfuscated?}
    D -- no --> A
    D -- yes --> E[EditableTextOperations snapshot selection]
    E --> F[ContextMenuLayer.Open Cut/Copy/Paste/Select all/Clear]
    F --> G{Item clicked}
    G -- yes --> H[EditableTextOperations applies it]
    G -- close --> A
```

### 3.3 Menu component reuse

`ContextMenuLayer` wraps the vanilla contract so both surfaces share it:

- Creates one `GauntletLayer` and calls `LoadMovie("WarbandContextMenu", viewModel)`.
- The prefab is the shape in `RESEARCH §1.2` with `IsActivated="@IsActivated"`,
  `ActionListPanel.DataSource="{Items}"`, and rows bound through `ContextMenuItemViewModel`.
- `Open(items, screenPosition)`: replace `Items`, then `IsActivated = false; IsActivated = true;` so
  `ContextMenuBrushWidget` re-reads the mouse position (`RESEARCH §1.4`). The widget positions and auto-closes itself
  (click elsewhere, scroll, item click, `Exit`). The layer **must** call
  `InputRestrictions.SetInputRestrictions(true, InputUsageMask.All)` while open, or `ScreenManager` never routes the
  mouse to it (a fresh layer has `InputUsageMask.Invalid`, `RESEARCH §4`); reset it when closed.
- Closing is enforced by the controller too: Escape, or a left/right click whose cursor is not over the menu
  (`EventManager.HoveredWidget == null`), calls `Close()`.
- Hover is red because the row `ButtonWidget` is the parent of the label with `UpdateChildrenStates="true"`, and the
  text brush's `Hovered` style is red. Menu colours are currently defined in `Module/GUI/Brushes/WarbandContextMenu.xml`;
  the `colors.*` config keys are reserved for a later item.
- `ContextMenuItemViewModel : ViewModel` (from `TaleWorlds.Library`) mirrors `StringPairItemWithActionVM`
  (`Definition`, `Value`, `IsEnabled`, `Hint`) but stays local, so the mod does not add a
  `TaleWorlds.Core.ViewModelCollection` reference and can add a per-item `Action`.

## 4. Decisions

| Decision | Choice | Why |
|---|---|---|
| Menu chrome | Vanilla `ContextMenuBrushWidget` prefab | Proven, gamepad-aware, already themed (`RESEARCH §1`) |
| Map trigger | **Right-click tap** (hold/drag = camera) | A hold rotates the camera (`RESEARCH §3.6`); a tap is free |
| Text-box trigger | Right-click over the text box | No vanilla use of right-click there |
| Map host | Custom `MapView` via `MapScreen.AddMapView<T>()` | Public API; mirrors `GauntletMapOverlayView` |
| Text-box host | Overlay layer + widget lookup | Works on vanilla text boxes without replacing prefabs |
| Row VM | Mod-local `ContextMenuItemViewModel` | Avoid an extra assembly reference; supports actions |
| Config | `ContextMenuConfig` + JSON (done) | Same pattern as the sibling repos |

## 5. Configuration

`Module/warbandcontextmenu.json`, parsed into `ContextMenuConfig` at `OnSubModuleLoad`, defaults in
`ContextMenuConfig`, offline test keeps the file in sync.

| Key | Default | Meaning |
|---|---|---|
| `mapEnabled` | true | Map menu on/off |
| `textBoxEnabled` | true | Text-box menu on/off |
| `inventoryEnabled` | true | Inventory / trade item menu |
| `saveLoadEnabled` | true | Save / load row menu |
| `portraitsEnabled` | true | Game-menu overlay portrait menu |
| `mapRequiresCtrl` | false | Also require Ctrl with the tap (extra modifier) |
| `mapTapMaxMilliseconds` | 250 | Longest press that still counts as a tap (50..2000) |
| `mapTapMaxMovementPixels` | 6 | Largest cursor movement that still counts as a tap (0..200) |
| `colors.background` | `#000000E6` | Menu background |
| `colors.text` | `#F4E1C4FF` | Item text |
| `colors.textHover` | `#FFFFFFFF` | Hovered item text |
| `colors.textDisabled` | `#8A8A8AFF` | Disabled item text |

## 6. Gating matrix

Open a menu only when **all** hold:

| Check | Map menu | Text-box menu |
|---|---|---|
| Config enabled | `mapEnabled` | `textBoxEnabled` |
| Trigger | right **tap** (≤ 250 ms and ≤ 6 px by default); a hold/drag is the camera | right-click |
| Target exists | raycast hit **or** valid terrain | `EditableTextWidget` under cursor |
| No vanilla overlay | `!MapScreen.IsOverlayContextMenuEnabled` | n/a |
| No blocking screen | `!IsInMenu`, `!IsInArmyManagement`, `!IsMapCheatsActive`, `!IsMapIncidentActive`, `!IsMarriageOfferPopupActive`, `!IsHeirSelectionPopupActive` | n/a |
| Not obfuscated | n/a | `!IsObfuscationEnabled` |
| Modifier | `!mapRequiresCtrl || Ctrl down` (off by default) | none |

## 7. Testing strategy

- **Offline** (`dotnet test tests/WarbandContextMenu.Tests`): config parsing, defaults, colour normalisation, surface
  gating (`ContextMenuRules.IsEnabled`). Already 9 tests passing on the scaffold.
- **In-game** (`tools\Invoke-ContextMenuTest.cmd`, `docs/TESTING.md`): one campaign, then drive the map:
  - `harness_loaded` (done): submodule loads, one DLL from our module, config read with 0 warnings.
  - `map_menu_opens`: map ready, Ctrl+right opens the menu with expected items for a known party.
  - `map_menu_executes`: choosing an item runs the action (assert the world change).
  - `textbox_menu`: focus the chat input, open the text-box menu, Paste/Select all changes `RealText`.
  - `gating`: `mapEnabled=false` / `textBoxEnabled=false` hide the menu; a vanilla overlay blocks it.
- Test seams (internal, `InternalsVisibleTo WarbandContextMenuTests`): `ContextMenuLayer.LastOpened`,
  `WarbandMapContextMenuView.OpenForTest(target, screenPos)`, `MapMenuActions.Executed`,
  `EditableTextOperations.LastApplied`. The harness calls these on the main thread instead of synthesising mouse
  input, the same way the sibling repos expose read-only seams.

## 8. Phases

1. **Spike (WCM-010/012)** — confirm the map host, prefab load, and a public way to resolve the entity under the
   cursor. No player-facing behaviour until this is proven.
2. **Map MVP (WCM-011/013)** — menu component, target picker, actions for party/settlement/terrain.
3. **Text boxes (WCM-020/021)** — host + operations, chat first, then search/popup boxes.
4. **Gating/config/polish (WCM-030/031)**.
5. **Tests + docs (WCM-040/041/050)**.

## 9. Risks

- **Entity under cursor** — `MapScreen.CurrentVisualOfTooltip` is private; a custom raycast is likely but unproven
  (`RESEARCH §3.5`). This is the top risk; do it first.
- **Input passthrough** — a Gauntlet layer may eat right-click before the scene layer. Mitigate by only enabling the
  menu layer's hit-testing while open, or by reading `Input` globally in `OnMapScreenUpdate`.
- **Prefab/brush resolution** across modules (unverified) — fall back to shipping our own brushes.
- **Version drift** — the indexed tree is newer than 1.5.7 in places; re-verify signatures against the installed
  build before each release.
- **Non-English** — item text should be `TextObject` ids so translations can override them.
