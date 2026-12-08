using TaleWorlds.GauntletUI.BaseTypes;

namespace WarbandContextMenu;

/// <summary>
/// Text-box menu (PLAN §3.2): a right-click over an <see cref="EditableTextWidget"/> offers Cut / Copy / Paste /
/// Select all / Clear. The selection is captured on the press frame, before the text box sees the click.
/// Obfuscated (password) boxes get no menu.
/// </summary>
internal sealed class TextBoxMenuProvider : WidgetMenuProvider
{
    public override string Name => "textbox";

    // ---- Read-only seams for the in-game tests (tests/WarbandContextMenuTests, InternalsVisibleTo) ----
    internal EditableTextWidget? LastTarget { get; private set; }
    internal IReadOnlyList<string> LastItems { get; private set; } = Array.Empty<string>();

    public override bool IsEnabled(ContextMenuConfig config) => config.TextBoxEnabled;

    public override MenuRequest? TryCreate(WidgetProbe probe, ContextMenuConfig config)
    {
        EditableTextWidget? target = BoundViewModel.Ancestor<EditableTextWidget>(probe.Hovered);
        if (target == null || target.IsObfuscationEnabled)
            return null;

        TextSelection selection = EditableTextOperations.Capture(target);
        bool hasSelection = selection.HasSelection;
        bool hasText = EditableTextOperations.HasText(target);
        bool hasClipboard = EditableTextOperations.ClipboardHasText();

        var entries = new List<MenuEntry>
        {
            new(Labels.Cut, hasSelection, () => EditableTextOperations.CutSelection(target, selection)),
            new(Labels.Copy, hasSelection, () => EditableTextOperations.CopySelection(target, selection)),
            new(Labels.Paste, hasClipboard, () => EditableTextOperations.PasteClipboard(target, selection)),
            new(Labels.SelectAll, hasText, () => EditableTextOperations.SelectAll(target)),
            new(Labels.Clear, hasText, () => EditableTextOperations.Clear(target)),
        };

        LastTarget = target;
        LastItems = entries.Select(e => e.Label).ToArray();
        return new MenuRequest(Name, entries)
        {
            TakeKeyFocus = false, // focus would clear the box's selection
            IsStillValid = () => target.ConnectedToRoot,
            Target = target,
        };
    }
}
