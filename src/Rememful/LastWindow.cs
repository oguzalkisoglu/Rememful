using System.Runtime.InteropServices;
using System.Text;

namespace Rememful;

/// <summary>
/// Knows the window the user worked in last. Opened from the tray or the Start menu, the list is in front of the
/// taskbar and not of that window, but it is still the one to paste into. Only handles are kept, never what they show.
/// </summary>
internal sealed class LastWindow : IDisposable
{
    private readonly WinEventProc _noted; // a field, or it would be collected while Windows still calls it
    private readonly nint _hook;
    private readonly List<nint> _recent = []; // the last one first

    public LastWindow()
    {
        Note(Native.GetForegroundWindow());
        _noted = (_, _, window, _, _, _, _) => Note(window);
        const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT_SKIPOWNPROCESS = 2;
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _noted, 0, 0, WINEVENT_OUTOFCONTEXT_SKIPOWNPROCESS);
    }

    /// <summary>The window to paste into, or 0 if there is none.</summary>
    public nint Get()
    {
        Note(Native.GetForegroundWindow()); // its event may still be on the way
        return _recent.Find(IsUsable); // 0 if there is none
    }

    private void Note(nint window)
    {
        if (window == 0) return;
        GetWindowThreadProcessId(window, out uint process);
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        if (process == Environment.ProcessId || IsPassedThrough(name.ToString())) return;
        _recent.Remove(window);
        _recent.Insert(0, window);
        if (_recent.Count > 8) _recent.RemoveAt(8);
    }

    /// <summary>Windows also has windows that nobody sees or can type in: without a size, hidden by the system, or only drawn over others.</summary>
    internal static bool IsUsable(nint window)
    {
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000, DWMWA_CLOAKED = 14;
        if (!IsWindowVisible(window) || IsIconic(window)) return false;
        if ((GetWindowLong(window, GWL_EXSTYLE) & (WS_EX_TRANSPARENT | WS_EX_NOACTIVATE)) != 0) return false;
        if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        return GetWindowRect(window, out var r) && r.Right > r.Left && r.Bottom > r.Top;
    }

    /// <summary>The taskbar, the hidden icons, the Start menu and the task switcher: only the way to this app.</summary>
    internal static bool IsPassedThrough(string windowClass) => windowClass.StartsWith("XamlExplorerHostIslandWindow") || windowClass is
        "" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
        or "Windows.UI.Core.CoreWindow" or "MultitaskingViewFrame" or "ForegroundStaging";

    public void Dispose() => UnhookWinEvent(_hook);

    private delegate void WinEventProc(nint hook, uint id, nint window, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out RECT rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int length);
}
