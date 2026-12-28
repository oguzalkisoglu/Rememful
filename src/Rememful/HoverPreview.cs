using System.Runtime;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Rememful;

/// <summary>
/// The enlarged image that grows out of a thumbnail, or the full text that grows out of a row, and shrinks
/// back into it. It is a separate window so it can be larger than the list, and it ignores the mouse: the
/// pointer stays on the row.
/// </summary>
public sealed class HoverPreview
{
    private const double Zoom = 6.75, MaxWidth = 1620, MaxHeight = 607, ShadowRoom = 48;
    private const int MaxTextLength = 4000;
    private static readonly TimeSpan GrowTime = TimeSpan.FromMilliseconds(450);
    private static readonly TimeSpan ShrinkTime = TimeSpan.FromMilliseconds(300);

    private readonly Window _owner;
    private readonly Window _window;
    private readonly Grid _card;
    private readonly Grid _full;
    private readonly Border _small;
    private readonly Border _imageLayer;
    private readonly WordMarks _marks = new() { LineWidth = 2, CornerRadius = new(8) };
    private readonly Border _textLayer;
    private readonly TextBlock _text;
    private readonly ImageBrush _image = new() { Stretch = Stretch.Uniform };
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private double _startScale;
    private double _startOpacity;
    private Vector _startOffset;
    private int _generation;

    public HoverPreview(Window owner)
    {
        _owner = owner;
        var back = new Border
        {
            CornerRadius = new(8),
            Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 8, Direction = 270, Opacity = 0.45 },
        };
        back.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush"); // behind transparent images
        _imageLayer = new Border { CornerRadius = new(8), Background = _image };
        _text = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
        _text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        _textLayer = new Border { CornerRadius = new(8), Padding = new(20, 16, 20, 16), BorderThickness = new(1), Child = _text };
        _textLayer.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        _full = new Grid { Children = { back, _imageLayer, _textLayer } };
        // The thumbnail itself lies on top at first and fades out. The large image flickers when it is drawn tiny.
        _small = new Border { CornerRadius = new(8) };
        _card = new Grid
        {
            RenderTransform = new TransformGroup { Children = { _scale, _move } },
            Children = { _full, _small, _marks }, // the marks on top, so they do not vanish while the thumbnail covers the image
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

        _window = new Window
        {
            Title = "Preview", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
            Topmost = true, IsHitTestVisible = false, Focusable = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Content = new Canvas { Children = { _card } },
        };
        // Not AllowsTransparency: that copies every frame through main memory, and the motion visibly stutters.
        _window.SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(new WindowInteropHelper(_window).Handle).AddHook(OnMessage);
            MakeSeeThrough();
        };
        Theme.Applied += RestoreSeeThrough;
    }

    /// <summary>The full text looks like the one in the list.</summary>
    public void SetText(FontFamily font, double size) => (_text.FontFamily, _text.FontSize) = (font, size);

    public bool IsOpen { get; private set; }
    internal Window Window => _window;
    internal FrameworkElement Card => _card;

    /// <summary>Needed after every Show too: the Windows 11 theme gives new windows an opaque backdrop.</summary>
    private void MakeSeeThrough()
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(_window).Handle);
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        _window.Background = Brushes.Transparent;
        Native.MakeOverlay(source.Handle);
    }

    /// <summary>A theme change gives every window an opaque backdrop again, which would show as a dark box.</summary>
    private void RestoreSeeThrough() => _window.Dispatcher.BeginInvoke(() => { if (_window.IsVisible) MakeSeeThrough(); });

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x84, HTTRANSPARENT = -1;
        const int WM_SETTINGCHANGE = 0x1A, WM_THEMECHANGED = 0x31A, WM_DWMCOLORIZATIONCOLORCHANGED = 0x320;
        if (msg is WM_SETTINGCHANGE or WM_THEMECHANGED or WM_DWMCOLORIZATIONCOLORCHANGED) RestoreSeeThrough();
        if (msg != WM_NCHITTEST) return 0;
        handled = true;
        return HTTRANSPARENT;
    }

    /// <summary>Decoding happens in the background, so the list never stutters.</summary>
    public async Task ShowImageAsync(FrameworkElement thumbnail, byte[] png, IReadOnlyList<Rect>? marks = null)
    {
        int generation = ++_generation;
        var (area, dpi) = ScreenArea();
        var from = BoundsOf(thumbnail, dpi);
        double zoom = Math.Min(Zoom, Math.Min(
            Math.Min(MaxWidth, 0.92 * area.Width) / from.Width,
            Math.Min(MaxHeight, 0.92 * area.Height) / from.Height));
        var size = new Size(from.Width * zoom, from.Height * zoom);

        var bitmap = await Task.Run(() => Decode(png, (int)Math.Ceiling(size.Width * dpi)));
        if (generation != _generation || !IsOnScreen(thumbnail)) return;

        // Grow around the thumbnail's centre, but stay on the screen.
        from = BoundsOf(thumbnail, dpi); // the list may have scrolled meanwhile
        var to = new Rect(
            Math.Clamp(from.X + (from.Width - size.Width) / 2, area.Left, area.Right - size.Width),
            Math.Clamp(from.Y + (from.Height - size.Height) / 2, area.Top, area.Bottom - size.Height),
            size.Width, size.Height);

        _image.ImageSource = bitmap;
        _marks.Places = marks;
        _marks.Aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
        _small.Background = (thumbnail as Border)?.Background;
        _imageLayer.Visibility = Visibility.Visible;
        _textLayer.Visibility = Visibility.Collapsed;
        await GrowAsync(from.TopLeft, 1 / zoom, startOpacity: 1, to, dpi, generation);
    }

    /// <summary>Opens beside the list, so the rows stay readable. The searched words are marked and always in view.</summary>
    public async Task ShowTextAsync(FrameworkElement row, string text, string query = "")
    {
        int generation = ++_generation;
        if (!IsOnScreen(row)) return;
        var (area, dpi) = ScreenArea();
        const double gap = 12, startScale = 0.4;

        var room = new Size(Math.Min(480 * Math.Max(1, _text.FontSize / 13), area.Width), Math.Min(560, area.Height * 0.85));
        if (MarkedText.Find(text, query) is { } match && !Fits(text, match.Start + match.Length, room))
            text = MarkedText.StartingNear(text, match.Start, before: 200);
        _marks.Places = null;
        Highlight.SetContent(_text, new(text.Length > MaxTextLength ? text[..MaxTextLength] + "…" : text, query));
        _imageLayer.Visibility = Visibility.Collapsed;
        _textLayer.Visibility = Visibility.Visible;
        _textLayer.Measure(room);
        var size = _textLayer.DesiredSize;

        var list = BoundsOf(_owner, dpi);
        var rowBounds = BoundsOf(row, dpi);
        double middle = rowBounds.Y + rowBounds.Height / 2;
        bool right = list.Right + gap + size.Width <= area.Right;
        double x = right ? list.Right + gap : Math.Max(area.Left, list.Left - gap - size.Width);
        var to = new Rect(new Point(x, Math.Clamp(middle - size.Height / 2, area.Top, area.Bottom - size.Height)), size);
        // It starts small at the edge of the list, level with the row.
        var start = new Point(right ? to.Left : to.Right - size.Width * startScale, middle - size.Height * startScale / 2);
        await GrowAsync(start, startScale, startOpacity: 0, to, dpi, generation);
    }

    /// <summary>Whether the first <paramref name="length"/> characters are visible in a preview of that size.</summary>
    private bool Fits(string text, int length, Size room)
    {
        if (length > MaxTextLength) return false;
        var padding = _textLayer.Padding;
        var start = new TextBlock { Text = text[..length], FontSize = _text.FontSize, FontFamily = _text.FontFamily, TextWrapping = TextWrapping.Wrap };
        start.Measure(new Size(room.Width - padding.Left - padding.Right - 2, double.PositiveInfinity));
        // One line less, because the last visible line may end in "…".
        return start.DesiredSize.Height + 2 * _text.FontSize <= room.Height - padding.Top - padding.Bottom;
    }

    // All positions are in units of the owner's monitor scale.
    private (Rect Area, double Dpi) ScreenArea()
    {
        double dpi = VisualTreeHelper.GetDpi(_owner).DpiScaleX;
        var work = Native.WorkAreaOf(new WindowInteropHelper(_owner).Handle);
        return (new Rect(work.X / dpi, work.Y / dpi, work.Width / dpi, work.Height / dpi), dpi);
    }

    private static bool IsOnScreen(FrameworkElement e) => e.IsVisible && PresentationSource.FromVisual(e) != null;

    private static Rect BoundsOf(FrameworkElement e, double dpi)
    {
        // Both corners, because the list can be scaled.
        Point start = e.PointToScreen(new Point()), end = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight));
        return new Rect(start.X / dpi, start.Y / dpi, (end.X - start.X) / dpi, (end.Y - start.Y) / dpi);
    }

    private async Task GrowAsync(Point start, double startScale, double startOpacity, Rect to, double dpi, int generation)
    {
        var bounds = Rect.Union(new Rect(start, new Size(to.Width * startScale, to.Height * startScale)), to);
        bounds.Inflate(ShadowRoom, ShadowRoom);

        (_card.Width, _card.Height) = (to.Width, to.Height);
        Canvas.SetLeft(_card, to.X - bounds.X);
        Canvas.SetTop(_card, to.Y - bounds.Y);
        // Drawn once at full size and then only scaled by the graphics card, which keeps the motion smooth.
        _full.CacheMode = new BitmapCache(dpi);
        _marks.CacheMode = _marks.Places is { Count: > 0 } ? new BitmapCache(dpi) : null;
        (_startScale, _startOffset, _startOpacity) = (startScale, start - to.TopLeft, startOpacity);

        JumpToStart();
        if (_window.Owner == null) _window.Owner = _owner;
        Native.Place(new WindowInteropHelper(_window).EnsureHandle(),
            new Rect(bounds.X * dpi, bounds.Y * dpi, bounds.Width * dpi, bounds.Height * dpi));
        IsOpen = true; // before Show, so that a Close during it is not missed
        _window.Show();
        if (generation != _generation) { HideWindow(); return; }
        MakeSeeThrough();
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency; // no long memory clean-up while moving
        // Let the first, slowest frame be drawn while the image still covers the thumbnail exactly.
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
        if (generation != _generation) return;
        Animate(1, new Vector(), GrowTime);
    }

    /// <summary>
    /// Shrinks back to where it came from, also from the middle of growing. Safe to call at any time and
    /// any number of times: whatever happens, the window ends up hidden.
    /// </summary>
    public void Close(bool animate = true)
    {
        _generation++; // cancels an image that is still being decoded
        bool wasOpen = IsOpen;
        IsOpen = false;
        if (!_window.IsVisible) return;
        if (!animate) HideWindow();
        else if (wasOpen) Animate(_startScale, _startOffset, ShrinkTime, () => { if (!IsOpen) HideWindow(); });
        // Otherwise it is already shrinking, and that animation hides it.
    }

    private void HideWindow()
    {
        _window.Hide();
        GCSettings.LatencyMode = GCLatencyMode.Interactive;
        _image.ImageSource = null; // full-size images are large
        Highlight.SetContent(_text, null);
        _full.CacheMode = _marks.CacheMode = null;
        _marks.Places = null;
        _small.Background = null;
    }

    // Set directly: an animation, even a zero-length one, only takes effect a frame later.
    private void JumpToStart()
    {
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            _scale.BeginAnimation(property, null);
            _scale.SetValue(property, _startScale);
        }
        _move.BeginAnimation(TranslateTransform.XProperty, null);
        _move.BeginAnimation(TranslateTransform.YProperty, null);
        (_move.X, _move.Y) = (_startOffset.X, _startOffset.Y);
        _small.BeginAnimation(UIElement.OpacityProperty, null);
        _small.Opacity = 1;
        _card.BeginAnimation(UIElement.OpacityProperty, null);
        _card.Opacity = _startOpacity;
    }

    // Animations start from the current value, so changing direction half-way does not jump.
    private void Animate(double scale, Vector offset, TimeSpan time, Action? done = null)
    {
        var ease = new ZoomEase(scale / _scale.ScaleX) { EasingMode = EasingMode.EaseIn };
        if (!SystemParameters.ClientAreaAnimation) time = TimeSpan.Zero;
        DoubleAnimation To(double value) => new(value, time) { EasingFunction = ease };
        var last = To(offset.Y);
        if (done != null) last.Completed += (_, _) => done();
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, To(scale));
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, To(scale));
        _move.BeginAnimation(TranslateTransform.XProperty, To(offset.X));
        _move.BeginAnimation(TranslateTransform.YProperty, last);
        _small.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(scale < 1 ? 1 : 0, time * 0.6)
        {
            BeginTime = scale < 1 ? time * 0.4 : TimeSpan.Zero,
        });
        _card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(scale < 1 ? _startOpacity : 1, time * 0.6));
    }

    internal static BitmapImage Decode(byte[] png, int width)
    {
        var info = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int original = info.Frames[0].PixelWidth;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        if (width < original) image.DecodePixelWidth = width;
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>
    /// Growing is a spring without overshoot (soft start, long soft landing); shrinking is a plain slow-fast-slow.
    /// Both move evenly in zoom factor, not in pixels. Otherwise a small image seems to leap, because each
    /// step is large compared to its size.
    /// </summary>
    private sealed class ZoomEase(double ratio) : EasingFunctionBase
    {
        private const double Speed = 8.4; // for the whole animation, not per second

        protected override double EaseInCore(double t)
        {
            double progress = ratio > 1 ? Spring(t) / Spring(1) : (1 - Math.Cos(Math.PI * t)) / 2;
            return Math.Abs(ratio - 1) < 0.01 ? progress : (Math.Pow(ratio, progress) - 1) / (ratio - 1);
        }

        private static double Spring(double t) => 1 - (1 + Speed * t) * Math.Exp(-Speed * t);

        protected override Freezable CreateInstanceCore() => new ZoomEase(ratio);
    }
}
