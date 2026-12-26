using System.Diagnostics;
using System.Windows;

namespace IRemember.LiveChecks;

/// <summary>
/// Checks that need real windows, which unit tests cannot have. Normally they are invisible and touch neither
/// the clipboard nor the keyboard focus, so the PC can be used meanwhile.
/// With --full they also drive the real program, which takes over the screen, clipboard and keyboard for a minute.
/// Usage: IRemember.LiveChecks [--full [path of the IRemember.exe to test]]
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        bool full = args.Contains("--full");
        // By default, test the copy built together with this program.
        string exe = Path.GetFullPath(args.FirstOrDefault(a => a != "--full") ?? Path.Combine(AppContext.BaseDirectory, "IRemember.exe"));
        if (full && Process.GetProcessesByName("IRemember").Length > 0)
        {
            Console.WriteLine("IRemember is running. Exit it first (right-click the tray icon), or it would record the test data.");
            return 2;
        }

        string dir = Path.Combine(Path.GetTempPath(), "IRememberLiveChecks", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            Theme.Apply(app, AppTheme.Dark, Palette.Default);
            try
            {
                using var clipboard = full ? ClipboardBackup.Take() : null;
                if (full) await new AppChecks(exe, dir).RunAsync();
                await new WindowChecks(dir, full).RunAsync();
            }
            catch (Exception e) { Check.That(false, "stopped by an error: " + e); }
            app.Shutdown();
        };
        app.Run();

        Directory.Delete(dir, recursive: true);
        Console.WriteLine($"\n{Check.Passed} passed, {Check.Failed} failed{(full ? "" : " (without the checks that need the screen; run with --full for all)")}");
        return Check.Failed == 0 ? 0 : 1;
    }
}

internal static class Check
{
    public static int Passed { get; private set; }
    public static int Failed { get; private set; }

    public static void That(bool ok, string what)
    {
        if (ok) Passed++; else Failed++;
        Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
    }

    public static void Same<T>(T expected, T actual, string what)
    {
        bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
        That(ok, ok ? what : $"{what}: expected '{expected}', got '{actual}'");
    }

    public static async Task<bool> Until(Func<bool> condition, int milliseconds = 5000)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < milliseconds; await Task.Delay(30))
            if (condition()) return true;
        return condition();
    }
}

/// <summary>Puts the user's clipboard back at the end. Refuses to start if that would not be possible.</summary>
internal sealed class ClipboardBackup : IDisposable
{
    private readonly DataObject? _data;
    private ClipboardBackup(DataObject? data) => _data = data;

    public static ClipboardBackup Take()
    {
        var current = Clipboard.GetDataObject();
        if (current == null || current.GetFormats().Length == 0) return new(null);
        if (ClipboardFormats.IsPrivate(current) || ClipboardFormats.Read(current) is not { } capture)
            throw new InvalidOperationException("The clipboard holds something that could not be put back. Copy some text first.");
        var (item, png) = capture.Encode();
        return new(ClipboardFormats.Write(item, png, plainText: false)
            ?? throw new InvalidOperationException("The clipboard holds files that no longer exist. Copy some text first."));
    }

    public void Dispose()
    {
        if (_data != null) Clipboard.SetDataObject(_data, copy: true);
        else Clipboard.Clear();
    }
}
