# WarbandContextMenu automated testing

Two layers, like the sibling repos (`WarbandKillFeed`, `Ironflesh`).

## 1. Two layers

| Layer | What | Command |
|---|---|---|
| 1. Offline | `ContextMenuConfig` parsing, defaults, colour normalisation, surface gating, and the shipped JSON in sync with `ContextMenuConfig` | `dotnet test tests/WarbandContextMenu.Tests` |
| 2. In game | the real mod loaded from its module folder, then (planned) the map menu and text-box menu driven in a campaign | `tools\Invoke-ContextMenuTest.cmd` |

Current state (2026-12-03): layer 1 passes 19/19. Layer 2 has `harness_loaded` at the main menu plus nine
end-to-end campaign tests (§4) that drive the game with **real OS mouse and keyboard input** (`SendInput`), because
the main risk, the menu taking the right-button release away from vanilla widgets, cannot be shown by calling
methods directly.

## 2. Running layer 2

```powershell
# full run: unit tests, build, deploy both modules, launch, collect, restore
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-ContextMenuTest.ps1
# a subset
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-ContextMenuTest.ps1 -Tests harness_loaded
# show the plan without writing, building, deploying or launching anything
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-ContextMenuTest.ps1 -DryRun -SkipBuild -SkipUnitTests
# after a runner that died without its finally block
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-ContextMenuTest.ps1 -RestorePending
```

Other parameters: `-TimeoutMinutes` (default 30), `-GameDir`, `-Configuration Debug|Release`, `-SkipBuild`,
`-SkipUnitTests`, `-KeepTestModule`.

**Before a run:** close Bannerlord, start Steam, and close memory-hungry programs. The run takes the screen
(1280x720 window) for several minutes and **moves the real mouse and presses keys** in the game window: do not touch
the mouse or switch windows until it finishes.

**What the script touches:**
- `Modules\WarbandContextMenu` (redeployed) and `Modules\WarbandContextMenuTests` (created, removed afterwards).
- `Documents\Mount and Blade II Bannerlord\Game Saves\wcm_test_<run id>.sav`: written and deleted by
  `saveload_textbox_delete`; the script removes it in `finally` if it is still there. No other save is touched.
- The Windows clipboard: set to `wcmpaste` for the paste check and restored afterwards.
- `Documents\Mount and Blade II Bannerlord\Configs\BannerlordConfig.txt` (`AutoSaveInterval=-1`) and
  `engine_config.txt` (`display_mode = 1`). Both are backed up into the run folder and always restored in `finally`;
  `out/test-runs/pending-restore.txt` marks an unfinished restore.
- Nothing else: no saves, no workshop or DADG files.

**Launch:** `WarbandContextMenu` after Native, then `WarbandContextMenuTests`, from `bin\Win64_Shipping_Client`, with
`WARBANDCONTEXTMENU_TEST_JOB=<run>\job.txt`. Load order is the command-line order.

**Results:** `out/test-runs/<yyyyMMdd-HHmmss>/` holds `job.txt`, `results.jsonl` (one JSON object per line: `result`,
`info`, `fail`, `stage`, `summary`), `done.txt` (`PASS`/`FAIL`), `harness.log`, `summary.txt`, the config backups, and
copies of the run's `rgl_log`, `rgl_log_errors`, `watchdog_log` and new crash dumps. Exit code 0 = pass, 1 = test
failures, 2 = incomplete (timeout, crash, no summary, preflight or harness error), 3 = build or unit-test failure.

## 3. The test module

`tests/WarbandContextMenuTests` (net472, game references `Private=false`, `ProjectReference` to the mod with
`Private=false`, so only `WarbandContextMenuTests.dll` is deployed). Without `WARBANDCONTEXTMENU_TEST_JOB` it does
nothing.

- `src/Runner/`: job file, JSON-lines writer, step runner (per-frame steps with timeouts, setup groups, per-test
  cleanup, summary and done marker). Ported from Ironflesh/WarbandKillFeed.
- `src/Driver/MenuDriver.cs`, `CreationDriver.cs`: ported campaign navigation (main menu → new campaign → scripted
  character creation). Used to reach the map for the planned map tests.
- `src/Driver/InputDriver.cs`: real input. `SetCursorPos` + `SendInput` for buttons and keys. `Calibrate` moves the
  cursor to two screen points and fits screen = scale x game + offset for both the Gauntlet space
  (`EventManager.MousePosition`) and the pixel space (`Input.MousePositionPixel`, used for `MBWindowManager.WorldToScreen`
  projections of map entities), so window position, borders and DPI do not matter.
- `src/Tests/`: `HarnessLoadedTest`, `MapMenuTests.cs`, `ScreenMenuTests.cs`, helpers in `MenuKit.cs`.

**Test seams** (internal, `InternalsVisibleTo WarbandContextMenuTests`): `ContextMenuHost.Instance`, `IsOpen`,
`LastRequest` (surface, rows, target), `OpenCount`, `RowButtons()` (the row widgets, to click them) and `Close()`.
Tests find vanilla widgets by walking the layers and resolving them with `BoundViewModel`.

**Options changed in memory only, never saved:** `BannerlordConfig.StopGameOnFocusLost = false`.

## 4. Tests (WORKITEMS WCM-041)

| Test | Setup | Checks |
|---|---|---|
| `harness_loaded` | menu | submodule loaded; host registered; one `WarbandContextMenu.dll` from `Modules\WarbandContextMenu`; config read with 0 warnings |
| `input_calibration` | campaign | the game follows the OS cursor; host layer is in `ScreenManager.SortedLayers` |
| `map_terrain_go` | campaign | right tap on empty terrain opens "Go to here"; clicking it gives a `GoToPoint` order |
| `map_hold_no_menu` | campaign | holding the right button 0.7 s (camera rotate) opens nothing |
| `map_click_outside` | campaign | a left click outside an open map menu closes it and issues no move order |
| `map_party_follow` | campaign | right tap on a party: Follow gives `EscortParty` on it; the next menu shows Stop following, which ends it |
| `map_settlement` | campaign | right-click on the town nameplate opens our menu and **not** the vanilla encyclopedia; Mark/Unmark toggles the tracker; Open in encyclopedia opens it; right tap on the 3D town + Go to here gives `GoToSettlement` |
| `town_portraits` | campaign (in the nearest town) | right-click a hero portrait opens Talk/Visit/Open in encyclopedia and **not** the vanilla encyclopedia or popup; Escape closes only the menu; Open in encyclopedia works; Talk starts a conversation |
| `inventory_trade` | campaign (town trade screen) | right-click a merchant row (8 rows, no concept page); Buy +1, Buy x10 +10, Sell -1, Sell all to 0 with the merchant getting it all; Escape closes only the menu; an equipped item has 3 rows; all trades reset at the end |
| `saveload_textbox_delete` | campaign | search box: Paste inserts the clipboard, Clear empties it; our test save: Load/Delete/Open save folder, Delete + vanilla confirmation removes the file |

Not automated: the loading-freeze crash (WCM-023), Visit (opens a scene), Open save folder (opens Explorer).

## 5. Not covered

Tournaments, sieges, photo mode, a non-English game language, and multiplayer. Text boxes on screens other than the
map/mission (encyclopedia, inventory) are planned for a later item (WCM-022).
