using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace IRemember;

/// <summary>
/// Shows what the list leaves out (kind, size, program, time, folder) beside the mouse once that has rested on
/// an item for a while, and goes away as soon as the mouse moves on. It ignores the mouse and never takes the focus.
/// </summary>
internal sealed class DetailsTip
{
    private const double Tolerance = 4; // pixels; a hand on the mouse is never quite still

    // An image is enlarged first; its details follow once it has stopped growing.
    private static readonly TimeSpan RestTime = PopupWindow.ImageHoverTime, ImageRestTime = TimeSpan.FromSeconds(1);

    private readonly DispatcherTimer _timer = new();
    private readonly Popup _popup;
    private readonly Grid _lines = new() { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() } };
    private ClipRow? _row;

    public DetailsTip(UIElement list)
    {
        var card = new Border
        {
            Margin = new(6, 6, 18, 18), Padding = new(12, 8, 12, 9), CornerRadius = new(8), BorderThickness = new(1), Child = _lines,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.35 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "ControlStrongStrokeColorDefaultBrush");
        _popup = new Popup
        {
            Child = card, PlacementTarget = list, Placement = PlacementMode.Mouse, StaysOpen = true,
            AllowsTransparency = true, IsHitTestVisible = false, Focusable = false, PopupAnimation = PopupAnimation.Fade,
        };
        _timer.Tick += (_, _) => Open();
    }

    public FontFamily Font { get; set; } = new("Segoe UI");
    public double Zoom { get; set; } = 1;
    public bool IsOpen => _popup.IsOpen;
    internal FrameworkElement Card => (FrameworkElement)_popup.Child;
    internal Point OpenedAt { get; set; }

    /// <summary>The mouse moved over an item, or over something in the list that has no details (null).</summary>
    public void MouseMoved(ClipRow? row, Point cursor, bool onImage)
    {
        if (IsOpen && row == _row && (cursor - OpenedAt).Length < Tolerance) return;
        Close();
        _row = row;
        if (row == null) return;
        _timer.Interval = onImage ? ImageRestTime : RestTime;
        _timer.Start();
    }

    public void Close()
    {
        _timer.Stop();
        _popup.IsOpen = false;
    }

    private void Open()
    {
        _timer.Stop();
        if (_row == null) return;
        Fill(_row);
        OpenedAt = Native.CursorPosition();
        _popup.IsOpen = true;
    }

    public void BringToFront()
    {
        if (IsOpen && PresentationSource.FromVisual(_popup.Child) is HwndSource source) Native.BringToFront(source.Handle);
    }

    private void Fill(ClipRow row)
    {
        _lines.Children.Clear();
        _lines.RowDefinitions.Clear();
        foreach (var (name, value) in row.Details)
        {
            int line = _lines.RowDefinitions.Count;
            _lines.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Add(name, 0, "TextFillColorSecondaryBrush", new(0, 1, 14 * Zoom, 1));
            Add(value, 1, "TextFillColorPrimaryBrush", new(0, 1, 0, 1));

            void Add(string text, int column, string colour, Thickness margin)
            {
                var block = new TextBlock { Text = text, FontSize = 12 * Zoom, FontFamily = Font, Margin = margin, MaxWidth = 340 * Zoom, TextWrapping = TextWrapping.Wrap };
                block.SetResourceReference(TextBlock.ForegroundProperty, colour);
                Grid.SetRow(block, line);
                Grid.SetColumn(block, column);
                _lines.Children.Add(block);
            }
        }
    }
}
