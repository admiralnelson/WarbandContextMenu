using System.Reflection;
using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;

namespace WarbandContextMenu;

/// <summary>
/// Our menu opens on the right-button press and takes the release, so the vanilla layer under the cursor saw
/// <c>MouseAlternateDown</c> but never <c>MouseAlternateUp</c>. Two things then stay stuck on that layer:
/// <list type="bullet">
/// <item><c>EventManager._mouseAlternateIsDown</c> stays true, and <c>EventManager.MouseMove</c> skips the hover update
/// while it is set (<c>EventManager.cs:598</c>): hover freezes on the widget that was right-clicked, so the next
/// right-click on that layer is resolved against the wrong widget. Vanilla clears it through
/// <c>UIContext.CancelMouseClick</c> only when the layer has no focused widget, which is not the case after a
/// right-click on a text box (found by the in-game test <c>saveload_textbox_delete</c>).</item>
/// <item>A <c>ButtonWidget</c> can stay in "handling alternate click" and fire its <c>Command.AlternateClick</c> on the
/// next release (<c>ButtonWidget.cs:194-230</c>).</item>
/// </list>
/// As soon as the right button is up again, this guard sends the missing release to that layer with
/// <c>isFromInput: false</c> (<c>EventManager.MouseAlternateUp</c>, internal), which clears the flag and the button
/// states without firing any command, and resets any armed button still in that state.
/// </summary>
internal static class AlternateClickGuard
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? ClickState = typeof(ButtonWidget).GetField("_clickState", Private);
    private static readonly FieldInfo? AlternateIsDown = typeof(EventManager).GetField("_mouseAlternateIsDown", Private);
    private static readonly MethodInfo? AlternateUp = typeof(EventManager).GetMethod("MouseAlternateUp", Private);

    private static readonly List<WeakReference<ButtonWidget>> Armed = new();
    private static WeakReference<EventManager>? _source;

    // ButtonWidget.ButtonClickState: None = 0, HandlingClick = 1, HandlingAlternateClick = 2.
    private const int HandlingAlternateClick = 2;

    public static void Arm(Widget? hovered, EventManager? source)
    {
        Armed.Clear();
        _source = source == null ? null : new WeakReference<EventManager>(source);
        int depth = 0;
        for (Widget? w = hovered; w != null && depth < 24; w = w.ParentWidget, depth++)
            if (w is ButtonWidget button)
                Armed.Add(new WeakReference<ButtonWidget>(button));
    }

    /// <summary>Call every tick; acts once, on the first tick the right button is up after <see cref="Arm"/>.</summary>
    public static void Tick()
    {
        if ((_source == null && Armed.Count == 0) || Input.IsKeyDown(InputKey.RightMouseButton))
            return;

        if (_source != null && _source.TryGetTarget(out EventManager? events))
        {
            try
            {
                if (AlternateIsDown?.GetValue(events) is true)
                    AlternateUp?.Invoke(events, new object[] { false });
            }
            catch (Exception)
            {
                // best effort: the layer may have been finalized with its screen
            }
        }
        _source = null;

        foreach (WeakReference<ButtonWidget> weak in Armed)
        {
            if (!weak.TryGetTarget(out ButtonWidget? button))
                continue;
            try
            {
                object? state = ClickState?.GetValue(button);
                if (state != null && Convert.ToInt32(state) == HandlingAlternateClick)
                    ClickState!.SetValue(button, Enum.ToObject(ClickState.FieldType, 0));
            }
            catch (Exception)
            {
                // best effort
            }
        }
        Armed.Clear();
    }
}
