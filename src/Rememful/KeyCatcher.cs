using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace Rememful;

/// <summary>
/// Gets keys before Windows does, which is the only way to use Tab while Alt is held. It exists only while the user
/// holds the keys that opened the list, and passes on every key that is not taken. Nothing is stored.
/// </summary>
internal sealed class KeyCatcher : IDisposable
{
    private readonly Func<Key, bool> _take;
    private readonly HookProcedure _procedure; // Windows does not keep it alive
    private readonly HashSet<int> _taken = [];
    private readonly TaskCompletionSource<Dispatcher> _started = new();

    /// <param name="take">Called on another thread for each key that goes down. Returns whether to keep it from everybody else.</param>
    public KeyCatcher(Func<Key, bool> take)
    {
        (_take, _procedure) = (take, OnKey);
        // Its own thread: every key press waits for the answer, and the list may be busy opening.
        var thread = new Thread(Run) { IsBackground = true, Name = "Keys while held" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private void Run()
    {
        const int WH_KEYBOARD_LL = 13;
        nint hook = SetWindowsHookEx(WH_KEYBOARD_LL, _procedure, GetModuleHandle(null), 0);
        _started.SetResult(Dispatcher.CurrentDispatcher);
        Dispatcher.Run();
        if (hook != 0) UnhookWindowsHookEx(hook);
    }

    private nint OnKey(int code, nint message, nint data)
    {
        if (code >= 0 && Handle(Marshal.ReadInt32(data), isDown: message is 0x100 or 0x104)) return 1; // WM_KEYDOWN, WM_SYSKEYDOWN
        return CallNextHookEx(0, code, message, data);
    }

    /// <summary>Whoever does not see a key go down must not see it come up either.</summary>
    internal bool Handle(int virtualKey, bool isDown)
    {
        if (!isDown) return _taken.Remove(virtualKey);
        if (!_take(KeyInterop.KeyFromVirtualKey(virtualKey))) return false;
        _taken.Add(virtualKey);
        return true;
    }

    public void Dispose() => _started.Task.ContinueWith(d => d.Result.BeginInvokeShutdown(DispatcherPriority.Send), TaskScheduler.Default);

    private delegate nint HookProcedure(int code, nint message, nint data);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")] private static extern nint SetWindowsHookEx(int kind, HookProcedure procedure, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
