using TaleWorlds.MountAndBlade;

namespace WarbandContextMenu;

/// <summary>
/// Module entry point. It loads the config once per process and ticks the text-box menu controller; the map menu is
/// planned (docs/WORKITEMS.md) and will be attached from a campaign behaviour.
/// </summary>
public sealed class WarbandContextMenuSubModule : MBSubModuleBase
{
    private TextBoxContextMenuController? _textBoxMenu;

    /// <summary>Read-only seam for the in-game tests (tests/WarbandContextMenuTests).</summary>
    internal TextBoxContextMenuController? TextBoxMenu => _textBoxMenu;

    protected override void OnSubModuleLoad()
    {
        base.OnSubModuleLoad();
        ContextMenuConfigLoader.LoadAtStartup();
        _textBoxMenu = new TextBoxContextMenuController(ContextMenuConfigLoader.Current);
    }

    protected override void OnApplicationTick(float dt)
    {
        base.OnApplicationTick(dt);
        _textBoxMenu?.Tick(dt);
    }
}
