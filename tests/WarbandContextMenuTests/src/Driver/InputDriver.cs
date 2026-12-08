using System.Diagnostics;

using System.Runtime.InteropServices;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.ScreenSystem;
using WarbandContextMenuTests.Runner;

namespace WarbandContextMenuTests.Driver;

/// <summary>
/// Real OS input for end-to-end tests: the cursor is moved with SetCursorPos and buttons/keys are pressed with
/// SendInput, so the game sees exactly what a player's mouse would produce (the whole point is to prove the menu
/// takes the right-button release away from vanilla widgets, which no direct method call can show).
///
/// Coordinates: Gauntlet widgets live in the space of <c>EventManager.MousePosition</c>, 3D projections in the space
/// of <c>Input.MousePositionPixel</c>. <see cref="Calibrate"/> moves the cursor to two known screen points and fits
/// screen = scale * game + offset per axis for both spaces, so window position, borders and DPI do not matter.
/// The run needs the game window in the foreground and nobody touching the mouse.
/// </summary>
internal static class InputDriver
{
    private static double _gx, _gbx, _gy, _gby; // gauntlet -> screen
    private static double _px, _pbx, _py, _pby; // pixel -> screen

    public static bool Calibrated { get; private set; }

    // ------------------------------------------------------------------ calibration

    public static IEnumerable<Step> Calibrate(RunContext ctx)
    {
        Point a = default, b = default;
        (float X, float Y) gA = default, gB = default;
        TaleWorlds.Library.Vec2 pA = default, pB = default;

        yield return Act("focus_window", () =>
        {
            IntPtr hwnd = Window();
            if (hwnd != IntPtr.Zero)
                SetForegroundWindow(hwnd);
        }, 0.3);
        yield return Act("move_a", () =>
        {
            Rect client = ClientRect();
            a = new Point(client.Left + (int)(client.Width * 0.35), client.Top + (int)(client.Height * 0.35));
            SetCursorPos(a.X, a.Y);
        }, 0.35);
        yield return Step.Once("read_a", () => { gA = GauntletMouse(); pA = Input.MousePositionPixel; });
        yield return Act("move_b", () =>
        {
            Rect client = ClientRect();
            b = new Point(client.Left + (int)(client.Width * 0.65), client.Top + (int)(client.Height * 0.70));
            SetCursorPos(b.X, b.Y);
        }, 0.35);
        yield return Step.Once("read_b", () =>
        {
            gB = GauntletMouse();
            pB = Input.MousePositionPixel;
            Fit(a.X, b.X, gA.X, gB.X, out _gx, out _gbx);
            Fit(a.Y, b.Y, gA.Y, gB.Y, out _gy, out _gby);
            Fit(a.X, b.X, pA.X, pB.X, out _px, out _pbx);
            Fit(a.Y, b.Y, pA.Y, pB.Y, out _py, out _pby);
            Calibrated = _gx > 0.2 && _gy > 0.2 && _px > 0.2 && _py > 0.2 && _gx < 5 && _gy < 5 && _px < 5 && _py < 5;
            ctx.Info("calibration", Calibrated,
                ("screen_a", $"{a.X},{a.Y}"), ("screen_b", $"{b.X},{b.Y}"),
                ("gauntlet_a", $"{gA.X:0.#},{gA.Y:0.#}"), ("gauntlet_b", $"{gB.X:0.#},{gB.Y:0.#}"),
                ("pixel_a", $"{pA.X:0.#},{pA.Y:0.#}"), ("pixel_b", $"{pB.X:0.#},{pB.Y:0.#}"),
                ("gauntlet_scale", $"{_gx:0.###},{_gy:0.###}"), ("pixel_scale", $"{_px:0.###},{_py:0.###}"));
            if (!Calibrated)
                throw new InvalidOperationException("mouse calibration failed: the game did not follow SetCursorPos "
                                                    + "(window not focused, or input not delivered)");
        });
    }

    private static void Fit(double s1, double s2, double g1, double g2, out double scale, out double offset)
    {
        double dg = g2 - g1;
        scale = Math.Abs(dg) < 1e-3 ? 0 : (s2 - s1) / dg;
        offset = s1 - scale * g1;
    }

    private static (float X, float Y) GauntletMouse()
    {
        foreach (ScreenLayer layer in ScreenManager.SortedLayers)
            if (layer is GauntletLayer g && g.UIContext?.EventManager != null)
            {
                var m = g.UIContext.EventManager.MousePosition;
                return (m.X, m.Y);
            }
        throw new InvalidOperationException("no Gauntlet layer to read the mouse position from");
    }

    public static Point ScreenOfGauntlet(float x, float y) =>
        new((int)Math.Round(_gx * x + _gbx), (int)Math.Round(_gy * y + _gby));

    public static Point ScreenOfPixel(float x, float y) =>
        new((int)Math.Round(_px * x + _pbx), (int)Math.Round(_py * y + _pby));

    public static Point ScreenOfWidget(Widget w)
    {
        var pos = w.GlobalPosition;
        var size = w.Size;
        return ScreenOfGauntlet(pos.X + size.X * 0.5f, pos.Y + size.Y * 0.5f);
    }

    /// <summary>True when the widget's centre is inside the game window's client area.</summary>
    public static bool IsOnScreen(Widget w)
    {
        Point p = ScreenOfWidget(w);
        Rect c = ClientRect();
        return w.Size.X > 1 && w.Size.Y > 1 && p.X > c.Left + 2 && p.X < c.Right - 2 && p.Y > c.Top + 2 && p.Y < c.Bottom - 2;
    }

    public static bool IsOnScreen(Point p)
    {
        Rect c = ClientRect();
        return p.X > c.Left + 20 && p.X < c.Right - 20 && p.Y > c.Top + 20 && p.Y < c.Bottom - 20;
    }

    // ------------------------------------------------------------------ actions as steps

    /// <summary>A step that runs <paramref name="action"/> once, then waits <paramref name="after"/> seconds.</summary>
    public static Step Act(string name, Action action, double after, double timeout = Step.DefaultTimeoutSeconds)
    {
        bool done = false;
        return new Step(name, () =>
        {
            if (done)
                return StepResult.Done;
            action();
            done = true;
            return StepResult.Wait(after);
        }, timeout);
    }

    public static void SetCursor(Point p) => SetCursorPos(p.X, p.Y);

    public static void PressRight(bool down) => Send(down ? MouseRightDown : MouseRightUp);

    public static IEnumerable<Step> MoveTo(string name, Func<Point> where, double settle = 0.35)
    {
        yield return Act(name + ":move", () =>
        {
            Point p = where();
            SetCursorPos(p.X, p.Y);
        }, settle);
    }

    /// <summary>A quick right-click: down, about 3 frames, up (a tap on the map, a click elsewhere).</summary>
    public static IEnumerable<Step> RightClick(string name, double after = 0.4)
    {
        yield return Act(name + ":rdown", () => Send(MouseRightDown), 0.06);
        yield return Act(name + ":rup", () => Send(MouseRightUp), after);
    }

    public static IEnumerable<Step> RightHold(string name, double seconds, double after = 0.4)
    {
        yield return Act(name + ":rdown", () => Send(MouseRightDown), seconds);
        yield return Act(name + ":rup", () => Send(MouseRightUp), after);
    }

    public static IEnumerable<Step> LeftClick(string name, double after = 0.4)
    {
        yield return Act(name + ":ldown", () => Send(MouseLeftDown), 0.06);
        yield return Act(name + ":lup", () => Send(MouseLeftUp), after);
    }

    public static IEnumerable<Step> Key(string name, ushort virtualKey, double after = 0.4)
    {
        yield return Act(name + ":kdown", () => SendKey(virtualKey, false), 0.08);
        yield return Act(name + ":kup", () => SendKey(virtualKey, true), after);
    }

    public const ushort VkEscape = 0x1B;

    /// <summary>Lets go of every button, in case a failed test left one down.</summary>
    public static void ReleaseAll()
    {
        Send(MouseRightUp);
        Send(MouseLeftUp);
    }

    // ------------------------------------------------------------------ Win32

    public static IntPtr Window() => Process.GetCurrentProcess().MainWindowHandle;

    public static Rect ClientRect()
    {
        IntPtr hwnd = Window();
        GetClientRect(hwnd, out Rect r);
        var origin = new Point(0, 0);
        ClientToScreen(hwnd, ref origin);
        return new Rect { Left = origin.X, Top = origin.Y, Right = origin.X + r.Right, Bottom = origin.Y + r.Bottom };
    }

    private const uint MouseLeftDown = 0x0002, MouseLeftUp = 0x0004, MouseRightDown = 0x0008, MouseRightUp = 0x0010;

    private static void Send(uint flags)
    {
        var input = new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = flags } } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    /// <summary>The engine reads hardware scan codes, so keys go out as KEYEVENTF_SCANCODE (a virtual key alone is ignored).</summary>
    private static void SendKey(ushort vk, bool up)
    {
        ushort scan = (ushort)MapVirtualKey(vk, 0); // MAPVK_VK_TO_VSC
        var input = new INPUT
        {
            type = 1,
            u = new InputUnion { ki = new KEYBDINPUT { wVk = 0, wScan = scan, dwFlags = 0x0008u | (up ? 0x0002u : 0u) } },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
        public override string ToString() => $"{X},{Y}";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
}
