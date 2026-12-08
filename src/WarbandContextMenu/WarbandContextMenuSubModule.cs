using TaleWorlds.MountAndBlade;

namespace WarbandContextMenu;

/// <summary>
/// Module entry point. It loads the config once per process and, when the first module screen is about to show,
/// registers the single global context-menu host (<see cref="ContextMenuHost"/>) that serves every surface: text
/// boxes, the campaign map, inventory, save/load and the game-menu portraits.
/// </summary>
public sealed class WarbandContextMenuSubModule : MBSubModuleBase
{
    /// <summary>Read-only seam for the in-game tests (tests/WarbandContextMenuTests).</summary>
    internal TextBoxMenuProvider? TextBoxMenu => ContextMenuHost.Instance?.TextBox;

    /// <summary>Read-only seam for the in-game tests.</summary>
    internal ContextMenuHost? Host => ContextMenuHost.Instance;

    protected override void OnSubModuleLoad()
    {
        base.OnSubModuleLoad();
        ContextMenuConfigLoader.LoadAtStartup();
    }

    /// <summary>
    /// Runs on every return to the main menu; the host is created once. Vanilla creates its own global layers (tooltip,
    /// chat, query popups) in the same hook (GauntletUISubModule.OnBeforeInitialModuleScreenSetAsRoot).
    /// </summary>
    protected override void OnBeforeInitialModuleScreenSetAsRoot()
    {
        base.OnBeforeInitialModuleScreenSetAsRoot();
        ContextMenuHost.EnsureCreated(ContextMenuConfigLoader.Current);
    }
}
