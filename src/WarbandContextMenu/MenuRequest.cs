namespace WarbandContextMenu;

/// <summary>One row the host will show: a label, whether it can be clicked, and what clicking it does.</summary>
internal sealed class MenuEntry
{
    public MenuEntry(string label, bool enabled, Action action)
    {
        Label = label;
        Enabled = enabled;
        Action = action;
    }

    public string Label { get; }
    public bool Enabled { get; }
    public Action Action { get; }
}

/// <summary>
/// What a surface provider hands to <see cref="ContextMenuHost"/>: the rows plus how the menu should behave while it
/// is open. The host closes the menu before it runs a row's action, so actions may push or pop screens.
/// </summary>
internal sealed class MenuRequest
{
    public MenuRequest(string surface, IReadOnlyList<MenuEntry> entries)
    {
        Surface = surface;
        Entries = entries;
    }

    /// <summary>Short name for logs and the in-game test seam ("textbox", "inventory", "map-party", ...).</summary>
    public string Surface { get; }

    public IReadOnlyList<MenuEntry> Entries { get; }

    /// <summary>
    /// Take keyboard focus while open so Escape closes only the menu (the inventory would otherwise cancel all of its
    /// changes on Escape). Never set for text boxes: taking focus clears the box's focus and selection.
    /// </summary>
    public bool TakeKeyFocus { get; init; } = true;

    /// <summary>Polled every tick while open; the menu closes as soon as it returns false (target gone, screen busy).</summary>
    public Func<bool>? IsStillValid { get; init; }

    /// <summary>Called once when the menu closes, whatever the reason.</summary>
    public Action? OnClosed { get; init; }

    /// <summary>The target the menu was opened for, kept for the in-game test seam.</summary>
    public object? Target { get; init; }
}
