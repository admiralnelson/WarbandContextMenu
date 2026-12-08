using System.Reflection;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.TwoDimension;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenu;

/// <summary>The selection captured when the menu opened, so a later focus change cannot lose it.</summary>
internal readonly struct TextSelection
{
    public TextSelection(int begin, int end)
    {
        Begin = begin;
        End = end;
    }

    public int Begin { get; }
    public int End { get; }
    public bool HasSelection => Begin != End;
}

/// <summary>
/// Cut / Copy / Paste / Select all / Clear on an <see cref="EditableTextWidget"/> (RESEARCH §2.2).
/// The widget exposes only protected clipboard methods and a protected <c>_editableText</c> field
/// (<c>EditableTextWidget.cs:40,281-314</c>), so this adapter calls them through cached reflection once.
/// Copy/Cut take explicit indices so they survive the text box losing focus when the menu is clicked.
/// </summary>
internal static class EditableTextOperations
{
    private static readonly FieldInfo? EditableField =
        typeof(EditableTextWidget).GetField("_editableText", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo? CopyMethod =
        typeof(EditableTextWidget).GetMethod("CopyText", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo? PasteMethod =
        typeof(EditableTextWidget).GetMethod("PasteText", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo? DeleteMethod =
        typeof(EditableTextWidget).GetMethod("DeleteText", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo? SelectAllMethod =
        typeof(EditableText).GetMethod("SelectAll", BindingFlags.Instance | BindingFlags.Public);

    public static TextSelection Capture(EditableTextWidget widget)
    {
        EditableText? text = TextOf(widget);
        return text == null ? new TextSelection(0, 0) : new TextSelection(text.SelectedTextBegin, text.SelectedTextEnd);
    }

    public static bool HasText(EditableTextWidget widget) => !string.IsNullOrEmpty(widget.RealText);

    /// <summary>
    /// Whether Paste can do anything. WCM-023: this used to call the native <c>Input.GetClipboardText()</c> on every
    /// right-click, a suspect for the fail-fast crash. Win32 <c>IsClipboardFormatAvailable</c> only asks whether text is
    /// there, without copying any data or opening the clipboard. Paste itself still uses the vanilla path (like Ctrl+V).
    /// </summary>
    public static bool ClipboardHasText()
    {
        try
        {
            return IsClipboardFormatAvailable(CfUnicodeText) || IsClipboardFormatAvailable(CfText);
        }
        catch (Exception e)
        {
            Debug.Print("[WarbandContextMenu] clipboard check failed: " + e.Message);
            return true; // let Paste try; the vanilla paste handles an empty clipboard
        }
    }

    private const uint CfText = 1;
    private const uint CfUnicodeText = 13;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    public static void CopySelection(EditableTextWidget widget, TextSelection selection) =>
        Invoke(CopyMethod, widget, new object[] { selection.Begin, selection.End }, "CopyText");

    public static void CutSelection(EditableTextWidget widget, TextSelection selection)
    {
        CopySelection(widget, selection);
        DeleteSelection(widget, selection);
    }

    public static void DeleteSelection(EditableTextWidget widget, TextSelection selection) =>
        Invoke(DeleteMethod, widget, new object[] { selection.Begin, selection.End }, "DeleteText");

    /// <summary>Delete the captured selection (if any), then append the clipboard at the cursor, like Ctrl+V.</summary>
    public static void PasteClipboard(EditableTextWidget widget, TextSelection selection)
    {
        if (selection.HasSelection)
            DeleteSelection(widget, selection);
        Invoke(PasteMethod, widget, null, "PasteText");
    }

    public static void SelectAll(EditableTextWidget widget)
    {
        EditableText? text = TextOf(widget);
        if (text != null)
            Invoke(SelectAllMethod, text, null, "SelectAll");
    }

    public static void Clear(EditableTextWidget widget) =>
        Invoke(DeleteMethod, widget, new object[] { 0, widget.RealText.Length }, "DeleteText");

    private static EditableText? TextOf(EditableTextWidget widget) =>
        EditableField?.GetValue(widget) as EditableText;

    private static void Invoke(MethodInfo? method, object target, object?[]? args, string name)
    {
        if (method == null)
        {
            Debug.Print($"[WarbandContextMenu] EditableTextWidget.{name} not found; rebuild for this game version.");
            return;
        }
        try
        {
            method.Invoke(target, args);
        }
        catch (Exception e)
        {
            Debug.Print($"[WarbandContextMenu] {name} failed: {e.GetType().Name}: {e.Message}");
        }
    }
}
