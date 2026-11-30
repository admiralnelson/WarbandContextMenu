# Context menu research: text boxes and the campaign map

Status (2026-11-30): research complete enough to plan. Every claim below cites the indexed decompiled code or a
vanilla prefab. Paths without a prefix are under `D:\Reverse Engineer\Bannerlord-RE\out\decompiled\`; prefab paths are
under the game's `Modules\...\GUI\...`. **Anything marked (unverified) has not been checked in game or against the
1.5.7 binaries.** The indexed tree also contains newer DLC types (`NavalDLC.View.Map.NavalMapScreen`), so treat exact
signatures as "verify against the installed build" before relying on them.

Method: the `bannerlord-re` MCP (`search_symbols`, `source`, `type_info`, `hooks`) plus `grep` over the decompiled tree
and the game `Modules` folder. No game files were modified.

## 0. What "context menu" means here

The two surfaces have nothing in common in vanilla:

| Surface | Vanilla mechanism | Reusable menu widget? |
|---|---|---|
| Text box | `EditableTextWidget` with keyboard copy/paste only; no right-click menu | No |
| Campaign map | Click a party/settlement opens an *overlay* (`EncounterMenuOverlayVM`, `ArmyMenuOverlayVM`, `SettlementMenuOverlayVM`); the right mouse button rotates the camera | `ContextMenuBrushWidget` exists, but vanilla only uses it in multiplayer/lobby UI |

So the mod needs its own menu chrome, built from the vanilla **`ContextMenuBrushWidget`** primitive, hosted in a
`GauntletLayer` on each surface. The map's "context menu" is *not* the vanilla overlay; reusing that overlay is a
separate, much more coupled option (§3.3 option B).

## 1. The reusable Gauntlet context-menu primitive

### 1.1 Widgets

- **`ContextMenuBrushWidget`** — `TaleWorlds.MountAndBlade.GauntletUI.Widgets/.../ContextMenuBrushWidget.cs:10`.
  - `IsActivated` (`:68-83`) toggles `Activate()` / `Deactivate()`.
  - `ActionListPanel` (`:86-98`) is a `ListPanel`; newly added/removed children are tracked and their
    `ActionButtonWidget.ClickEventHandlers` get `OnAnyAction` (`:143-153`, `:234-239`).
  - `ScrollPanelToWatch` (`:100-112`) closes the menu on scroll (`OnScrollOfContextItem`, `:217-220`).
  - `CustomLateUpdate` (`:122-141`) runs every frame: if visible but no longer recursively visible, or the user
    clicked another widget, it deactivates; on the activation frame it positions itself from the mouse.
  - `DetermineMenuPositionFromMousePosition` (`:241-250`) places the menu at the cursor, flipping to the left/above
    when the cursor is in the bottom-right half, and `HorizontalPadding`/`VerticalPadding` (`:36-38`) offset it.
  - Gamepad navigation is added/removed on activate/deactivate (`:179-215`).
- **`ContextMenuItemWidget`** — `.../ContextMenuItemWidget.cs:6`.
  - `TypeIconWidget`, `ActionButtonWidget`, `TypeIconState`, `CanBeUsed` (`:16-33`).
  - `CanBeUsed = false` dims the row to 50% (`RefreshState`, `:52-60`).
  - On first late update it registers brush states on the icon and applies `TypeIconState` (`:40-50`).
- **`StringPairItemWithActionVM`** — `TaleWorlds.Core.ViewModelCollection/.../Generic/StringPairItemWithActionVM.cs:7`.
  - Fields `Identifier`, `Definition` (row text), `Value` (icon state), `IsEnabled`, `Hint`, and
    `ExecuteAction()` → `_onExecute(Identifier)` (`:73-86`).
  - This is the row VM the vanilla prefabs bind to. Reusing it needs a reference to
    `TaleWorlds.Core.ViewModelCollection.dll`; a mod-local VM is an alternative (§4).

### 1.2 Prefab contract (copy this shape)

`Modules/Multiplayer/GUI/Prefabs/Scoreboard/MultiplayerScoreboard.xml:221-240`:

```xml
<ContextMenuBrushWidget WidthSizePolicy="CoverChildren" HeightSizePolicy="CoverChildren"
    ScrollPanelToWatch="..\ScrollablePanel" IsActivated="@IsPlayerActionsActive" IsVisible="false"
    ActionListPanel="ActionListPanel" Brush="Scoreboard.ContextMenu.Background">
  <Children>
    <ListPanel Id="ActionListPanel" DataSource="{PlayerActionList}" ...>
      <ItemTemplate>
        <ContextMenuItemWidget ... TypeIconWidget="TypeIconWidget"
            ActionButtonWidget="ButtonDimensionsSyncWidget\ActionButtonWidget"
            TypeIconState="@Value" CanBeUsed="@IsEnabled">
          <Children>
            <BrushWidget Id="TypeIconWidget" Brush="Scoreboard.ContextMenu.Icon" .../>
            <TextWidget Text="@Definition" Brush="Scoreboard.ContextMenu.ItemText" .../>
            <DimensionSyncWidget Id="ButtonDimensionsSyncWidget" ...>
              <Children>
                <HintWidget DataSource="{Hint}" Command.HoverBegin="ExecuteBeginHint" .../>
                <ButtonWidget Id="ActionButtonWidget" Command.Click="ExecuteAction" .../>
              </Children>
            </DimensionSyncWidget>
          </Children>
        </ContextMenuItemWidget>
      </ItemTemplate>
    </ListPanel>
  </Children>
</ContextMenuBrushWidget>
```

Key bindings: `IsActivated` (a bool on the VM), `ActionListPanel.DataSource` = a list on the VM, row `@Definition`,
`@Value`, `@IsEnabled`, `{Hint}`. `Lobby.Clan.Roster.xml:114-133` uses the identical shape.

### 1.3 Brushes

`Modules/Native/GUI/Brushes/Scoreboard.xml`:
- `Scoreboard.ContextMenu.Background` (`:232`) — `BlankWhiteSquare_9`, `#000000FF`, alpha 0.9.
- `Scoreboard.ContextMenu.Icon` (`:255`) — a brush with one hidden layer per icon state (`MuteVoice`, `Report`, …).
- `Scoreboard.ContextMenu.ItemText` (`:602`) — `FiraSansExtraCondensed-Regular`, `#F4E1C4`, hover 30 px.

These are global native brushes; a mod prefab can reference them or ship its own under `Module/GUI/Brushes`
**(unverified: confirm a mod brush name resolves without a native collision)**.

### 1.4 How the list is activated

`MissionScoreboardVM` fills `PlayerActionList` (`MBBindingList<StringPairItemWithActionVM>`) in
`ExecutePopulateActionList` (`.../Scoreboard/MissionScoreboardVM.cs:502-565`), then forces a re-activation:

```csharp
if (PlayerActionList.Count > 0) { IsPlayerActionsActive = false; IsPlayerActionsActive = true; }
```

(`:563-566`). The off→on toggle makes `ContextMenuBrushWidget` re-read the mouse position and re-show at the cursor
(`IsActivated` setter → `Activate` → `_isActivatedThisFrame`). This is the pattern to copy: **repopulate the list, then
toggle `IsActivated` off/on to reopen at the cursor.**

## 2. Text-box context menu

### 2.1 What vanilla does

- **`EditableTextWidget`** — `TaleWorlds.GauntletUI/.../BaseTypes/EditableTextWidget.cs:13`.
  - `RealText` (public, `:93-107`), `Text` (public, `:123`), `MaxLength` (`:74`).
  - Protected `_editableText` (`TaleWorlds.TwoDimension.EditableText`, `:40`).
  - Keyboard shortcuts only, in `HandleInput` (`:316`): Ctrl+A/C/X/V at `:413-427`, using
    `CopyText(begin,end)` (`:294-307`), `PasteText()` (`:309-314`), `DeleteText` (`:281`).
  - Mouse handling is **left-button only**: `OnMousePressed` (`:589`), `OnMouseReleased` (`:598`). There is no
    right-click handling and no context menu.
- **`EditableText`** (TwoDimension) — `TaleWorlds.TwoDimension/.../EditableText.cs:7`: `CursorPosition` (`:21`),
  `SelectedTextBegin`/`SelectedTextEnd` (`:27-29`), `VisibleText` (`:33`), and methods `SelectAll`, `BeginSelection`,
  `IsAnySelected`, `ResetSelected`, `IsCursorVisible`, `BlinkCursor`.
- **Chat input**: `ChatLogWidget` holds `_textInputWidget` of type `EditableTextWidget` (`Chat/ChatLogWidget.cs`,
  field `_textInputWidget`). Prefab `Modules/Native/GUI/Prefabs/SPChatLog.xml` declares the `ChatLogWidget` and points
  `TextInputWidget="MainHolder\Content\ChatInputParent\ChatInputWidget"`.
- Other text boxes: `EncyclopediaSearchBarBrushWidget` (`_searchInputWidget`), `TextQueryParentWidget` (popup text
  query, `_editableTextWidget`).

So every vanilla text box is an `EditableTextWidget` with the same clipboard API, but no menu.

### 2.2 What the mod needs

1. Detect a right-click over the text box (or Ctrl+right, to avoid clashing with in-game bindings).
2. Show a menu at the cursor with **Cut / Copy / Paste / Select all** (and maybe **Clear**).
3. Apply the operation to the same widget: `CopyText(SelectedTextBegin, SelectedTextEnd)`, `PasteText()`,
   `SelectAll()`; Cut = copy + `DeleteText(SelectedTextBegin, SelectedTextEnd)`.
4. Leave focus and typing untouched; never copy from an obfuscated (password) field.

### 2.3 Implementation options

**Option A — subclass the widget (works only for prefabs we own).**
`WidgetInfo.CollectWidgetTypes` (`TaleWorlds.GauntletUI/.../WidgetInfo.cs:66-79`) scans every assembly in the
AppDomain that **references `TaleWorlds.GauntletUI`** and registers each `Widget` subclass by `Type.Name`. A class
`WarbandContextMenuTextBox : EditableTextWidget` in this mod is therefore usable as an XML element named
`WarbandContextMenuTextBox`, and it can expose public `CutSelection()`, `CopySelection()`, `PasteClipboard()`,
`SelectAll()` wrapping the protected members. This is clean, but only affects prefabs we author; it cannot attach to
the vanilla chat box without replacing `SPChatLog.xml` (duplicate prefab names are rejected, `WidgetFactory.cs:75-96`).

**Option B — external overlay layer (recommended for vanilla text boxes).**
A `GauntletLayer` on the current screen watches for a right-click, finds the target widget with
`EventManager.HoveredWidget` / `EventManager.FocusedWidget`
(`TaleWorlds.GauntletUI/.../EventManager.cs:109-133`), walks up to the first `EditableTextWidget`, then invokes the
protected operations via cached `MethodInfo` reflection (or a thin subclass seam if we own the widget). This works on
vanilla chat/search/popup text boxes without touching their prefabs. The lookup must be cached once; reflection per
click is fine but a cached delegate is better.

**Recommendation:** Option B for vanilla widgets; Option A for any prefab the mod ships. Both share one
`TextBoxMenuTarget` abstraction (§4).

### 2.4 Pitfalls

- Gauntlet normally consumes right-click inside widgets (`Command.AlternateClick`); a plain `OnMousePressed` override
  only sees events that reach the widget. Reading the global `Input.IsKeyPressed(InputKey.RightMouseButton)` (value
  **225**, see §3.1) in a screen tick is the reliable trigger.
- Opening the menu must not blur the text box, or the cursor selection is reset (`OnLoseFocus`, `:438-447`).
- Obfuscated fields (`IsObfuscationEnabled`) must disable Cut/Copy.
- Clipboard is global: `Input.GetClipboardText()` / `Input.SetClipboardText()` (`EditableTextWidget.cs:305,311`).
- **Layer order matters.** The chat log lives in a `GauntletLayer` with order **15300**
  (`TaleWorlds.MountAndBlade.GauntletUI/.../GauntletChatLogView.cs:54`), while the map bar and overlays use
  100–202. An overlay menu over the chat must therefore use an order above 15300; the mod uses **15400** (still
  below the debug/telemetry overlays at 30000+).

## 3. Campaign map context menu

### 3.1 What vanilla does

- **`MapScreen`** — `SandBox.View/.../Map/MapScreen.cs:44`; `Instance` (`:253`).
  - Raw mouse buttons are read directly: left **224**, right **225**, middle **226** in
    `GetMouseInputState` (`:1499-1514`).
  - Those values are passed to `MapCameraView` (`:1054-1058`), and **right mouse rotates the camera**:
    `MapCameraView.cs:1005-1007` adds `CameraBearingVelocity` from `RightMouseButtonDown` and `MouseMoveX`.
  - Left click moves/interacts via `HandleLeftMouseButtonClick` (`:1557-1652`) and the `MapClick` hotkey
    (`IsMapClickPressed`, `:1517`).
- **The "overlay context menu"**: clicking a party/settlement generates game-menu overlays, not a `ContextMenuBrushWidget`:
  - `GauntletMenuOverlayBaseView` (`SandBox.GauntletUI/.../Menu/GauntletMenuOverlayBaseView.cs`) loads
    `EncounterOverlay` / `SettlementOverlay` and toggles `MapScreen.SetIsOverlayContextMenuActive`.
  - `GauntletMapOverlayView` (`SandBox.GauntletUI/.../Map/GauntletMapOverlayView.cs:16`) is
    `[OverrideView(typeof(MapOverlayView))]` and loads `ArmyOverlay`.
  - `MapScreen.IsOverlayContextMenuEnabled` (`:333`) gates map input (`:1212`, `:1758`, `:1761`).
  - The party button that opens the overlay is `GameMenuPartyItemButtonWidget`, used in
    `Modules/SandBox/GUI/Prefabs/Map/GameMenuPartyItem.xml:14` with `Command.Click="ExecuteSetAsContextMenuItem"`.
- **Map views**: `MapScreen.AddMapView<T>()` (`:518-529`) is public and delegates to
  `SandBoxViewCreator.CreateMapView<T>` (`SandBox.View/.../SandBoxViewCreator.cs:104+`), which resolves
  `[OverrideView]` types collected from assemblies referencing `ViewCreatorModule` (`:27-60`).
  `MapViewsContainer` (`SandBox.View/.../Map/MapViewsContainer.cs`) has `Add`, `Remove`, `GetMapViewWithType<T>`.
- **`MapView` lifecycle** — `SandBox.View/.../Map/MapView.cs`: `CreateLayout`, `OnMapScreenUpdate(float)`,
  `OnMapTerrainClick`, `OnHourlyTick`, `OnFinalize`, `MapScreen`/`MapState` properties.

### 3.2 What the mod needs

A right-click menu at the cursor that lists actions for whatever is under it:

- a party (talk, attack, follow, open encyclopedia, …),
- a settlement (enter, besiege, open, …),
- empty terrain (set move target, create waypoint, …).

The menu is our own `GauntletLayer` + `ContextMenuBrushWidget`; the actions call vanilla APIs
(`PlayerEncounter`, `MobileParty.SetMoveGoToPoint`, `Campaign.Current.ConversationManager`, …).

### 3.3 Implementation options

**Option A — custom `MapView` (recommended).**
Add a `MapView` subclass that in `CreateLayout` creates a `GauntletLayer` and loads our context-menu prefab, then in
`OnMapScreenUpdate` reads the right mouse + Ctrl and opens the menu. This mirrors `GauntletMapOverlayView.CreateLayout`
(`:44-67`: `new GauntletLayer("MapArmyOverlay", 201, false)`, `LoadMovie`, `((ScreenBase)MapScreen).AddLayer(Layer)`).
Attach it with `MapScreen.Instance.AddMapView<WarbandMapContextMenuView>()` once the map exists (§3.4), or ship it as
`[OverrideView(typeof(MapOverlayView))]` and let the engine instantiate it when the overlay opens (more coupled).

**Option B — extend the vanilla overlay.**
Override `MapOverlayView`/`GameMenuOverlay` to add a "menu" tab. Very coupled to encounter/army/settlement logic and
does not give a cursor-anchored right-click menu. Not recommended.

**Option C — reuse the map bar time-control context menu.**
`MapTimeControlVM.IsOverlayContextMenuEnabled` (`.../MapBar/MapTimeControlVM.cs:73`) is only a bool gate for the bar;
it is not a generic menu. Not reusable for arbitrary actions.

### 3.4 Attachment and lifecycle

- `MapScreen.AddMapView<T>()` is public (`MapScreen.cs:518`). Call it from a `CampaignBehaviorBase` (registered in
  `OnGameStart`, the Ironflesh pattern) on `CampaignEvents.TickEvent` (`CampaignEvents.TickEvent` exists,
  `IMbEvent<float>`), guarded by `MapScreen.Instance != null` and a "not added yet" flag.
- The view's `OnFinalize` must `RemoveLayer` and release the movie (see `GauntletMapOverlayView.OnFinalize`).
- Suspend/hide the layer on `OnMapConversationStart` (see `GauntletMapOverlayView`, same file).
- Gate opening with the same map-state flags vanilla uses: `IsInMenu`, `IsOverlayContextMenuEnabled`,
  `IsInArmyManagement`, `IsMapCheatsActive`, `IsMapIncidentActive`, `IsMarriageOfferPopupActive`,
  `IsHeirSelectionPopupActive` (`MapScreen.cs:1212`).

### 3.5 Picking the target under the cursor

- `MapScreen.GetCursorIntersectionPoint(ref Vec3, ref Vec3, ref float, ref Vec3, ref PathFaceRecord, ref bool, BodyFlags)`
  (`:1342`) is public and gives the ray/intersection the map itself uses.
- Vanilla resolves the hovered entity through `MapScene.RayCastForClosestEntityOrTerrain` and `MapEntityVisual`
  (`MapScreen.cs:1002`, `:1467`). `SandBoxViewVisualManager.OnMouseClick` (`:1644`) dispatches clicks.
- The currently hovered visual is `MapScreen.CurrentVisualOfTooltip` (private, `:127-129`). **(unverified) there is no
  public "hovered entity" getter**, so target picking likely needs its own raycast: get the ray from
  `GetCursorIntersectionPoint`, then `MapScene.RayCastForClosestEntityOrTerrain` and map the hit `GameEntity` back to a
  `PartyBase`/`Settlement` (the entity cache is used by `MapScreen.InitializeVisuals`/`GetPartyVisual`, `:2717`).
  This is the main spike of the map work (WORKITEMS WCM-010/012).

### 3.6 Input conflicts

- The right mouse button is shared: a **hold (or drag) rotates the camera** (`MapCameraView.cs:1005-1007`), so the
  map menu **must not** take the button away. The mod distinguishes them by timing and movement:
  - press → start tracking `GameTime`/`Environment.TickCount` and the cursor pixel position;
  - release within `MapTapMaxMilliseconds` (default 250) **and** within `MapTapMaxMovementPixels` (default 6) → a
    **tap**, open the menu;
  - longer hold or larger movement → a **camera rotate**, do nothing (vanilla keeps doing its job the whole time).
  - `ContextMenuRules.IsTap` / `ShouldOpenMapMenu` encode this and are offline-tested.
- Because we only observe the press/release (no input capture), camera rotation is unchanged while the menu is not
  open.
- Only while the menu **is** open do we take the input (layer input restrictions / `ScreenManager.TrySetFocus`), and
  we close on `Exit` (`GenericPanelGameKeyCategory` "Exit", as `GauntletMenuOverlayBaseView.OnFrameTick` does).
- `MapRequiresCtrl` defaults to **false** now; setting it true adds Ctrl as an extra modifier for players who want it.
- Do not open while a vanilla overlay context menu is enabled (`IsOverlayContextMenuEnabled`).

## 4. Shared attachment infrastructure

- **`GauntletLayer`** — `TaleWorlds.Engine.GauntletUI/.../GauntletLayer.cs`: ctor `(string name, int order, bool
  shouldClear)` (`:75`), `LoadMovie(string, ViewModel)` (`:109`), `UIContext` (`:25`), `Input`/`InputRestrictions`
  inherited from `ScreenLayer`. `GauntletMapOverlayView` and `GauntletMenuOverlayBaseView` show the exact usage.
- **Prefab discovery** — `UIResourceManager` builds `new WidgetFactory(ResourceDepot, "Prefabs")`
  (`TaleWorlds.Engine.GauntletUI/.../UIResourceManager.cs:125`). `WidgetFactory.Initialize` registers builtin widget
  types by `Type.Name` (`WidgetFactory.cs:50-69`), and `GetPrefabNamesAndPathsFromCurrentPath` scans the depot for
  `.xml` prefabs (duplicate names assert). A mod's `Module/GUI/Prefabs/*.xml` is therefore loadable by `LoadMovie`;
  ship the prefab there.
- **Custom widget classes** — `WidgetInfo` (§2.3) registers any `Widget` subclass in an assembly referencing
  `TaleWorlds.GauntletUI`. This is how `WarbandContextMenuTextBox` becomes an XML element.
- **`EventManager`** — `EventManager.cs`: `FocusedWidget` (`:109`), `HoveredWidget` (`:131`), `MousePosition` (`:241`),
  `PageSize` (`:97`), `Root` (`:107`), `LatestMouseDownWidget`/`LatestMouseAlternateDownWidget` (`:189-239`),
  `AddLateUpdateAction` (`:873`).
- **Screens/layers** — `ScreenBase.Layers` (`MBReadOnlyList<ScreenLayer>`), `AddLayer`/`RemoveLayer`; `ScreenManager.TopScreen`;
  `ScreenManager.TrySetFocus`/`TryLoseFocus`. Observed GauntletLayer orders: map menu/basic 100, map overlay 201,
  map bar/overlay menu 202, army management 300, **chat log 15300** (`GauntletChatLogView.cs:54`), **text-query popup
  19300** (global `GauntletQueryManager`), debug 30000+.
- **Input mask is mandatory for a custom layer.** A `ScreenLayer` starts with `InputRestrictions.InputUsageMask =
  Invalid`, and `ScreenManager` only routes the mouse to a layer whose `InputUsageMask` has `MouseButtons`
  (`ScreenManager.cs:575-610`). A menu layer that does not call
  `InputRestrictions.SetInputRestrictions(true, InputUsageMask.All)` draws correctly but every click passes through,
  hover never updates and outside-clicks are never seen. Reset with `ResetInputRestrictions()` when closed.

## 5. Open questions / unverified

1. Exact 1.5.7 signatures vs the indexed tree (which includes newer DLC types).
2. A public way to get the map entity under the cursor (`CurrentVisualOfTooltip` is private). Likely needs a raycast
   and an entity→`PartyBase`/`Settlement` map; verify `MapScene.RayCastForClosestEntityOrTerrain` is reachable and its
   `GameEntity` carries the entity id used by `MapScreen.InitializeVisuals`.
3. Whether a full-screen Gauntlet layer added to `MapScreen` receives right-click before the scene layer, and how to
   pass the click through when the menu is closed.
4. Cross-module brush resolution for a mod prefab referencing native brushes, and whether to ship our own brushes.
5. Gamepad: `ContextMenuBrushWidget` supports gamepad navigation, but the map right-click has no gamepad equivalent.
6. Localization of item text (`{=id}Text` via `GameTexts`/`TextObject`), and hiding the menu when a conversation or a
   vanilla overlay is open.
7. Text box coverage: which vanilla text boxes are reachable without replacing their prefabs (chat, encyclopedia
   search, popup query verified by type; inventory/party search bars need checking).

## 6. Key references

| Thing | Path |
|---|---|
| `ContextMenuBrushWidget` | `TaleWorlds.MountAndBlade.GauntletUI.Widgets/.../ContextMenuBrushWidget.cs:10` |
| `ContextMenuItemWidget` | `TaleWorlds.MountAndBlade.GauntletUI.Widgets/.../ContextMenuItemWidget.cs:6` |
| Row VM | `TaleWorlds.Core.ViewModelCollection/.../Generic/StringPairItemWithActionVM.cs:7` |
| MP scoreboard prefab | `Modules/Multiplayer/GUI/Prefabs/Scoreboard/MultiplayerScoreboard.xml:221-240` |
| Menu brushes | `Modules/Native/GUI/Brushes/Scoreboard.xml:232,255,602` |
| `EditableTextWidget` | `TaleWorlds.GauntletUI/.../BaseTypes/EditableTextWidget.cs:13` |
| `EditableText` | `TaleWorlds.TwoDimension/.../EditableText.cs:7` |
| Chat prefab | `Modules/Native/GUI/Prefabs/SPChatLog.xml` |
| `MapScreen` | `SandBox.View/.../Map/MapScreen.cs:44` |
| `MapView` / `MapViewsContainer` | `SandBox.View/.../Map/MapView.cs`, `.../MapViewsContainer.cs` |
| `GauntletMapOverlayView` | `SandBox.GauntletUI/.../Map/GauntletMapOverlayView.cs:16` |
| `GauntletMenuOverlayBaseView` | `SandBox.GauntletUI/.../Menu/GauntletMenuOverlayBaseView.cs` |
| `SandBoxViewCreator` | `SandBox.View/.../SandBoxViewCreator.cs:27-60,104+` |
| `WidgetFactory` / `WidgetInfo` | `TaleWorlds.GauntletUI/.../PrefabSystem/WidgetFactory.cs`, `.../WidgetInfo.cs` |
| `GauntletLayer` | `TaleWorlds.Engine.GauntletUI/.../GauntletLayer.cs` |
| `EventManager` | `TaleWorlds.GauntletUI/.../EventManager.cs` |
