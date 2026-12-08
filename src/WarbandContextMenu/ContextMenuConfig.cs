using System.IO;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.ModuleManager;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenu;

/// <summary>Where a context menu can be opened (PLAN §3).</summary>
internal enum MenuSurface
{
    /// <summary>Right-click on the campaign map: parties, settlements and empty terrain.</summary>
    CampaignMap,
    /// <summary>Right-click inside an editable text box (chat input, search bars, popup queries).</summary>
    TextBox,
    /// <summary>Right-click on an item in the inventory / trade screen.</summary>
    Inventory,
    /// <summary>Right-click on a save in the save / load screen.</summary>
    SaveLoad,
    /// <summary>Right-click on a character portrait in the settlement, army or encounter overlay.</summary>
    Portraits,
}

/// <summary>
/// Colours of the menu chrome. Order matches <see cref="ContextMenuConfig.Colors"/> and
/// <see cref="ContextMenuConfig.ColorKeys"/> (PLAN §5).
/// </summary>
internal enum MenuColor
{
    Background,
    Text,
    TextHover,
    TextDisabled,
}

/// <summary>
/// Every tunable value. <see cref="Default"/> is the single place for the defaults; Module/warbandcontextmenu.json
/// overrides them (PLAN §5). The menu chrome itself is a Gauntlet prefab (PLAN §4), so there is no layout here.
/// </summary>
internal sealed record ContextMenuConfig
{
    /// <summary>Allow the context menu on the campaign map (PLAN §3.1).</summary>
    public bool MapEnabled { get; init; } = true;

    /// <summary>Allow the context menu inside editable text boxes (PLAN §3.2).</summary>
    public bool TextBoxEnabled { get; init; } = true;

    /// <summary>Allow the context menu on inventory and trade items.</summary>
    public bool InventoryEnabled { get; init; } = true;

    /// <summary>Allow the context menu on saves in the save / load screen.</summary>
    public bool SaveLoadEnabled { get; init; } = true;

    /// <summary>Allow the context menu on character portraits in the game-menu overlays.</summary>
    public bool PortraitsEnabled { get; init; } = true;

    /// <summary>
    /// Extra modifier for the map menu. Off by default: a quick right-click tap opens the menu, while holding the
    /// right button keeps the vanilla camera rotate (MapScreen.GetMouseInputState reads InputKey 225, PLAN §3.1).
    /// Set true to also require Ctrl+right-click.
    /// </summary>
    public bool MapRequiresCtrl { get; init; } = false;

    /// <summary>Longest right-button press, in milliseconds, that still counts as a tap (opens the menu).</summary>
    public int MapTapMaxMilliseconds { get; init; } = 250;

    /// <summary>Largest cursor movement, in pixels, that still counts as a tap (opens the menu).</summary>
    public int MapTapMaxMovementPixels { get; init; } = 6;

    /// <summary>"#RRGGBBAA" per <see cref="MenuColor"/>, matching the vanilla Scoreboard.ContextMenu brushes.</summary>
    public IReadOnlyList<string> Colors { get; init; } = DefaultColors;

    public static readonly string[] DefaultColors =
    {
        "#000000E6", // Background
        "#F4E1C4FF", // Text
        "#FFFFFFFF", // TextHover
        "#8A8A8AFF", // TextDisabled
    };

    public static readonly ContextMenuConfig Default = new();

    public string ColorOf(MenuColor color) => Colors[(int)color];

    internal static readonly string[] ColorKeys =
        { "background", "text", "textHover", "textDisabled" };
}

/// <summary>
/// Reads Module/warbandcontextmenu.json once at OnSubModuleLoad. A missing or bad file, a wrong type or an
/// out-of-range value never throws: the default (or the clamped value) is used and a warning goes to the game log.
/// <see cref="Parse"/> has no game dependency and runs in the offline tests.
/// </summary>
internal static class ContextMenuConfigLoader
{
    public const string FileName = "warbandcontextmenu.json";
    public const string ModuleId = "WarbandContextMenu";
    private const string LogPrefix = "[WarbandContextMenu] Config: ";

    /// <summary>
    /// The config every menu layer reads. Set once at startup; the in-game tests (WarbandContextMenuTests) swap it
    /// for one scenario and restore it.
    /// </summary>
    public static ContextMenuConfig Current { get; internal set; } = ContextMenuConfig.Default;

    /// <summary>Warnings of the last <see cref="LoadAtStartup"/> (also printed to the game log).</summary>
    public static IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();

    /// <summary>Full path of the file read at startup, or null when the defaults were used.</summary>
    public static string? LoadedPath { get; private set; }

    public static void LoadAtStartup()
    {
        var warnings = new List<string>();
        ContextMenuConfig cfg = ContextMenuConfig.Default;
        string? path = null;
        try
        {
            string? dir = ResolveModuleDir();
            if (dir == null)
                warnings.Add("module folder not found; using defaults.");
            else
            {
                path = Path.Combine(dir, FileName);
                if (!File.Exists(path))
                    warnings.Add($"{path} not found; using defaults.");
                else
                    cfg = Parse(File.ReadAllText(path), warnings);
            }
        }
        catch (Exception e)
        {
            warnings.Add($"unexpected error, using defaults: {e.GetType().Name}: {e.Message}");
            cfg = ContextMenuConfig.Default;
        }

        Current = cfg;
        Warnings = warnings.ToArray();
        LoadedPath = path != null && File.Exists(path) ? path : null;
        foreach (string w in warnings)
            Debug.Print(LogPrefix + w);
        Debug.Print(LogPrefix + (path ?? "(defaults)") + " -> " + cfg + " colors " + string.Join(", ", cfg.Colors));
    }

    /// <summary>
    /// Parses the JSON text. Every key is optional; keys starting with "_" are comments. See
    /// Module/warbandcontextmenu.json for the shape.
    /// </summary>
    public static ContextMenuConfig Parse(string? json, List<string> warnings)
    {
        ContextMenuConfig d = ContextMenuConfig.Default;
        if (string.IsNullOrWhiteSpace(json))
        {
            warnings.Add("file is empty; using defaults.");
            return d;
        }

        JToken root;
        try
        {
            root = JToken.Parse(json!, new JsonLoadSettings { CommentHandling = CommentHandling.Ignore });
        }
        catch (Exception e)
        {
            warnings.Add($"invalid JSON ({e.GetType().Name}: {e.Message}); using defaults.");
            return d;
        }
        if (root is not JObject o)
        {
            warnings.Add("the top level is not a JSON object; using defaults.");
            return d;
        }
        WarnUnknown(o, "", warnings, "mapEnabled", "textBoxEnabled", "inventoryEnabled", "saveLoadEnabled",
            "portraitsEnabled", "mapRequiresCtrl", "mapTapMaxMilliseconds", "mapTapMaxMovementPixels", "colors");

        return new ContextMenuConfig
        {
            MapEnabled = ReadBool(o, "mapEnabled", d.MapEnabled, warnings),
            TextBoxEnabled = ReadBool(o, "textBoxEnabled", d.TextBoxEnabled, warnings),
            InventoryEnabled = ReadBool(o, "inventoryEnabled", d.InventoryEnabled, warnings),
            SaveLoadEnabled = ReadBool(o, "saveLoadEnabled", d.SaveLoadEnabled, warnings),
            PortraitsEnabled = ReadBool(o, "portraitsEnabled", d.PortraitsEnabled, warnings),
            MapRequiresCtrl = ReadBool(o, "mapRequiresCtrl", d.MapRequiresCtrl, warnings),
            MapTapMaxMilliseconds = ReadInt(o, "mapTapMaxMilliseconds", d.MapTapMaxMilliseconds, 50, 2000, warnings),
            MapTapMaxMovementPixels = ReadInt(o, "mapTapMaxMovementPixels", d.MapTapMaxMovementPixels, 0, 200, warnings),
            Colors = ReadColors(o, d.Colors, warnings),
        };
    }

    private static IReadOnlyList<string> ReadColors(JObject o, IReadOnlyList<string> defaults, List<string> warnings)
    {
        JToken? tok = o["colors"];
        if (tok == null || tok.Type == JTokenType.Null) return defaults;
        if (tok is not JObject c)
        {
            warnings.Add("\"colors\" is not an object; using the default colours.");
            return defaults;
        }
        WarnUnknown(c, "colors.", warnings, ContextMenuConfig.ColorKeys);
        var result = new string[defaults.Count];
        for (int i = 0; i < result.Length; i++)
        {
            string key = ContextMenuConfig.ColorKeys[i];
            JToken? v = c[key];
            result[i] = defaults[i];
            if (v == null || v.Type == JTokenType.Null) continue;
            string? norm = v.Type == JTokenType.String ? ContextMenuRules.NormalizeColor((string?)v) : null;
            if (norm == null)
                warnings.Add($"\"colors.{key}\" = {v.ToString(Formatting.None)} is not \"#RRGGBB\" or \"#RRGGBBAA\"; using {defaults[i]}.");
            else
                result[i] = norm;
        }
        return result;
    }

    private static bool ReadBool(JObject o, string key, bool def, List<string> warnings)
    {
        JToken? tok = o[key];
        if (tok == null || tok.Type == JTokenType.Null) return def;
        if (tok.Type != JTokenType.Boolean)
        {
            warnings.Add($"\"{key}\" is not true or false ({tok.Type}); using {(def ? "true" : "false")}.");
            return def;
        }
        return tok.Value<bool>();
    }

    private static int ReadInt(JObject o, string key, int def, int min, int max, List<string> warnings)
    {
        JToken? tok = o[key];
        if (tok == null || tok.Type == JTokenType.Null) return def;
        if (tok.Type != JTokenType.Integer)
        {
            warnings.Add($"\"{key}\" is not an integer ({tok.Type}); using {def}.");
            return def;
        }
        int v = tok.Value<int>();
        int clamped = Math.Min(Math.Max(v, min), max);
        if (clamped != v)
            warnings.Add($"\"{key}\" = {v} is outside {min}..{max}; using {clamped}.");
        return clamped;
    }

    private static void WarnUnknown(JObject o, string path, List<string> warnings, params string[] known)
    {
        foreach (JProperty p in o.Properties())
            if (!p.Name.StartsWith("_", StringComparison.Ordinal) && Array.IndexOf(known, p.Name) < 0)
                warnings.Add($"unknown key \"{path}{p.Name}\" ignored (keys are case-sensitive).");
    }

    /// <summary>
    /// Two levels above the assembly (Modules/WarbandContextMenu/bin/Win64_Shipping_Client) when it holds SubModule.xml,
    /// else ModuleHelper.GetModuleFullPath (throws for an unknown id).
    /// </summary>
    private static string? ResolveModuleDir()
    {
        try
        {
            string loc = typeof(ContextMenuConfigLoader).Assembly.Location;
            if (!string.IsNullOrEmpty(loc))
            {
                string? dir = Path.GetDirectoryName(loc);
                string? module = dir == null ? null : Path.GetFullPath(Path.Combine(dir, "..", ".."));
                if (module != null && File.Exists(Path.Combine(module, "SubModule.xml")))
                    return module;
            }
        }
        catch (Exception)
        {
            // fall through to the module manager
        }
        try
        {
            return ModuleManagerPath();
        }
        catch (Exception)
        {
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ModuleManagerPath() => ModuleHelper.GetModuleFullPath(ModuleId);
}
