using System.Windows;
using System.Windows.Media;

namespace Rememful;

/// <summary>A word found in an image. The place is relative to the image: 0 is its left or top edge, 1 the opposite one.</summary>
public sealed record ImageWord(string Text, Rect Place);

/// <summary>
/// Lies over an image and puts a spotlight on places in it: they keep their colours and get a frame, the rest
/// is dimmed. A tint over the words would be hard to read on an image of a similar or clashing colour.
/// </summary>
public sealed class WordMarks : FrameworkElement
{
    public static readonly DependencyProperty PlacesProperty = DependencyProperty.Register(nameof(Places),
        typeof(IReadOnlyList<Rect>), typeof(WordMarks), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<Rect>? Places
    {
        get => (IReadOnlyList<Rect>?)GetValue(PlacesProperty);
        set => SetValue(PlacesProperty, value);
    }

    public static readonly DependencyProperty AspectProperty = DependencyProperty.Register(nameof(Aspect),
        typeof(double), typeof(WordMarks), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Width divided by height of the image. It is shown as large as fits, so there can be a margin beside it.</summary>
    public double Aspect
    {
        get => (double)GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    public double LineWidth { get; set; } = 1;
    /// <summary>That of the image, so the shade does not stick out at the corners.</summary>
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(WordMarks), new FrameworkPropertyMetadata(default(CornerRadius), FrameworkPropertyMetadataOptions.AffectsRender));
    public CornerRadius CornerRadius { get => (CornerRadius)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    private static readonly Brush Shade = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));

    public WordMarks() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc)
    {
        if (Places is not { Count: > 0 } places) return;
        double width = Math.Min(ActualWidth, ActualHeight * Aspect), height = width / Aspect;
        double left = (ActualWidth - width) / 2, top = (ActualHeight - height) / 2;
        var boxes = places.Select(place =>
        {
            var box = new Rect(left + place.X * width, top + place.Y * height, place.Width * width, place.Height * height);
            box.Inflate(1.5 * LineWidth, 1.5 * LineWidth);
            return box;
        }).ToList();

        var words = new GeometryGroup { FillRule = FillRule.Nonzero }; // boxes may overlap
        foreach (var box in boxes) words.Children.Add(new RectangleGeometry(box, LineWidth, LineWidth));
        var image = new RectangleGeometry(new Rect(left, top, width, height), CornerRadius.TopLeft, CornerRadius.TopLeft);
        dc.DrawGeometry(Shade, null, new CombinedGeometry(GeometryCombineMode.Exclude, image, words));

        // Two lines, so that the frame shows whatever colours the image and the theme have.
        var line = new Pen((Brush)FindResource("AccentFillColorDefaultBrush"), LineWidth);
        var outer = new Pen(Brushes.White, LineWidth / 2);
        foreach (var box in boxes)
        {
            dc.DrawRoundedRectangle(null, line, box, LineWidth, LineWidth);
            var around = Rect.Inflate(box, 0.75 * LineWidth, 0.75 * LineWidth);
            dc.DrawRoundedRectangle(null, outer, around, LineWidth, LineWidth);
        }
    }
}
