using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.ScreenSystem;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenu;

/// <summary>
/// Global text-box menu (PLAN §3.2). On every application tick it looks for a right-click over an
/// <see cref="EditableTextWidget"/> on the top screen and opens a context menu with Cut / Copy / Paste /
/// Select all / Clear. The layer is attached per screen and kept while the menu is closed; the prefab is
/// non-blocking when invisible (see <see cref="ContextMenuLayer"/>).
/// </summary>
internal sealed class TextBoxContextMenuController
{
    public const string PrefabName = "WarbandContextMenu";

    private readonly ContextMenuConfig _config;
    private ScreenBase? _screen;
    private ContextMenuLayer? _layer;
    private bool _open;

    public TextBoxContextMenuController(ContextMenuConfig config) => _config = config;

    // ---- Read-only seams for the in-game tests (tests/WarbandContextMenuTests, InternalsVisibleTo) ----

    internal EditableTextWidget? LastTarget { get; private set; }
    internal IReadOnlyList<string> LastItems { get; private set; } = Array.Empty<string>();

    public void Tick(float dt)
    {
        if (!_config.TextBoxEnabled)
        {
            Close();
            Detach();
            return;
        }

        try
        {
            ScreenBase? screen = ScreenManager.TopScreen;
            if (screen == null)
            {
                Detach();
                return;
            }
            if (!ReferenceEquals(screen, _screen))
            {
                Detach();
                _screen = screen;
            }

            // While open, the layer owns the mouse (SetMenuInput) so this click is a real click on/outside the menu.
            if (_open)
            {
                bool clickedOutside = (Input.IsKeyPressed(InputKey.LeftMouseButton)
                                       || Input.IsKeyPressed(InputKey.RightMouseButton))
                                      && !IsHoveringMenu();
                if (Input.IsKeyPressed(InputKey.Escape) || clickedOutside)
                    Close();
                return;
            }

            if (!Input.IsKeyPressed(InputKey.RightMouseButton))
                return;

            EditableTextWidget? target = FindTextBox(screen);
            if (target != null)
                Open(screen, target);
        }
        catch (Exception e)
        {
            Debug.Print("[WarbandContextMenu] textbox tick failed: " + e);
        }
    }

    private void Open(ScreenBase screen, EditableTextWidget target)
    {
        if (_layer == null)
        {
            var viewModel = new ContextMenuViewModel(_config);
            _layer = new ContextMenuLayer(PrefabName, viewModel);
            screen.AddLayer(_layer.Layer);
        }

        ContextMenuViewModel model = _layer.ViewModel;
        model.SetItems(BuildItems(target));
        model.IsActivated = false;
        model.IsActivated = true; // off -> on makes ContextMenuBrushWidget re-read the cursor position
        _layer.SetMenuInput(true);

        _open = true;
        LastTarget = target;
        LastItems = model.Items.Select(i => i.Definition).ToArray();
    }

    private IReadOnlyList<ContextMenuItemViewModel> BuildItems(EditableTextWidget target)
    {
        string color = _config.ColorOf(MenuColor.Text);
        TextSelection selection = EditableTextOperations.Capture(target);
        bool hasSelection = selection.HasSelection;
        bool hasText = EditableTextOperations.HasText(target);
        bool hasClipboard = EditableTextOperations.ClipboardHasText();

        return new List<ContextMenuItemViewModel>
        {
            new("Cut", color, hasSelection, () => { EditableTextOperations.CutSelection(target, selection); Close(); }),
            new("Copy", color, hasSelection, () => { EditableTextOperations.CopySelection(target, selection); Close(); }),
            new("Paste", color, hasClipboard, () => { EditableTextOperations.PasteClipboard(target, selection); Close(); }),
            new("Select all", color, hasText, () => { EditableTextOperations.SelectAll(target); Close(); }),
            new("Clear", color, hasText, () => { EditableTextOperations.Clear(target); Close(); }),
        };
    }

    private void Close()
    {
        if (_layer == null) return;
        _layer.ViewModel.IsActivated = false;
        _layer.SetMenuInput(false);
        _open = false;
    }

    /// <summary>
    /// True when the cursor is over the menu. The menu is the only hit-testable widget in our layer (the root is
    /// DoNotAcceptEvents), so a non-null HoveredWidget means the cursor is on the menu.
    /// </summary>
    private bool IsHoveringMenu()
    {
        return _layer?.Layer is GauntletLayer gauntlet
               && gauntlet.UIContext.EventManager.HoveredWidget != null;
    }

    private void Detach()
    {
        if (_layer != null && _screen != null)
        {
            try
            {
                _screen.RemoveLayer(_layer.Layer);
            }
            catch (Exception e)
            {
                Debug.Print("[WarbandContextMenu] RemoveLayer failed: " + e.Message);
            }
            _layer.SetMenuInput(false);
            _layer.Release();
        }
        _layer = null;
        if (ReferenceEquals(_screen, ScreenManager.TopScreen))
            _screen = null;
        _open = false;
    }

    private static EditableTextWidget? FindTextBox(ScreenBase screen)
    {
        // FirstHitLayer covers global layers too (the text-query popup lives in a GlobalLayer, GauntletQueryManager
        // order 19300); FocusedLayer covers the box that is currently being typed in.
        EditableTextWidget? hit = FromLayer(ScreenManager.FirstHitLayer)
                                  ?? FromLayer(ScreenManager.FocusedLayer);
        if (hit != null)
            return hit;

        var layers = screen.Layers;
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            hit = FromLayer(layers[i]);
            if (hit != null)
                return hit;
        }
        return null;
    }

    private static EditableTextWidget? FromLayer(ScreenLayer? layer)
    {
        if (layer is not GauntletLayer gauntlet)
            return null;

        EventManager eventManager = gauntlet.UIContext.EventManager;
        return WalkUpToTextBox(eventManager.HoveredWidget) ?? WalkUpToTextBox(eventManager.FocusedWidget);
    }

    private static EditableTextWidget? WalkUpToTextBox(Widget? widget)
    {
        while (widget != null)
        {
            if (widget is EditableTextWidget text)
                return text.IsObfuscationEnabled ? null : text;
            widget = widget.ParentWidget;
        }
        return null;
    }
}
