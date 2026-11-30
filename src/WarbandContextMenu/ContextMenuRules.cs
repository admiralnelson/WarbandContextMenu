using System.Globalization;

namespace WarbandContextMenu;

/// <summary>Pure rules with no game dependency, so the offline tests can cover them (PLAN §6).</summary>
internal static class ContextMenuRules
{
    /// <summary>Whether the menu may open for a surface at all, before any hit-testing.</summary>
    public static bool IsEnabled(ContextMenuConfig config, MenuSurface surface) => surface switch
    {
        MenuSurface.CampaignMap => config.MapEnabled,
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
