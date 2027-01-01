using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Rememful;

/// <summary>A hidden window that receives clipboard and hotkey messages from Windows.</summary>
public sealed class MessageWindow : IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D, WM_HOTKEY = 0x0312, HotkeyId = 1;
    private const uint MOD_NOREPEAT = 0x4000;
    private readonly HwndSource _source;

    public event Action? ClipboardChanged;
    /// <summary>With the time of the press, in the milliseconds of <see cref="Environment.TickCount"/>.</summary>
    public event Action<int>? HotkeyPressed;

    public MessageWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("Rememful") { ParentWindow = -3 }); // HWND_MESSAGE
        _source.AddHook(OnMessage);
        if (!Native.AddClipboardFormatListener(_source.Handle))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    /// <summary>Replaces the hotkey. Returns false if another program already uses it.</summary>
    public bool SetHotkey(ModifierKeys modifiers, Key key)
    {
        ClearHotkey();
        return Native.RegisterHotKey(_source.Handle, HotkeyId, (uint)modifiers | MOD_NOREPEAT,
            (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    public void ClearHotkey() => Native.UnregisterHotKey(_source.Handle, HotkeyId);

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE) ClipboardChanged?.Invoke();
        else if (msg == WM_HOTKEY) HotkeyPressed?.Invoke(Native.GetMessageTime());
        return 0;
    }

    public void Dispose()
    {
        ClearHotkey();
        Native.RemoveClipboardFormatListener(_source.Handle);
        _source.Dispose();
    }
}

internal static class Native
{
    /// <summary>Names of the programs that may have copied: the clipboard owner first, then the active window.</summary>
    public static List<string> ClipboardSourceApps() =>
        new[] { ProcessName(GetClipboardOwner()), ProcessName(GetForegroundWindow()) }
            .OfType<string>().Distinct().ToList();

    private static string? ProcessName(nint window)
    {
        if (window == 0) return null;
        GetWindowThreadProcessId(window, out uint pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; } // it has exited
    }

    /// <summary>Whether something in the window in front gets what is typed. Right after a switch, that takes a moment.</summary>
    public static bool HasKeyboardFocus()
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(0, ref info) && info.hwndFocus != 0;
    }

    /// <summary>The path of the program a window belongs to; null if Windows does not tell.</summary>
    public static string? ProgramOf(nint window)
    {
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        GetWindowThreadProcessId(window, out uint id);
        nint process = id == 0 ? 0 : OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, id);
        if (process == 0) return null;
        var path = new System.Text.StringBuilder(1024);
        int length = path.Capacity;
        bool known = QueryFullProcessImageName(process, 0, path, ref length);
        CloseHandle(process);
        return known ? path.ToString() : null;
    }

    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, System.Text.StringBuilder path, ref int length);

    /// <summary>Which kind of window it is, such as "Notepad". Not what it shows.</summary>
    public static string ClassOf(nint window)
    {
        var name = new System.Text.StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    [StructLayout(LayoutKind.Sequential)] private struct GUITHREADINFO
    {
        public int cbSize, flags;
        public nint hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, System.Text.StringBuilder name, int length);

    /// <summary>Presses Ctrl+V, first releasing any modifier the user is still holding.</summary>
    public static bool SendPaste()
    {
        const ushort control = 0x11, v = 0x56;
        ushort[] modifiers = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C]; // left/right Shift, Ctrl, Alt, Win
        var inputs = modifiers.Where(k => GetAsyncKeyState(k) < 0).Select(k => KeyInput(k, up: true)).ToList();
        inputs.AddRange([KeyInput(control, false), KeyInput(v, false), KeyInput(v, true), KeyInput(control, true)]);
        return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>()) == inputs.Count;
    }

    public static bool IsDown(Key key) => GetAsyncKeyState(KeyInterop.VirtualKeyFromKey(key)) < 0;

    /// <summary>Whether the user holds down at least one of these.</summary>
    public static bool IsAnyDown(ModifierKeys modifiers)
    {
        bool Down(ModifierKeys modifier, params int[] keys) => modifiers.HasFlag(modifier) && keys.Any(k => GetAsyncKeyState(k) < 0);
        return Down(ModifierKeys.Alt, 0x12) || Down(ModifierKeys.Control, 0x11) || Down(ModifierKeys.Shift, 0x10) || Down(ModifierKeys.Windows, 0x5B, 0x5C);
    }

    private static INPUT KeyInput(ushort key, bool up) =>
        new() { type = 1, u = new() { ki = new() { wVk = key, dwFlags = up ? 2u : 0u } } };

    /// <summary>Centres a window on the monitor that contains the mouse pointer, shrinking it if it does not fit.</summary>
    public static void CentreOnCursorMonitor(nint window)
    {
        GetCursorPos(out var cursor);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromPoint(cursor, 2), ref info)) return;
        var area = info.rcWork;
        const uint noSizeNoZOrderNoActivate = 0x15;
        // Moving to a monitor with another scale resizes the window, so centre it a second time.
        SetWindowPos(window, 0, area.Left, area.Top, 0, 0, noSizeNoZOrderNoActivate);
        GetWindowRect(window, out var r);
        int width = Math.Min(r.Right - r.Left, area.Right - area.Left);
        int height = Math.Min(r.Bottom - r.Top, area.Bottom - area.Top);
        const uint noZOrderNoActivate = 0x14;
        SetWindowPos(window, 0, area.Left + (area.Right - area.Left - width) / 2,
            area.Top + (area.Bottom - area.Top - height) / 2, width, height, noZOrderNoActivate);
    }

    /// <summary>Moves a window up if it reaches below the screen.</summary>
    public static void KeepOnScreen(nint window)
    {
        GetWindowRect(window, out var r);
        double bottom = WorkAreaOf(window).Bottom, top = WorkAreaOf(window).Top;
        const uint noSizeNoZOrderNoActivate = 0x15;
        if (r.Bottom > bottom) SetWindowPos(window, 0, r.Left, (int)Math.Max(top, r.Top - (r.Bottom - bottom)), 0, 0, noSizeNoZOrderNoActivate);
    }

    /// <summary>In front of the other windows that are always on top, without taking the focus.</summary>
    public static void BringToFront(nint window)
    {
        const int HWND_TOPMOST = -1;
        const uint noMoveNoSizeNoActivate = 0x13;
        SetWindowPos(window, HWND_TOPMOST, 0, 0, 0, 0, noMoveNoSizeNoActivate);
    }

    private const int Cloaking = 13;

    /// <summary>Takes a window off the screen at once, without the fading of hiding it. Returns false if it was not on it.</summary>
    public static bool Cloak(nint window)
    {
        const int cloaked = 14;
        if (DwmGetWindowAttribute(window, cloaked, out int already, sizeof(int)) == 0 && already != 0) return false;
        int yes = 1;
        if (DwmSetWindowAttribute(window, Cloaking, ref yes, sizeof(int)) != 0) return false;
        for (int i = 0; i < 2; i++) DwmFlush(); // until the screen has been drawn without it
        return true;
    }

    public static void Uncloak(nint window)
    {
        int no = 0;
        DwmSetWindowAttribute(window, Cloaking, ref no, sizeof(int));
    }

    public static void Move(nint window, System.Windows.Point to)
    {
        const uint noSizeNoZOrderNoActivate = 0x15;
        SetWindowPos(window, 0, (int)to.X, (int)to.Y, 0, 0, noSizeNoZOrderNoActivate);
    }

    /// <summary>The usable part of the monitor a point is on, in pixels.</summary>
    public static System.Windows.Rect WorkAreaAt(System.Windows.Point p)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromPoint(new POINT { X = (int)p.X, Y = (int)p.Y }, 2), ref info);
        var r = info.rcWork;
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static System.Windows.Point CursorPosition()
    {
        GetCursorPos(out var p);
        return new(p.X, p.Y);
    }

    /// <summary>The usable part of the monitor a window is on, in pixels.</summary>
    public static System.Windows.Rect WorkAreaOf(nint window)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(window, 2), ref info);
        var r = info.rcWork;
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>Moves and sizes a window, in pixels, without activating it.</summary>
    public static void Place(nint window, System.Windows.Rect r)
    {
        const uint noZOrderNoActivate = 0x14;
        // The second call undoes the resize Windows does when the window reaches a monitor with another scale.
        for (int i = 0; i < 2; i++)
            SetWindowPos(window, 0, (int)Math.Floor(r.X), (int)Math.Floor(r.Y),
                (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height), noZOrderNoActivate);
    }

    /// <summary>
    /// Turns a window into a see-through layer that never takes the focus, still drawn by the graphics
    /// card.
    /// </summary>
    public static void MakeOverlay(nint window)
    {
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(window, GWL_EXSTYLE,
            GetWindowLong(window, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        RespectTransparency(window, true);
        int noTransitions = 1, squareCorners = 1, noBackdrop = 1, noBorder = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(window, 3, ref noTransitions, sizeof(int));
        DwmSetWindowAttribute(window, 33, ref squareCorners, sizeof(int));
        DwmSetWindowAttribute(window, 34, ref noBorder, sizeof(int));
        DwmSetWindowAttribute(window, 38, ref noBackdrop, sizeof(int));
    }

    /// <summary>
    /// Lets what is behind a window show where the window itself is see-through: blurred, or clear. Returns
    /// whether the window's frame has to cover all of it, which only the blurred kind needs.
    /// </summary>
    public static bool SetGlass(nint window, bool on, bool blur, bool dark)
    {
        blur &= on && Environment.OSVersion.Version.Build >= 22621; // Windows 11 version 22H2
        int darkGlass = dark ? 1 : 0, backdrop = blur ? 3 : 1; // 3 is "acrylic", 1 is none
        DwmSetWindowAttribute(window, 20, ref darkGlass, sizeof(int));
        DwmSetWindowAttribute(window, 38, ref backdrop, sizeof(int));
        RespectTransparency(window, on && !blur);
        return blur;
    }

    /// <summary>Takes the frame back to the edges. WindowChrome only ever stretches it, and what stays behind would show as grey.</summary>
    public static void ShrinkFrame(nint window)
    {
        var none = new MARGINS();
        DwmExtendFrameIntoClientArea(window, ref none);
    }

    /// <summary>The empty blur region is the documented way to make Windows respect a window's transparency.</summary>
    private static void RespectTransparency(nint window, bool on)
    {
        nint region = CreateRectRgn(0, 0, -1, -1);
        var blur = new DWM_BLURBEHIND { dwFlags = 3, fEnable = on, hRgnBlur = region };
        DwmEnableBlurBehindWindow(window, ref blur);
        DeleteObject(region);
    }

    /// <summary>A window that stays out of Alt+Tab and never takes the focus, not even when it is clicked.</summary>
    public static void MakeCard(nint window)
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(window, GWL_EXSTYLE, GetWindowLong(window, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        RoundCorners(window);
    }

    public static void RoundCorners(nint window)
    {
        int round = 2;
        DwmSetWindowAttribute(window, 33, ref round, sizeof(int));
    }

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi; // the largest member: gives the union its size
        [FieldOffset(0)] public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nint dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint hwnd, int id);
    /// <summary>What the key types in the current keyboard layout, or null.</summary>
    public static char? CharacterOf(Key key) =>
        (char)(MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 2) & 0x7FFF) is > ' ' and var c ? c : null;

    /// <summary>How long nobody has touched the mouse or keyboard.</summary>
    public static TimeSpan IdleTime()
    {
        var last = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        return GetLastInputInfo(ref last) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - last.dwTime)) : TimeSpan.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] public static extern int GetMessageTime();
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT point, uint flags);
    [StructLayout(LayoutKind.Sequential)] private struct DWM_BLURBEHIND
    {
        public uint dwFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fEnable;
        public nint hRgnBlur;
        [MarshalAs(UnmanagedType.Bool)] public bool fTransitionOnMaximized;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MARGINS { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(nint window, ref MARGINS margins);
    [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(nint hwnd, ref DWM_BLURBEHIND blur);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
