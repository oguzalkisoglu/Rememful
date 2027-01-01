using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rememful;

/// <summary>Lies over all monitors, shows the picture that was taken of them a little darker, and lets the user drag a box.</summary>
internal sealed class ScreenSelection : Window
{
    private const double Smallest = 6; // anything less is a click
    private readonly Rect _bounds;
    private readonly nint _returnTo;
    private readonly Canvas _canvas;
    private readonly RectangleGeometry _hole = new();
    private readonly Rectangle _line = new() { StrokeThickness = 2, Visibility = Visibility.Collapsed };
    private readonly Border _hint;
    private readonly TaskCompletionSource<Int32Rect?> _chosen = new();
    private Point? _start;
    private bool _done;

    /// <summary>In pixels from the top left corner of the picture; null if the user gave up.</summary>
    public Task<Int32Rect?> Chosen => _chosen.Task;
    /// <summary>In pixels of the picture.</summary>
    internal Rect Box => _hole.Rect;

    /// <param name="returnTo">The window that gets the keyboard back afterwards, or 0.</param>
    public ScreenSelection(ScreenPicture picture, nint returnTo)
    {
        (_bounds, _returnTo) = (picture.Bounds, returnTo);
        Title = "Rememful: copy text from the screen";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;

        var image = new Image { Source = picture.Image, Stretch = Stretch.Fill, Width = _bounds.Width, Height = _bounds.Height };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var shade = new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromArgb(95, 0, 0, 0)),
            Data = new GeometryGroup { Children = { new RectangleGeometry(new Rect(_bounds.Size)), _hole } }, // even-odd: the box stays bright
        };
        _line.SetResourceReference(Shape.StrokeProperty, "AccentFillColorDefaultBrush");
        var words = new TextBlock { Text = "Drag a box over the text  ·  Esc: cancel", FontSize = 14 };
        words.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        _hint = new Border { Child = words, CornerRadius = new(8), Padding = new(16, 9, 16, 10), IsHitTestVisible = false };
        _hint.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        // Everything in it is measured in pixels, whatever the scale of the monitor.
        Content = _canvas = new Canvas { Children = { image, shade, _line, _hint }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };

        SourceInitialized += (_, _) => { HwndSource.FromHwnd(Handle).AddHook(OnMessage); Fit(); };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => { if (!_done) Fit(); });
        MouseLeftButtonDown += (_, _) => { if (CaptureMouse()) Start(Mouse()); };
        MouseMove += (_, _) => { if (IsMouseCaptured) DragTo(Mouse()); };
        MouseLeftButtonUp += (_, _) => { if (IsMouseCaptured) { DragTo(Mouse()); LetGo(); ReleaseMouseCapture(); } };
        MouseRightButtonUp += (_, _) => Finish(null);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Finish(null); } };
        Deactivated += (_, _) => Finish(null);
        Closed += (_, _) => Finish(null);

        Point Mouse() => Native.CursorPosition() - (Vector)_bounds.TopLeft;
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    private void Fit()
    {
        Native.Place(Handle, _bounds);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _canvas.RenderTransform = new ScaleTransform(1 / scale, 1 / scale);
        // At the top of the monitor the user looks at, as large as other text there.
        var monitor = Native.WorkAreaAt(Native.CursorPosition());
        _hint.LayoutTransform = new ScaleTransform(scale, scale);
        _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_hint, monitor.X - _bounds.X + (monitor.Width - _hint.DesiredSize.Width) / 2);
        Canvas.SetTop(_hint, monitor.Y - _bounds.Y + 40 * scale);
    }

    internal void Start(Point at)
    {
        _start = at;
        _hint.Visibility = Visibility.Collapsed;
        DragTo(at);
    }

    internal void DragTo(Point at)
    {
        if (_start is not { } start) return;
        _hole.Rect = Rect.Intersect(new Rect(start, at), new Rect(_bounds.Size));
        var box = _hole.Rect;
        _line.Visibility = box.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (box.IsEmpty) return;
        (_line.Width, _line.Height) = (box.Width + 4, box.Height + 4); // around the box, not on the text
        Canvas.SetLeft(_line, box.X - 2);
        Canvas.SetTop(_line, box.Y - 2);
    }

    /// <summary>A mere click changes nothing, so the user can try again.</summary>
    internal void LetGo()
    {
        _start = null;
        var box = _hole.Rect;
        if (!box.IsEmpty && box.Width >= Smallest && box.Height >= Smallest)
        {
            Finish(new Int32Rect((int)box.X, (int)box.Y, (int)box.Width, (int)box.Height));
            return;
        }
        _hole.Rect = Rect.Empty;
        _line.Visibility = Visibility.Collapsed;
        _hint.Visibility = Visibility.Visible;
    }

    internal void Finish(Int32Rect? area)
    {
        if (_done) return;
        _done = true;
        if (_returnTo != 0 && IsActive) Native.SetForegroundWindow(_returnTo); // Windows only allows it while this one is in front
        Close();
        _chosen.TrySetResult(area);
    }

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // Alt may still be held when this opens. Letting it go would start the window's menu, which keeps the mouse; see PopupWindow.
        const int WM_SYSCOMMAND = 0x0112, SC_KEYMENU = 0xF100;
        if (msg == WM_SYSCOMMAND && ((int)wParam & 0xFFF0) == SC_KEYMENU) handled = true;
        return 0;
    }
}
