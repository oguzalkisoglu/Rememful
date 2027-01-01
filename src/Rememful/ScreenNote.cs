using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Rememful;

/// <summary>A small message beside something on the screen. It never takes the focus and goes away by itself, or with a click.</summary>
internal sealed class ScreenNote : Window
{
    private const double Gap = 10;

    /// <param name="near">In pixels of the screen.</param>
    public ScreenNote(string title, string? text, Rect near, FontFamily font)
    {
        Title = "Rememful note";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = Focusable = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = font;
        var words = new StackPanel { Margin = new(14, 10, 14, 12), MaxWidth = 360, Children = { Line(title, 13, "AccentTextFillColorPrimaryBrush", FontWeights.SemiBold) } };
        if (text != null)
        {
            var shown = Line(text, 12, "TextFillColorPrimaryBrush", FontWeights.Normal);
            shown.Margin = new(0, 3, 0, 0);
            (shown.LineHeight, shown.MaxHeight) = (17, 4 * 17);
            words.Children.Add(shown);
        }
        Content = words;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        SourceInitialized += (_, _) =>
        {
            Native.MakeCard(Handle);
            Native.Move(Handle, near.BottomLeft); // first on that monitor, to know its scale
        };
        MouseDown += (_, _) => Close();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(text == null ? 4 : 3) };
        timer.Tick += (_, _) => { if (!IsMouseOver) Close(); }; // somebody is reading it
        Loaded += (_, _) =>
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Native.Move(Handle, PlaceFor(new Size(ActualWidth * scale, ActualHeight * scale), near, Native.WorkAreaAt(near.BottomLeft)));
            timer.Start();
        };
        Closed += (_, _) => timer.Stop();
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    private static TextBlock Line(string text, double size, string brush, FontWeight weight)
    {
        var line = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
        line.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return line;
    }

    /// <summary>Below what it belongs to, or above if there is no room, and always completely on the screen.</summary>
    internal static Point PlaceFor(Size size, Rect near, Rect screen)
    {
        double y = near.Bottom + Gap;
        if (y + size.Height > screen.Bottom) y = near.Top - Gap - size.Height;
        return new(Math.Max(screen.Left, Math.Min(near.Left, screen.Right - size.Width)),
            Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - size.Height - Gap)));
    }
}
