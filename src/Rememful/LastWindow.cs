using System.Runtime.InteropServices;
using System.Text;

namespace Rememful;

/// <summary>
/// Knows the window the user worked in last. Opened from the tray or the Start menu, the list is in front of the
/// taskbar and not of that window, but it is still the one to paste into. Only its handle is kept, never what it shows.
/// </summary>
internal sealed class LastWindow : IDisposable
{
    private readonly WinEventProc _noted; // a field, or it would be collected while Windows still calls it
    private readonly nint _hook;
    private nint _last;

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
        return _last != 0 && IsWindowVisible(_last) && !IsIconic(_last) ? _last : 0;
    }

    private void Note(nint window)
    {
        if (window == 0) return;
        GetWindowThreadProcessId(window, out uint process);
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        if (process != Environment.ProcessId && !IsPassedThrough(name.ToString())) _last = window;
    }

    /// <summary>The taskbar, the hidden icons, the Start menu and the task switcher: only the way to this app.</summary>
    internal static bool IsPassedThrough(string windowClass) => windowClass is
        "" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
        or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "ForegroundStaging";

    public void Dispose() => UnhookWinEvent(_hook);

    private delegate void WinEventProc(nint hook, uint id, nint window, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int length);
}
