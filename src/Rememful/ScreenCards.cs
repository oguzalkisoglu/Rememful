using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Rememful;

/// <summary>Items kept on the screen as small cards in front of all windows, until they are closed. They do not survive a restart.</summary>
internal sealed class ScreenCards
{
    private const int LongestText = 3000;
    private const double Gap = 12;
    private readonly List<ScreenCard> _cards = [];

    public IReadOnlyList<ScreenCard> Open => _cards;
    /// <summary>Before a card is shown. The checks make it invisible.</summary>
    public Action<Window>? Preparing { get; set; }

    /// <summary>An item has only one card; asking again brings it to the front. False if there is nothing to show.</summary>
    public async Task<bool> KeepAsync(ClipItem item, byte[]? png, FontFamily font, double fontSize, nint near)
    {
        if (Find(item) is { } open) { open.Notice(); return true; }
        FrameworkElement content;
        if (png != null)
        {
            BitmapImage picture;
            // Sharp up to the width of a normal screen, but a huge picture does not have to stay in memory in full.
            try { picture = await Task.Run(() => HoverPreview.Decode(png, 2560)); }
            catch (Exception e) when (e is NotSupportedException or FileFormatException or IOException) { return false; }
            if (Find(item) != null) return true; // clicked twice
            double shrink = Math.Min(1, Math.Min(360.0 / picture.PixelWidth, 300.0 / picture.PixelHeight));
            content = new Image { Source = picture, Stretch = Stretch.Fill, Width = picture.PixelWidth * shrink, Height = picture.PixelHeight * shrink };
            RenderOptions.SetBitmapScalingMode(content, BitmapScalingMode.HighQuality);
        }
        else if (item.Text is { } text)
        {
            var words = new TextBlock
            {
                Text = (text.Length > LongestText ? text[..LongestText] + "…" : text).Trim(), FontFamily = font, FontSize = fontSize,
                TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(16, 12, 30, 14),
            };
            words.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            words.Measure(new Size(320, 420));
            (words.Width, words.Height) = (Math.Ceiling(words.DesiredSize.Width) - 46, Math.Ceiling(words.DesiredSize.Height) - 26);
            content = words;
        }
        else return false;

        var card = new ScreenCard(item, content);
        card.Closed += (_, _) => _cards.Remove(card);
        Preparing?.Invoke(card);
        var taken = _cards.Select(c => c.Bounds).ToList();
        _cards.Add(card);
        card.ShowIn(Native.WorkAreaOf(near), taken);
        return true;
    }

    public ScreenCard? Find(ClipItem item) => _cards.Find(c => c.Item == item);

    public void CloseAll()
    {
        foreach (var card in _cards.ToList()) card.Close();
    }

    /// <summary>From the top right corner down, and then to the left: the first place where no other card is.</summary>
    internal static Rect FreePlace(Rect area, Size size, IReadOnlyList<Rect> taken, double gap = Gap)
    {
        var tops = taken.Select(t => t.Bottom + gap).Append(area.Top + gap).Order().ToList();
        var rights = taken.Select(t => t.Left - gap).Append(area.Right - gap).OrderDescending().ToList();
        foreach (double right in rights)
            foreach (double top in tops)
            {
                var place = new Rect(new Point(right - size.Width, top), size);
                if (area.Contains(place) && !taken.Any(t => Rect.Inflate(t, gap / 2, gap / 2).IntersectsWith(place))) return place;
            }
        // Full: on top of the others, a little lower each time so that every card can be seen.
        double step = 28 * (taken.Count % 8);
        return new Rect(new Point(Math.Max(area.Left, area.Right - gap - size.Width - step), Math.Max(area.Top, Math.Min(area.Top + gap + step, area.Bottom - size.Height))), size);
    }
}

/// <summary>One item in a small window without a frame. It never takes the focus, so the user can go on typing beside it.</summary>
internal sealed class ScreenCard : Window
{
    private const double Smallest = 72; // room for the button that closes it
    private readonly Size _natural;
    private readonly Border _line;
    private readonly Button _close;
    private double _zoom = 1;
    private Point? _grip; // where the mouse holds the card, in pixels from its corner

    public ClipItem Item { get; }
    /// <summary>In pixels of the screen.</summary>
    public Rect Bounds { get; private set; }

    public ScreenCard(ClipItem item, FrameworkElement content)
    {
        Item = item;
        Title = "Rememful card";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = Focusable = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.SizeAll;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _natural = content.DesiredSize;

        // A solid button, because it may lie on any picture.
        _close = new Button
        {
            Content = "\uE711", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Width = 24, Height = 24, Padding = new(0),
            Margin = new(0, 5, 5, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Focusable = false, Cursor = Cursors.Hand, ToolTip = "Close", Visibility = Visibility.Hidden,
        };
        _close.SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        _close.SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        System.Windows.Automation.AutomationProperties.SetName(_close, "Close");
        _close.Click += (_, _) => Close();
        _line = new Border { BorderThickness = new(3), CornerRadius = new(8), Opacity = 0, IsHitTestVisible = false };
        _line.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
        var body = new Grid { Children = { new Viewbox { Child = content, Stretch = Stretch.Fill }, _line, _close } };
        body.SetResourceReference(Panel.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        Content = body;

        SourceInitialized += (_, _) => Native.MakeCard(Handle);
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => Resize(_zoom, null)); // on a monitor with another scale
        MouseEnter += (_, _) => _close.Visibility = Visibility.Visible;
        MouseLeave += (_, _) => _close.Visibility = Visibility.Hidden;
        MouseWheel += (_, e) => Resize(_zoom * Math.Pow(1.1, e.Delta / 120.0), Native.CursorPosition());
        MouseLeftButtonDown += (_, _) => { if (CaptureMouse()) Grip(Native.CursorPosition()); };
        MouseMove += (_, _) => { if (IsMouseCaptured) DragTo(Native.CursorPosition()); };
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        LostMouseCapture += (_, _) => _grip = null;
    }

    private nint Handle => new WindowInteropHelper(this).Handle;
    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private Size SizeAt(double zoom) => new(Math.Round(_natural.Width * zoom * Dpi), Math.Round(_natural.Height * zoom * Dpi));

    public void ShowIn(Rect area, IReadOnlyList<Rect> taken)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        Native.Place(handle, new Rect(area.TopLeft, new Size(100, 100))); // first on that monitor, to know its scale
        _zoom = Limit(1, area);
        MoveTo(ScreenCards.FreePlace(area, SizeAt(_zoom), taken));
        Show();
        MoveTo(Bounds);
        Notice();
    }

    /// <summary>Lights up its edge for a moment, so the eye finds it.</summary>
    public void Notice()
    {
        Native.BringToFront(Handle);
        _line.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(250) });
    }

    internal void Grip(Point cursor) => _grip = new Point(cursor.X - Bounds.X, cursor.Y - Bounds.Y);

    internal void DragTo(Point cursor)
    {
        if (_grip is { } grip) MoveTo(new Rect(new Point(cursor.X - grip.X, cursor.Y - grip.Y), Bounds.Size));
    }

    /// <summary>What is under the mouse stays there.</summary>
    internal void Resize(double zoom, Point? around)
    {
        zoom = Limit(zoom, Native.WorkAreaOf(Handle));
        var size = SizeAt(zoom);
        var fixedPoint = around ?? Bounds.TopLeft;
        double x = (fixedPoint.X - Bounds.X) / Bounds.Width, y = (fixedPoint.Y - Bounds.Y) / Bounds.Height;
        _zoom = zoom;
        MoveTo(new Rect(new Point(fixedPoint.X - x * size.Width, fixedPoint.Y - y * size.Height), size));
        if (_grip != null) Grip(Native.CursorPosition());
    }

    /// <summary>Never larger than the screen, nor too small to be found.</summary>
    private double Limit(double zoom, Rect area)
    {
        double most = Math.Min(area.Width / Dpi / _natural.Width, area.Height / Dpi / _natural.Height) * 0.95;
        double least = Math.Min(Smallest / Math.Max(_natural.Width, _natural.Height), 1);
        return Math.Clamp(zoom, Math.Min(least, most), Math.Max(least, most));
    }

    private void MoveTo(Rect place)
    {
        Bounds = new Rect(Math.Round(place.X), Math.Round(place.Y), place.Width, place.Height);
        Native.Place(Handle, Bounds);
    }
}
