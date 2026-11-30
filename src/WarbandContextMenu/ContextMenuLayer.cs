using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.ScreenSystem;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenu;

/// <summary>
/// Owns one <see cref="GauntletLayer"/> with the mod's context-menu prefab (PLAN §3.3). The layer can stay attached
/// while the menu is closed: the root widget is <c>DoNotAcceptEvents="true"</c> and the menu is invisible, so
/// <c>EventManager.AnyWidgetsAt</c> reports no hit and the layer never blocks input (RESEARCH §4).
/// </summary>
internal sealed class ContextMenuLayer
{
    public const string LayerName = "WarbandContextMenu";

    private readonly GauntletLayer _layer;
    private GauntletMovieIdentifier? _movie;

    public ContextMenuViewModel ViewModel { get; }
    public ScreenLayer Layer => _layer;

    // 15400 sits just above the chat log layer (15300, GauntletChatLogView) so the menu is drawn over the chat
    // input it targets, while staying below the debug/telemetry overlays (30000+).
    public ContextMenuLayer(string prefab, ContextMenuViewModel viewModel, int order = 15400)
    {
        ViewModel = viewModel;
        _layer = new GauntletLayer(LayerName, order, false);
        _movie = _layer.LoadMovie(prefab, viewModel);
    }

    public void Release()
    {
        if (_movie == null) return;
        try
        {
            _layer.ReleaseMovie(_movie);
        }
        catch (Exception e)
        {
            Debug.Print("[WarbandContextMenu] ReleaseMovie failed: " + e);
        }
        _movie = null;
    }
}
