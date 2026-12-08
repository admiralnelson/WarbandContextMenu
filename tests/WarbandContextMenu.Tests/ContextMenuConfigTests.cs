using System.IO;
using Xunit;

namespace WarbandContextMenu.Tests;

public class ContextMenuConfigTests
{
    private static ContextMenuConfig Parse(string? json, out List<string> warnings)
    {
        warnings = new List<string>();
        return ContextMenuConfigLoader.Parse(json, warnings);
    }

    private static void AssertDefaults(ContextMenuConfig c)
    {
        ContextMenuConfig d = ContextMenuConfig.Default;
        Assert.Equal(d.MapEnabled, c.MapEnabled);
        Assert.Equal(d.TextBoxEnabled, c.TextBoxEnabled);
        Assert.Equal(d.InventoryEnabled, c.InventoryEnabled);
        Assert.Equal(d.SaveLoadEnabled, c.SaveLoadEnabled);
        Assert.Equal(d.PortraitsEnabled, c.PortraitsEnabled);
        Assert.Equal(d.MapRequiresCtrl, c.MapRequiresCtrl);
        Assert.Equal(d.MapTapMaxMilliseconds, c.MapTapMaxMilliseconds);
        Assert.Equal(d.MapTapMaxMovementPixels, c.MapTapMaxMovementPixels);
        Assert.Equal(d.Colors, c.Colors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void BadInputGivesDefaultsAndAWarning(string? json)
    {
        AssertDefaults(Parse(json, out var w));
        Assert.Single(w);
    }

    [Fact]
    public void EmptyObjectGivesDefaultsSilently()
    {
        AssertDefaults(Parse("{}", out var w));
        Assert.Empty(w);
    }

    [Fact]
    public void ReadsEveryKey()
    {
        var c = Parse("""
            { "mapEnabled": false, "textBoxEnabled": false, "mapRequiresCtrl": true,
              "mapTapMaxMilliseconds": 400, "mapTapMaxMovementPixels": 12,
              "colors": { "text": "#00FF00", "textDisabled": "#11223344" },
              "_comment": "ignored" }
            """, out var w);
        Assert.Empty(w);
        Assert.False(c.MapEnabled);
        Assert.False(c.TextBoxEnabled);
        Assert.True(c.MapRequiresCtrl);
        Assert.Equal(400, c.MapTapMaxMilliseconds);
        Assert.Equal(12, c.MapTapMaxMovementPixels);
        Assert.Equal("#00FF00FF", c.ColorOf(MenuColor.Text));
        Assert.Equal("#11223344", c.ColorOf(MenuColor.TextDisabled));
        Assert.Equal(ContextMenuConfig.DefaultColors[(int)MenuColor.Background], c.ColorOf(MenuColor.Background));
    }

    [Fact]
    public void WrongTypesAndUnknownKeysWarn()
    {
        var c = Parse("""
            { "mapEnabled": "yes", "textBoxEnabled": 1,
              "mapTapMaxMilliseconds": 1.5, "mapTapMaxMovementPixels": "x",
              "colors": { "text": "red", "texttHover": "#FFFFFF" }, "MapEnabled": false }
            """, out var w);
        AssertDefaults(c);
        // unknown "MapEnabled", unknown "colors.texttHover", mapEnabled, textBoxEnabled,
        // mapTapMaxMilliseconds, mapTapMaxMovementPixels, colors.text
        Assert.Equal(7, w.Count);
        Assert.Contains(w, x => x.Contains("colors.texttHover"));
        Assert.Contains(w, x => x.Contains("\"MapEnabled\""));
    }

    [Fact]
    public void ClampsOutOfRangeIntegers()
    {
        var c = Parse("""{ "mapTapMaxMilliseconds": 5, "mapTapMaxMovementPixels": 9999 }""", out var w);
        Assert.Equal(50, c.MapTapMaxMilliseconds);
        Assert.Equal(200, c.MapTapMaxMovementPixels);
        Assert.Equal(2, w.Count);
        Assert.All(w, x => Assert.Contains("outside", x));
    }

    [Fact]
    public void TapVersusHold()
    {
        // A quick tap opens the menu; a long hold or a drag is the vanilla camera rotate.
        Assert.True(ContextMenuRules.IsTap(120, 3f, 250, 6));
        Assert.True(ContextMenuRules.IsTap(250, 6f, 250, 6));   // boundary counts as a tap
        Assert.False(ContextMenuRules.IsTap(600, 3f, 250, 6));  // held too long
        Assert.False(ContextMenuRules.IsTap(120, 20f, 250, 6)); // dragged
    }

    [Fact]
    public void MapMenuGate()
    {
        ContextMenuConfig c = ContextMenuConfig.Default; // MapRequiresCtrl = false
        Assert.True(ContextMenuRules.ShouldOpenMapMenu(c, false, true));
        Assert.False(ContextMenuRules.ShouldOpenMapMenu(c, false, false));

        var ctrl = new ContextMenuConfig { MapRequiresCtrl = true };
        Assert.False(ContextMenuRules.ShouldOpenMapMenu(ctrl, false, true));
        Assert.True(ContextMenuRules.ShouldOpenMapMenu(ctrl, true, true));

        var disabled = new ContextMenuConfig { MapEnabled = false };
        Assert.False(ContextMenuRules.ShouldOpenMapMenu(disabled, true, true));
    }

    [Fact]
    public void SurfaceEnablementFollowsTheConfig()
    {
        var c = new ContextMenuConfig { MapEnabled = false, TextBoxEnabled = true };
        Assert.False(ContextMenuRules.IsEnabled(c, MenuSurface.CampaignMap));
        Assert.True(ContextMenuRules.IsEnabled(c, MenuSurface.TextBox));
    }

    [Fact]
    public void ShippedFileRestatesTheDefaults()
    {
        string path = Path.Combine(RepoRoot(), "Module", ContextMenuConfigLoader.FileName);
        var c = Parse(File.ReadAllText(path), out var w);
        Assert.Empty(w);
        AssertDefaults(c); // keep Module/warbandcontextmenu.json in sync with ContextMenuConfig
    }

    private static string RepoRoot()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "WarbandContextMenu.slnx")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("WarbandContextMenu.slnx not found above the test output");
    }
}
