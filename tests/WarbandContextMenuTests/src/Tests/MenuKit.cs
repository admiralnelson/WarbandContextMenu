using SandBox.View.Map;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.ScreenSystem;
using WarbandContextMenu;
using WarbandContextMenuTests.Driver;
using WarbandContextMenuTests.Runner;

namespace WarbandContextMenuTests.Tests;

/// <summary>Shared helpers for the end-to-end menu tests: the host seam, widget search, menu assertions and row clicks.</summary>
internal static class MenuKit
{
    public static ContextMenuHost Host =>
        ContextMenuHost.Instance ?? throw new InvalidOperationException("ContextMenuHost is not registered");

    /// <summary>Every widget of a layer, depth first.</summary>
    public static IEnumerable<Widget> Walk(GauntletLayer layer)
    {
        Widget? root = layer.UIContext?.Root;
        if (root == null)
            yield break;
        var stack = new Stack<Widget>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Widget w = stack.Pop();
            yield return w;
            for (int i = w.ChildCount - 1; i >= 0; i--)
                stack.Push(w.GetChild(i));
        }
    }

    public static IEnumerable<GauntletLayer> LayersOf(ScreenBase? screen) =>
        screen == null ? Enumerable.Empty<GauntletLayer>() : screen.Layers.OfType<GauntletLayer>();

    public static GauntletLayer? Layer(string name) =>
        ScreenManager.SortedLayers.OfType<GauntletLayer>().FirstOrDefault(l => l.Name == name);

    /// <summary>The view model bound directly to this widget (no walking up), or null.</summary>
    public static T? DirectVm<T>(Widget w) where T : class => BoundViewModel.Find<T>(w, 1);

    public static bool Usable(Widget w) => w.IsVisible && w.IsRecursivelyVisible() && InputDriver.IsOnScreen(w);

    /// <summary>Closes any open menu and lets go of every button, so each test starts clean.</summary>
    public static Step Reset(string name = "reset") => InputDriver.Act(name, () =>
    {
        InputDriver.ReleaseAll();
        Host.Close();
        if (Campaign.Current != null)
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
    }, 0.3);

    /// <summary>Hard check that the menu opened for the expected surface with these rows (in this order).</summary>
    public static Step ExpectOpen(RunContext ctx, string label, string surface, params string[] rows) =>
        new(label, () =>
        {
            ContextMenuHost host = Host;
            if (!host.IsOpen)
                return StepResult.Fail($"menu did not open (last surface: {host.LastRequest?.Surface ?? "none"})");
            MenuRequest req = host.LastRequest!;
            string[] labels = req.Entries.Select(e => e.Label).ToArray();
            ctx.Equal(label + ":surface", surface, req.Surface, ("rows", labels),
                ("enabled", req.Entries.Select(e => e.Enabled).ToArray()), ("map_gate", MapMenuActions.LastGate));
            foreach (string row in rows)
                ctx.True(label + ":row:" + row, labels.Contains(row), ("rows", labels),
                    ("enabled", req.Entries.FirstOrDefault(e => e.Label == row)?.Enabled));
            return req.Surface == surface ? StepResult.Done : StepResult.Fail($"surface {req.Surface}, expected {surface}");
        }, 5);

    public static Step ExpectClosed(RunContext ctx, string label) => Step.Once(label, () =>
        ctx.True(label, !Host.IsOpen, ("surface", Host.LastRequest?.Surface)));

    public static bool RowEnabled(string row) =>
        Host.LastRequest?.Entries.FirstOrDefault(e => e.Label == row)?.Enabled == true;

    /// <summary>Moves to the row with this label and left-clicks it; the menu must close afterwards.</summary>
    public static IEnumerable<Step> ClickRow(RunContext ctx, string row, double after = 0.6)
    {
        yield return new Step("row_exists:" + row, () =>
        {
            int i = RowIndex(row);
            if (i < 0)
                return StepResult.Fail($"no row \"{row}\" in [{string.Join(", ", Host.LastRequest?.Entries.Select(e => e.Label) ?? Array.Empty<string>())}]");
            if (Host.RowButtons().Count <= i)
                return StepResult.Continue; // the list panel fills on the next layout pass
            return StepResult.Done;
        }, 5);
        foreach (Step s in InputDriver.MoveTo("row:" + row, () => InputDriver.ScreenOfWidget(Host.RowButtons()[RowIndex(row)]), 0.3))
            yield return s;
        foreach (Step s in InputDriver.LeftClick("row:" + row, after))
            yield return s;
        yield return Step.Once("row_closed:" + row, () => ctx.True("row_closes_menu:" + row, !Host.IsOpen));
    }

    public static int RowIndex(string row)
    {
        MenuRequest? req = Host.LastRequest;
        if (req == null)
            return -1;
        for (int i = 0; i < req.Entries.Count; i++)
            if (req.Entries[i].Label == row)
                return i;
        return -1;
    }

    /// <summary>A step that waits until <paramref name="ready"/> is true.</summary>
    public static Step WaitFor(string name, Func<bool> ready, double timeout = 30) =>
        new(name, () => ready() ? StepResult.Done : StepResult.Continue, timeout);

    public static MapScreen Map => MapScreen.Instance ?? throw new InvalidOperationException("not on the campaign map");
}
