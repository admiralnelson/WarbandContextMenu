using System.Diagnostics;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenu;

/// <summary>
/// The single context-menu host for every surface. It is a <see cref="GlobalLayer"/> created once at startup and never
/// removed, so no native view is created or destroyed during screen transitions (WCM-023), and it survives every
/// screen change like the vanilla tooltip and query layers.
///
/// Why <see cref="OnEarlyTick"/>: the engine runs <c>ScreenManager.EarlyUpdate</c> (which decides which layer owns the
/// mouse this frame) and then <c>ScreenManager.Tick</c>, whose first step is the global layers' early tick, before any
/// widget processes this frame's clicks (<c>ScreenManager.cs:273-281</c>). Opening on the right-button press here and
/// making our layer hit-testable means the release goes to our layer, so vanilla right-click commands bound to
/// <c>Command.AlternateClick</c> (inventory concept page, portrait encyclopedia, nameplate encyclopedia) do not fire
/// on top of our menu (<c>ScreenManager.cs:564-611</c>).
/// </summary>
internal sealed class ContextMenuHost : GlobalLayer
{
    public const string PrefabName = "WarbandContextMenu";

    private static ContextMenuHost? _instance;

    private readonly ContextMenuConfig _config;
    private readonly ContextMenuLayer _menu;
    private readonly List<WidgetMenuProvider> _providers;
    private readonly HashSet<WidgetMenuProvider> _brokenProviders = new();
    private IMapMenuSource? _map;

    private readonly StallGuard _stallGuard = new();
    private readonly Stopwatch _frameClock = new();
    private ScreenBase? _lastScreen;
    private int _layerCount = -1;

    private MenuRequest? _open;
    private ScreenBase? _openScreen;
    private bool _hasFocus;
    private int _errorsLogged;

    private ContextMenuHost(ContextMenuConfig config)
    {
        _config = config;
        _menu = new ContextMenuLayer(PrefabName, new ContextMenuViewModel(config));
        Layer = _menu.Layer;
        TextBox = new TextBoxMenuProvider();
        _providers = new List<WidgetMenuProvider>
        {
            TextBox, // first: a text box inside any screen keeps the clipboard menu
            new SaveLoadMenuProvider(),
            new InventoryMenuProvider(),
            new PortraitMenuProvider(),
            new SettlementNameplateMenuProvider(),
        };
        _map = CreateMapSource();
    }

    /// <summary>The live host, or null before the first module screen is shown.</summary>
    internal static ContextMenuHost? Instance => _instance;

    // ---- Read-only seams for the in-game tests ----
    internal TextBoxMenuProvider TextBox { get; }
    internal MenuRequest? LastRequest { get; private set; }
    internal bool IsOpen => _open != null;
    internal GauntletLayer? MenuGauntletLayer => _menu.Layer as GauntletLayer;
    internal int OpenCount { get; private set; }

    /// <summary>The row buttons of the open menu, in row order (for the in-game tests to click).</summary>
    internal IReadOnlyList<Widget> RowButtons()
    {
        var rows = new List<Widget>();
        Widget? root = MenuGauntletLayer?.UIContext?.Root;
        Widget? list = root == null ? null : FindById(root, "ActionListPanel");
        if (list == null)
            return rows;
        for (int i = 0; i < list.ChildCount; i++)
        {
            Widget item = list.GetChild(i);
            rows.Add(item.ChildCount > 0 ? item.GetChild(0) : item);
        }
        return rows;
    }

    private static Widget? FindById(Widget w, string id)
    {
        if (w.Id == id)
            return w;
        for (int i = 0; i < w.ChildCount; i++)
        {
            Widget? hit = FindById(w.GetChild(i), id);
            if (hit != null)
                return hit;
        }
        return null;
    }

    /// <summary>Creates and registers the host once; later calls do nothing.</summary>
    public static void EnsureCreated(ContextMenuConfig config)
    {
        if (_instance != null)
            return;
        try
        {
            var host = new ContextMenuHost(config);
            ScreenManager.AddGlobalLayer(host, false);
            _instance = host;
            Debug.Print("[WarbandContextMenu] context menu host registered.");
        }
        catch (Exception e)
        {
            Debug.Print("[WarbandContextMenu] could not create the context menu host: " + e);
        }
    }

    protected override void OnEarlyTick(float dt)
    {
        base.OnEarlyTick(dt);
        try
        {
            TickCore(dt);
        }
        catch (Exception e)
        {
            LogError("tick failed", e);
            Close();
        }
    }

    private void TickCore(float dt)
    {
        float frameSeconds = _frameClock.IsRunning ? (float)_frameClock.Elapsed.TotalSeconds : 0f;
        _frameClock.Restart();
        frameSeconds = Math.Max(frameSeconds, dt);

        ScreenBase? screen = ScreenManager.TopScreen;
        bool screenChanged = !ReferenceEquals(screen, _lastScreen);
        _lastScreen = screen;
        int layerCount = screen?.Layers.Count ?? -1;
        _stallGuard.OnTick(frameSeconds, screenChanged || layerCount != _layerCount);
        _layerCount = layerCount;

        AlternateClickGuard.Tick();

        if (_open != null)
        {
            TickOpen(screen);
            return;
        }

        if (screen == null || Input.IsGamepadActive || LoadingWindow.IsLoadingWindowActive)
        {
            _map?.Reset();
            return;
        }

        ScreenLayer? owner = MouseButtonOwner();

        if (Input.IsKeyPressed(InputKey.RightMouseButton) && _stallGuard.AllowsOpen
            && owner is GauntletLayer gauntlet && !ReferenceEquals(owner, _menu.Layer))
        {
            Widget? hovered = gauntlet.UIContext?.EventManager?.HoveredWidget;
            if (hovered != null && TryProviders(new WidgetProbe(screen, gauntlet, hovered)))
            {
                _map?.Reset();
                return;
            }
        }

        if (_map != null)
        {
            MenuRequest? request = null;
            try
            {
                request = _map.Tick(owner, _config, _stallGuard.AllowsOpen);
            }
            catch (Exception e) when (IsMissingGameCode(e))
            {
                Debug.Print("[WarbandContextMenu] map menu disabled, campaign code unavailable: " + e.Message);
                _map = null;
            }
            if (request != null)
                Open(request, screen);
        }
    }

    private void TickOpen(ScreenBase? screen)
    {
        MenuRequest open = _open!;
        bool valid;
        try
        {
            valid = open.IsStillValid?.Invoke() ?? true;
        }
        catch (Exception e)
        {
            LogError("validity check failed", e);
            valid = false;
        }

        // The ContextMenuBrushWidget deactivates itself on a click outside it, a scroll or a row click, and the
        // two-way IsActivated binding reports that back to the view model.
        if (!ReferenceEquals(screen, _openScreen) || !_menu.ViewModel.IsActivated || !valid)
        {
            Close();
            return;
        }

        // A click anywhere but the menu closes it. ContextMenuBrushWidget does this too, but it compares against the
        // widget that was last clicked when it opened, so a second click on the catcher in a row would not close it.
        if ((Input.IsKeyPressed(InputKey.LeftMouseButton) || Input.IsKeyPressed(InputKey.RightMouseButton))
            && !IsHoveringMenu())
        {
            Close();
            return;
        }

        // With key focus we close on the release, so the screen below never sees a complete Escape press after the
        // focus goes back to it. Without focus (text boxes) the press is the earliest signal we get.
        bool escape = _hasFocus ? Input.IsKeyReleased(InputKey.Escape) : Input.IsKeyPressed(InputKey.Escape);
        if (escape)
            Close();
    }

    private bool TryProviders(WidgetProbe probe)
    {
        foreach (WidgetMenuProvider provider in _providers)
        {
            if (_brokenProviders.Contains(provider) || !provider.IsEnabled(_config))
                continue;
            MenuRequest? request;
            try
            {
                request = provider.TryCreate(probe, _config);
            }
            catch (Exception e) when (IsMissingGameCode(e))
            {
                Debug.Print($"[WarbandContextMenu] {provider.Name} menu disabled, game code unavailable: {e.Message}");
                _brokenProviders.Add(provider);
                continue;
            }
            catch (Exception e)
            {
                LogError(provider.Name + " menu failed", e);
                continue;
            }
            if (request == null || request.Entries.Count == 0)
                continue;
            AlternateClickGuard.Arm(probe.Hovered, probe.Layer.UIContext?.EventManager);
            Open(request, probe.Screen);
            return true;
        }
        return false;
    }

    private void Open(MenuRequest request, ScreenBase screen)
    {
        InformationManager.HideTooltip(); // the tooltip layer (order 115000) would draw over the menu

        string color = _config.ColorOf(MenuColor.Text);
        ContextMenuViewModel model = _menu.ViewModel;
        model.SetItems(request.Entries.Select(e =>
            new ContextMenuItemViewModel(e.Label, color, e.Enabled, () => Run(e))));
        model.IsActivated = false;
        model.IsActivated = true; // off -> on makes ContextMenuBrushWidget re-read the cursor position
        _menu.SetMenuInput(true);

        if (request.TakeKeyFocus)
        {
            _menu.Layer.IsFocusLayer = true;
            ScreenManager.TrySetFocus(_menu.Layer);
            _hasFocus = true;
        }

        _open = request;
        _openScreen = screen;
        LastRequest = request;
        OpenCount++;
    }

    /// <summary>Row click: close first (the action may push or pop screens), then run the action.</summary>
    private void Run(MenuEntry entry)
    {
        if (!entry.Enabled)
            return;
        Close();
        try
        {
            entry.Action();
        }
        catch (Exception e)
        {
            LogError($"action \"{entry.Label}\" failed", e);
        }
    }

    internal void Close()
    {
        if (_open == null)
            return;
        MenuRequest closed = _open;
        _open = null;
        _openScreen = null;

        try
        {
            _menu.ViewModel.IsActivated = false;
            _menu.SetMenuInput(false);
            if (_hasFocus)
            {
                _menu.Layer.IsFocusLayer = false;
                ScreenManager.TryLoseFocus(_menu.Layer);
            }
        }
        catch (Exception e)
        {
            LogError("close failed", e);
        }
        _hasFocus = false;

        try
        {
            closed.OnClosed?.Invoke();
        }
        catch (Exception e)
        {
            LogError("close callback failed", e);
        }
    }

    /// <summary>True when the cursor is on the menu itself rather than on the full-screen click catcher.</summary>
    private bool IsHoveringMenu()
    {
        Widget? hovered = (_menu.Layer as GauntletLayer)?.UIContext?.EventManager?.HoveredWidget;
        for (Widget? w = hovered; w != null; w = w.ParentWidget)
            if (w.Id == "ContextMenu")
                return true;
        return false;
    }

    /// <summary>
    /// The layer that received the mouse buttons this frame: the topmost active layer that was hit and accepts mouse
    /// buttons (the same rule <c>ScreenManager.EarlyUpdate</c> uses). Unlike <c>FirstHitLayer</c> this ignores layers
    /// that were only hit for the wheel and does not depend on when it is read.
    /// </summary>
    private static ScreenLayer? MouseButtonOwner()
    {
        List<ScreenLayer> layers = ScreenManager.SortedLayers;
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            ScreenLayer layer = layers[i];
            if (layer == null || !layer.IsActive || layer.IsFinalized)
                continue;
            if (layer.IsHitThisFrame && (layer.InputUsageMask & InputUsageMask.MouseButtons) != 0)
                return layer;
        }
        return ScreenManager.FirstHitLayer;
    }

    private static IMapMenuSource? CreateMapSource()
    {
        try
        {
            return MapMenuSourceFactory.Create();
        }
        catch (Exception e)
        {
            Debug.Print("[WarbandContextMenu] map menu unavailable: " + e.Message);
            return null;
        }
    }

    private static bool IsMissingGameCode(Exception e) =>
        e is TypeLoadException or System.IO.FileNotFoundException or System.IO.FileLoadException
            or MissingMemberException or BadImageFormatException;

    private void LogError(string what, Exception e)
    {
        if (_errorsLogged++ < 20)
            Debug.Print($"[WarbandContextMenu] {what}: {e}");
    }
}
