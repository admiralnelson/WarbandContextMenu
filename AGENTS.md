# Agent guide: WarbandContextMenu

WarbandContextMenu is a Bannerlord 1.5.7 mod that adds a Warband-style right-click context menu in text boxes and on
the campaign map. Read `docs/RESEARCH.md` first (every vanilla claim cites decompiled code), then `docs/PLAN.md` and
`docs/WORKITEMS.md`.

## Where the game knowledge lives

The sibling repo `D:\Reverse Engineer\Bannerlord-RE` indexes the game. Its MCP server **`bannerlord-re`** answers
questions about game code, XML and Gauntlet prefabs: `search_symbols`, `source`, `callers`, `callees`, `hierarchy`,
`type_info`, `ui`, `where_attribute`, `sql`. Use it, or grep, before guessing an API.

- Decompiled game C#: `D:\Reverse Engineer\Bannerlord-RE\out\decompiled\<Assembly>\...`
- Decompiled Dell'Arte Della Guerra DLLs: `D:\Reverse Engineer\Bannerlord-RE\out\decompiled-mods\DellarteDellaGuerra\*.cs`
  (not in the catalog database; grep them).
- Game: `D:\steam\steamapps\common\Mount & Blade II Bannerlord`. Vanilla prefabs and brushes:
  `Modules\Native\GUI\Prefabs`, `Modules\Native\GUI\Brushes`, and the map menu prefabs under
  `Modules\SandBox\GUI\Prefabs\Map`.
- Warband strings: `D:\steam\steamapps\common\MountBlade Warband\languages\en\ui.csv`.
- Sister projects with the same layout: `D:\Reverse Engineer\WarbandKillFeed`, `D:\Reverse Engineer\Ironflesh`.

The indexed decompiled tree also contains newer DLC types than 1.5.7; re-verify exact signatures against the installed
build before relying on them.

## Layout

- `src/WarbandContextMenu`: the mod DLL (net472). The build writes into `Module/bin/Win64_Shipping_Client`.
  - `ContextMenuConfig.cs` / `ContextMenuRules.cs`: config and game-free rules (offline-tested).
  - `WarbandContextMenuSubModule.cs`: entry point; loads the config and registers the host.
  - `ContextMenuHost.cs`: the single global menu layer; asks the providers in `Text/`, `Screens/` and `Map/`
    (`docs/WORKITEMS.md` WCM-015..019). `Gauntlet/BoundViewModel.cs` maps a vanilla widget to its view model.
- `Module/`: the module folder as deployed (`SubModule.xml`, `warbandcontextmenu.json`, and planned
  `GUI/Prefabs`, `GUI/Brushes`).
- `tests/WarbandContextMenu.Tests`: offline xUnit tests (`dotnet test tests/WarbandContextMenu.Tests`).
- `tests/WarbandContextMenuTests`: in-game test module, run by `tools/Invoke-ContextMenuTest.ps1` (see
  `docs/TESTING.md`). It is inert without `WARBANDCONTEXTMENU_TEST_JOB`. Results go to `out/test-runs/<run>/`
  (git-ignored).
- `deploy.ps1`: build, then copy `Module/` into `<Game>\Modules\WarbandContextMenu` (`-DryRun`, `-Force`,
  `-Action Uninstall`).

## Rules

- Write code, comments, docs and commit messages in English.
- **Never modify** the game folder (except our own `Modules\WarbandContextMenu` through `deploy.ps1`), the workshop
  folder, DADG files, or anything in Bannerlord-RE's `out/`.
- **Never commit** decompiled code, game assets, `bin/` or `obj/`. Short `file:line` citations in docs are fine.
- Keep defaults in one place (`ContextMenuConfig`); `Module/warbandcontextmenu.json` restates them and a test keeps
  the two in sync.
- Keep game-free logic in `ContextMenuRules` / `ContextMenuConfigLoader.Parse` so it stays testable offline.
- Mark anything not checked against code or in game as unverified.
