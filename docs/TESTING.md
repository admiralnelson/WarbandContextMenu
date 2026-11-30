# WarbandContextMenu automated testing

Two layers, like the sibling repos (`WarbandKillFeed`, `Ironflesh`).

## 1. Two layers

| Layer | What | Command |
|---|---|---|
| 1. Offline | `ContextMenuConfig` parsing, defaults, colour normalisation, surface gating, and the shipped JSON in sync with `ContextMenuConfig` | `dotnet test tests/WarbandContextMenu.Tests` |
| 2. In game | the real mod loaded from its module folder, then (planned) the map menu and text-box menu driven in a campaign | `tools\Invoke-ContextMenuTest.cmd` |

Current state (2026-11-30): layer 1 passes 12/12; layer 2 has one test, `harness_loaded`, that proves the mod loaded,
only one DLL is loaded, it came from `Modules\WarbandContextMenu`, and the config was read with 0 warnings. The
text-box menu is implemented and passed a manual smoke test (it rendered on the encyclopedia search bar); an early
build's clicks passed through because the layer had no `InputUsageMask`, which is fixed and awaiting retest. There is
**no automated in-game test yet** (WCM-041).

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
(1280x720 window) for a couple of minutes.

**What the script touches:**
- `Modules\WarbandContextMenu` (redeployed) and `Modules\WarbandContextMenuTests` (created, removed afterwards).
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
- `src/Tests/`: `HarnessLoadedTest` (done); `map_menu_*`, `textbox_menu`, `gating` are planned (WORKITEMS WCM-041).

**Test seams** (internal, `InternalsVisibleTo WarbandContextMenuTests`): the plan is for the map view and the
text-box operations to expose read-only state (`LastOpened`, `LastApplied`, `Executed`) and a test-only
`OpenForTest(...)`, so the harness can assert behaviour on the main thread without synthesising mouse input
(`PLAN §7`). None of these exist yet.

**Options changed in memory only, never saved:** `BannerlordConfig.StopGameOnFocusLost = false`.

## 4. Planned tests (WORKITEMS WCM-041)

| Test | Setup | Checks |
|---|---|---|
| `harness_loaded` | menu | submodule loaded; one `WarbandContextMenu.dll` from `Modules\WarbandContextMenu`; config read with 0 warnings |
| `map_menu_opens` | campaign | a right-click tap on a known party opens the menu with the expected items; a hold rotates the camera and does not |
| `map_menu_executes` | campaign | choosing an item performs the world change |
| `textbox_menu` | campaign | focus the chat input, open the menu, Paste / Select all changes `RealText` |
| `gating` | campaign | `mapEnabled`/`textBoxEnabled` off hides the menu; a vanilla overlay blocks it |

## 5. Not covered

Tournaments, sieges, photo mode, a non-English game language, and multiplayer. Text boxes on screens other than the
map/mission (encyclopedia, inventory) are planned for a later item (WCM-022).
