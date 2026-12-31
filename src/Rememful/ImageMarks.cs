using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rememful;

internal enum MarkTool { Arrow, Box, Blur }

/// <summary>One mark on an image, from where the mouse was pressed to where it was let go, in pixels of the image. A blurred area has no colour of its own.</summary>
internal sealed record Mark(MarkTool Tool, Point From, Point To, int Colour = 0);

/// <summary>An image and how marks look on it. The window and the finished image use the same drawing, so they cannot differ.</summary>
internal sealed class ImageMarks
{
    /// <summary>Easy to tell apart, and each can be seen on a light and on a dark image together with its edge.</summary>
    public static readonly IReadOnlyList<(string Name, SolidColorBrush Fill, SolidColorBrush Edge)> Colours =
    [
        ("Red", Frozen(Color.FromRgb(0xFF, 0x1F, 0x44)), Brushes.White),
        ("Orange", Frozen(Color.FromRgb(0xFF, 0x7A, 0x00)), Brushes.White),
        ("Yellow", Frozen(Color.FromRgb(0xFF, 0xE6, 0x00)), Frozen(Color.FromRgb(0x20, 0x20, 0x20))), // white around it could not be seen
        ("Green", Frozen(Color.FromRgb(0x00, 0xB8, 0x4A)), Brushes.White),
        ("Blue", Frozen(Color.FromRgb(0x0A, 0x84, 0xFF)), Brushes.White),
        ("Purple", Frozen(Color.FromRgb(0xB0, 0x26, 0xFF)), Brushes.White),
    ];
    private readonly byte[] _pixels; // blue, green, red, alpha

    public BitmapSource Source { get; }
    public int Width { get; }
    public int Height { get; }
    /// <summary>Follows the size of the image, or an arrow would be a hair on a large screenshot.</summary>
    public double Thickness { get; }

    public ImageMarks(BitmapSource source)
    {
        Source = source;
        (Width, Height) = (source.PixelWidth, source.PixelHeight);
        Thickness = Math.Clamp(Math.Sqrt((double)Width * Height) / 250, 3, 14);
        _pixels = new byte[4 * Width * Height];
        new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(_pixels, 4 * Width, 0);
    }

    /// <summary>Blurred areas first, so an arrow to one of them stays visible.</summary>
    public void Draw(DrawingContext d, IEnumerable<Mark> marks)
    {
        var all = marks.ToList();
        foreach (var mark in all.Where(m => m.Tool == MarkTool.Blur))
        {
            var blocks = BlocksOf(mark).ToList();
            if (blocks.Count == 0) continue;
            d.DrawRectangle(Frozen(blocks[0].Colour), null, AreaOf(mark)); // or the image would shine through between the blocks
            foreach (var (place, colour) in blocks) d.DrawRectangle(Frozen(colour), null, new Rect(place.X, place.Y, place.Width, place.Height));
        }
        DrawLines(d, all);
    }

    /// <summary>The image in its full size with the marks on it.</summary>
    public BitmapSource Render(IReadOnlyList<Mark> marks)
    {
        // What is blurred is replaced in the pixels themselves. Nothing of it is left in the result.
        var pixels = (byte[])_pixels.Clone();
        foreach (var mark in marks.Where(m => m.Tool == MarkTool.Blur))
            foreach (var (place, colour) in BlocksOf(mark))
                for (int y = place.Y; y < place.Y + place.Height; y++)
                    for (int x = place.X, i = 4 * (y * Width + x); x < place.X + place.Width; x++, i += 4)
                        (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (colour.B, colour.G, colour.R, 255);
        bool seeThrough = false;
        for (int i = 3; i < pixels.Length && !seeThrough; i += 4) seeThrough = pixels[i] < 255;
        BitmapSource result = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, pixels, 4 * Width);

        if (marks.Any(m => m.Tool != MarkTool.Blur))
        {
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (var d = visual.RenderOpen())
            {
                d.DrawImage(result, new Rect(0, 0, Width, Height));
                DrawLines(d, marks);
            }
            var drawn = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            drawn.Render(visual);
            result = drawn;
        }
        result = new FormatConvertedBitmap(result, seeThrough ? PixelFormats.Bgra32 : PixelFormats.Bgr24, null, 0);
        var copy = new CachedBitmap(result, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        copy.Freeze();
        return copy;
    }

    private void DrawLines(DrawingContext d, IEnumerable<Mark> marks)
    {
        double edge = Math.Max(1, Thickness / 3);
        foreach (var mark in marks)
        {
            var (_, fill, around) = Colours[mark.Colour];
            if (mark.Tool == MarkTool.Box)
            {
                var box = new Rect(mark.From, mark.To);
                d.DrawRoundedRectangle(null, new Pen(around, Thickness + 2 * edge), box, Thickness, Thickness);
                d.DrawRoundedRectangle(null, new Pen(fill, Thickness), box, Thickness, Thickness);
            }
            else if (mark.Tool == MarkTool.Arrow && ArrowOf(mark) is { } arrow)
            {
                d.DrawGeometry(null, new Pen(around, 2 * edge) { LineJoin = PenLineJoin.Round }, arrow);
                d.DrawGeometry(fill, null, arrow);
            }
        }
    }

    /// <summary>One outline for the line and its head. The tip is exactly where the mouse was let go.</summary>
    private Geometry? ArrowOf(Mark mark)
    {
        var way = mark.To - mark.From;
        double length = way.Length;
        if (length < 1) return null;
        way.Normalize();
        var side = new Vector(-way.Y, way.X);
        double head = Math.Min(5 * Thickness, length * 0.7), half = head * 0.45, line = Math.Min(Thickness, head / 3) / 2;
        var neck = mark.To - way * head * 0.85;
        var back = mark.To - way * head;
        var shape = new StreamGeometry();
        using (var s = shape.Open())
        {
            s.BeginFigure(mark.From + side * line, true, true);
            s.PolyLineTo([neck + side * line, back + side * half, mark.To, back - side * half, neck - side * line, mark.From - side * line], true, false);
        }
        shape.Freeze();
        return shape;
    }

    /// <summary>Whole pixels, rounded outwards and inside the image.</summary>
    internal Rect AreaOf(Mark mark)
    {
        double left = Math.Clamp(Math.Floor(Math.Min(mark.From.X, mark.To.X)), 0, Width), right = Math.Clamp(Math.Ceiling(Math.Max(mark.From.X, mark.To.X)), 0, Width);
        double top = Math.Clamp(Math.Floor(Math.Min(mark.From.Y, mark.To.Y)), 0, Height), bottom = Math.Clamp(Math.Ceiling(Math.Max(mark.From.Y, mark.To.Y)), 0, Height);
        return new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Small blocks can be turned back into text by trying out every letter. So a block is always larger than a few letters,
    /// and its colour is only a rough one. The pattern of lighter and darker blocks says nothing about what was there.
    /// </summary>
    internal IEnumerable<(Int32Rect Place, Color Colour)> BlocksOf(Mark mark)
    {
        var area = AreaOf(mark);
        int left = (int)area.X, top = (int)area.Y, width = (int)area.Width, height = (int)area.Height;
        if (width == 0 || height == 0) yield break;
        int size = Math.Max(32, Math.Max(Width, Height) / 40);
        int columns = Math.Max(1, width / size), rows = Math.Max(1, height / size);
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                int x = left + width * column / columns, y = top + height * row / rows;
                var place = new Int32Rect(x, y, left + width * (column + 1) / columns - x, top + height * (row + 1) / rows - y);
                yield return (place, RoughColour(place, (row + column) % 2 == 0 ? 4 : -4));
            }
    }

    private Color RoughColour(Int32Rect place, int shade)
    {
        long blue = 0, green = 0, red = 0, count = 0;
        // A part of the pixels is enough, and fast enough to follow the mouse.
        int stepX = Math.Max(1, place.Width / 24), stepY = Math.Max(1, place.Height / 24);
        for (int y = place.Y; y < place.Y + place.Height; y += stepY)
            for (int x = place.X; x < place.X + place.Width; x += stepX, count++)
            {
                int i = 4 * (y * Width + x);
                (blue, green, red) = (blue + _pixels[i], green + _pixels[i + 1], red + _pixels[i + 2]);
            }
        return Color.FromRgb(Rough(red), Rough(green), Rough(blue));
        byte Rough(long sum) => (byte)Math.Clamp(sum / count / 32 * 32 + 16 + shade, 0, 255);
    }

    private static SolidColorBrush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }
}
