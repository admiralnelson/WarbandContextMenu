using System.Globalization;

namespace WarbandContextMenu;

/// <summary>Pure rules with no game dependency, so the offline tests can cover them (PLAN §6).</summary>
internal static class ContextMenuRules
{
    /// <summary>Whether the menu may open for a surface at all, before any hit-testing.</summary>
    public static bool IsEnabled(ContextMenuConfig config, MenuSurface surface) => surface switch
    {
        MenuSurface.CampaignMap => config.MapEnabled,
        MenuSurface.Inventory => config.InventoryEnabled,
        MenuSurface.SaveLoad => config.SaveLoadEnabled,
        MenuSurface.Portraits => config.PortraitsEnabled,
        _ => config.TextBoxEnabled,
    };

    /// <summary>
    /// A right-button press counts as a tap (and may open the map menu) when it was held no longer than
    /// <paramref name="maxMilliseconds"/> and the cursor moved no more than <paramref name="maxPixels"/>. A longer
    /// hold or a drag is the vanilla camera rotate, so it never counts as a tap (RESEARCH §3.6).
    /// </summary>
    public static bool IsTap(long heldMilliseconds, float movedPixels, int maxMilliseconds, int maxPixels)
        => heldMilliseconds >= 0 && heldMilliseconds <= maxMilliseconds
           && movedPixels >= 0f && movedPixels <= maxPixels;

    /// <summary>Full map-menu gate: enabled, a tap, and (if configured) Ctrl held.</summary>
    public static bool ShouldOpenMapMenu(ContextMenuConfig config, bool ctrlDown, bool isTap)
        => config.MapEnabled && isTap && (!config.MapRequiresCtrl || ctrlDown);

    /// <summary>
    /// Parses "#RRGGBB" or "#RRGGBBAA" (the leading '#' is optional, case-insensitive) and returns the normalized
    /// "#RRGGBBAA" upper-case form that Gauntlet bindings and Color.ConvertStringToColor accept, or null if invalid.
    /// </summary>
    public static string? NormalizeColor(string? text)
    {
        if (text == null) return null;
        string s = text.Trim();
        if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
        if (s.Length != 6 && s.Length != 8) return null;
        if (!uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _)) return null;
        return "#" + s.ToUpperInvariant() + (s.Length == 6 ? "FF" : "");
    }
}

/// <summary>
/// Blocks opening a menu while the game is stalled or has just changed screens (WCM-023): a right-click queued
/// during a loading freeze must not open the menu on the first tick after it. A frame longer than
/// <see cref="StallSeconds"/> (below 3 FPS) or a screen/layer change starts a short settle period.
/// </summary>
internal sealed class StallGuard
{
    /// <summary>A frame longer than this counts as a stall (below 3 FPS).</summary>
    public const float StallSeconds = 1f / 3f;

    /// <summary>Normal ticks that must pass after a stall or screen change before a menu may open.</summary>
    public const int SettleTicks = 5;

    private int _remaining;

    public bool AllowsOpen => _remaining == 0;

    /// <summary>Call once per tick, before deciding whether to open a menu.</summary>
    public void OnTick(float frameSeconds, bool screenChanged)
    {
        if (screenChanged || frameSeconds > StallSeconds || float.IsNaN(frameSeconds))
            _remaining = SettleTicks;
        else if (_remaining > 0)
            _remaining--;
    }
}
