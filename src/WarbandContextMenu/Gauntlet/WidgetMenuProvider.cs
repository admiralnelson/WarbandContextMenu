using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.ScreenSystem;

namespace WarbandContextMenu;

/// <summary>The widget under the cursor on the layer that owns the mouse buttons this frame.</summary>
internal readonly struct WidgetProbe
{
    public WidgetProbe(ScreenBase screen, GauntletLayer layer, Widget hovered)
    {
        Screen = screen;
        Layer = layer;
        Hovered = hovered;
    }

    public ScreenBase Screen { get; }
    public GauntletLayer Layer { get; }
    public Widget Hovered { get; }
}

/// <summary>
/// A right-click menu for one kind of vanilla widget (text box, inventory item, save row, portrait, nameplate). The
/// host asks providers in order on the frame the right button goes down and opens the first request it gets.
/// </summary>
internal abstract class WidgetMenuProvider
{
    public abstract string Name { get; }

    public abstract bool IsEnabled(ContextMenuConfig config);

    /// <summary>Return null when the probe is not this provider's widget. Called on the main thread.</summary>
    public abstract MenuRequest? TryCreate(WidgetProbe probe, ContextMenuConfig config);
}
