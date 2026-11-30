using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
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

    // 20000 sits above the chat log (15300) and the text-query popup global layer (19300, GauntletQueryManager), so
    // the menu is drawn over the text box it targets, while staying below the debug/telemetry overlays (30000+).
    public ContextMenuLayer(string prefab, ContextMenuViewModel viewModel, int order = 20000)
    {
        ViewModel = viewModel;
        _layer = new GauntletLayer(LayerName, order, false);
        _movie = _layer.LoadMovie(prefab, viewModel);
    }

    /// <summary>
    /// A fresh <see cref="ScreenLayer"/> has <c>InputUsageMask.Invalid</c>, so <c>ScreenManager</c> never routes the
    /// mouse to it: the menu would draw but clicks pass through, hover never updates and outside-clicks are not seen
    /// (<c>ScreenManager.cs:575-610</c>). Call with true while open and false when closed.
    /// </summary>
    public void SetMenuInput(bool open)
    {
        if (open)
            _layer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
        else
            _layer.InputRestrictions.ResetInputRestrictions();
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
