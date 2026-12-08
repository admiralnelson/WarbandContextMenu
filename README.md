# WarbandContextMenu

A Bannerlord **1.5.7** singleplayer mod that adds a Warband-style **right-click context menu** in two places:

1. **Text boxes** — Cut / Copy / Paste / Select all / Clear on the chat input, search bars and popup text queries.
2. **Campaign map** — right-click (Ctrl+right by default) on a party, settlement or terrain to run actions on it.

The menu reuses the game's own Gauntlet context-menu chrome (`ContextMenuBrushWidget`) so it looks like the vanilla
menus; see `docs/RESEARCH.md` for the decompiled-code evidence.

## Status

- The project scaffold is cloned from `WarbandKillFeed` and builds with **0 warnings**.
- The 12 offline tests in `tests/WarbandContextMenu.Tests` pass.
- The **text-box menu is implemented**: right-click a chat/search/popup text box to get **Cut / Copy / Paste / Select
  all / Clear**. It is not yet verified in game.
- The in-game harness runs `harness_loaded` (mod loaded from its own module, config read cleanly); a text-box test is
  planned.
- The campaign map menu is **not implemented yet**; the design and backlog are in `docs/PLAN.md` and
  `docs/WORKITEMS.md`.

## Build and install

Requirements: .NET SDK (any recent one; it builds net472) and Bannerlord at
`D:\steam\steamapps\common\Mount & Blade II Bannerlord`. To use another path, set `BANNERLORD_DIR` or pass `-GameDir`.

```powershell
.\deploy.ps1                    # build, then copy Module\ to <Game>\Modules\WarbandContextMenu
.\deploy.ps1 -DryRun            # show what would happen
.\deploy.ps1 -Action Uninstall
dotnet test tests\WarbandContextMenu.Tests
tools\Invoke-ContextMenuTest.cmd   # in-game tests: launches Bannerlord (docs/TESTING.md)
```

Then enable **Warband Context Menu** in the launcher, below Native, SandBox and any other mods.

## Settings

Edit `Modules\WarbandContextMenu\warbandcontextmenu.json`, then restart the game:

| Key | Default | Meaning |
|---|---|---|
| `mapEnabled` | true | Right-click menu on the campaign map |
| `textBoxEnabled` | true | Right-click menu in text boxes |
| `mapRequiresCtrl` | false | Also require Ctrl with the map tap |
| `mapTapMaxMilliseconds` | 250 | Longest press that still counts as a tap (longer = camera rotate) |
| `mapTapMaxMovementPixels` | 6 | Largest cursor move that still counts as a tap (more = camera rotate) |
| `colors.*` | see `docs/PLAN.md §5` | Menu background and text colours |

## Docs

- `docs/RESEARCH.md` — what the game does (text boxes, campaign map, Gauntlet menu widget), with citations.
- `docs/PLAN.md` — architecture, decisions, config, gating, testing, phases.
- `docs/WORKITEMS.md` — the backlog with acceptance criteria.
- `docs/TESTING.md` — the two test layers and how to run them.

## License

[WTFPL](LICENSE). Mount & Blade II: Bannerlord and its assets belong to TaleWorlds; this repository contains
none of them.
