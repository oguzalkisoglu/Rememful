using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace IRemember.LiveChecks;

/// <summary>What is really on the screen, and simulated keys.</summary>
internal static class Screen
{
    public static uint ForegroundProcess()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
        return process;
    }

    /// <summary>Presses keys together, holding them for a moment as a person does.</summary>
    public static async Task PressAsync(params byte[] keys)
    {
        foreach (byte key in keys) keybd_event(key, 0, 0, 0);
        await Task.Delay(150);
        foreach (byte key in keys.Reverse()) keybd_event(key, 0, 2, 0);
    }

    public static Int32Rect BoundsOf(nint window)
    {
        GetWindowRect(window, out var r);
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static void Resize(nint window, int width, int height) => SetWindowPos(window, 0, 0, 0, width, height, 0x16);

    /// <summary>Which part of a window Windows sees at a point: 1 is the inside, 10 to 17 are the edges.</summary>
    public static int HitTest(nint window, int x, int y) => (int)SendMessage(window, 0x84, 0, ((y & 0xFFFF) << 16) | (x & 0xFFFF));

    public static void Send(nint window, int message) => SendMessage(window, message, 0, 0);

    public static nint WindowAt(Point p) => WindowFromPoint(new POINT { X = (int)p.X, Y = (int)p.Y });

    public static nint HandleOf(Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>Red, green and blue of one real screen pixel.</summary>
    public static (int R, int G, int B) Pixel(Point p)
    {
        nint dc = GetDC(0);
        uint c = GetPixel(dc, (int)p.X, (int)p.Y);
        ReleaseDC(0, dc);
        return ((int)(c & 255), (int)(c >> 8 & 255), (int)(c >> 16 & 255));
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint window, int message, nint w, nint l);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);

    // ---- Windows that work normally but are not drawn on the screen ("cloaked", as on another virtual desktop)

    public static void MakeInvisible(System.Windows.Window window)
    {
        int cloak = 1;
        System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(
            new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(), 13, ref cloak, sizeof(int)));
        EnableWindow(HandleOf(window), false); // Windows never gives a disabled window the keyboard focus
    }

    /// <summary>Whether a window lies in front of another one.</summary>
    public static bool IsInFront(nint window, nint other)
    {
        const uint GW_HWNDNEXT = 2;
        for (nint next = window; next != 0; next = GetWindow(next, GW_HWNDNEXT))
            if (next == other) return true;
        return false;
    }
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);

    /// <summary>What Windows draws behind the window (3 = frosted glass), and how bright a pixel is once Windows has put both together.</summary>
    public static (int Backdrop, int Brightness) Surface(System.Windows.Window window, int x, int y)
    {
        DwmGetWindowAttribute(HandleOf(window), 38, out int backdrop, sizeof(int));
        using var picture = new System.Drawing.Bitmap(200, 60, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = System.Drawing.Graphics.FromImage(picture))
        {
            var dc = graphics.GetHdc();
            PrintWindow(HandleOf(window), dc, 2);
            graphics.ReleaseHdc(dc);
        }
        return (backdrop, picture.GetPixel(x, y).R);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);

    /// <summary>Ends the program at once if it ever takes the keyboard from the user.</summary>
    public static void StopIfFocused()
    {
        var watch = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };
        watch.Tick += (_, _) =>
        {
            if (ForegroundProcess() != Environment.ProcessId) return;
            Console.WriteLine("  FAIL  these checks took the keyboard focus, so they were stopped");
            Environment.Exit(1);
        };
        watch.Start();
    }

    public static bool IsShown(System.Windows.Window window)
    {
        System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(HandleOf(window), 14, out int cloaked, sizeof(int)));
        return window.IsVisible && cloaked == 0;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnableWindow(nint window, bool enable);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}
