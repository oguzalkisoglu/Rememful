using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rememful;

/// <summary>
/// Ready-made pictures of soft colours behind the list. Each is a tiny picture in "Backgrounds", one dot for every
/// patch of colour, which is blended smoothly here. Dark mode gets a deep version of the same colours.
/// </summary>
public static class Backdrop
{
    /// <summary>In the order of the settings: many colours first, then from blue through green, yellow, orange and brown to grey, and pink.</summary>
    public static readonly string[] Names = [
        "Daydream", "Prism", "Neon", "Tropic", "Autumn", "Beach", "Peacock",
        "Sky", "Glacier", "Ocean", "Denim", "Lagoon", "Aurora", "Mint", "Meadow", "Forest", "Olive",
        "Lemon", "Citrus", "Honey", "Peach", "Ember", "Sunset", "Copper", "Coffee", "Sand", "Paper", "Pebble", "Storm",
        "Rose", "Candy", "Orchid", "Dusk"];

    private const int Full = 12, Small = 2; // pixels for every dot
    private static readonly ConcurrentDictionary<(string, bool, int), BitmapSource> Made = [];

    public static bool Exists(string name) => Names.Contains(name);

    public static BitmapSource Picture(string name, bool dark, bool sample = false)
    {
        int scale = sample ? Small : Full;
        return Made.GetOrAdd((name, dark, scale), _ => Blend(Readable(name), dark, scale));
    }

    /// <summary>Fixed at the top, so the picture stays where it is when the window grows or shrinks with its items.</summary>
    public static ImageBrush Brush(string name, bool dark, bool sample = false)
    {
        var brush = new ImageBrush(Picture(name, dark, sample)) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        brush.Freeze();
        return brush;
    }

    /// <summary>Plain grey on a PC that cannot read the picture.</summary>
    private static BitmapSource Readable(string name)
    {
        try { return Dots(name); }
        catch (Exception e)
        {
            ErrorLog.Write($"background {name}", e);
            return BitmapSource.Create(2, 3, 96, 96, PixelFormats.Bgr24, null, Enumerable.Repeat((byte)0xD0, 18).ToArray(), 6);
        }
    }

    private static BitmapSource Dots(string name)
    {
        using var file = typeof(Backdrop).Assembly.GetManifestResourceStream($"Backgrounds/{name}.png")!;
        return new FormatConvertedBitmap(BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Bgr24, null, 0);
    }

    private static BitmapSource Blend(BitmapSource dots, bool dark, int scale)
    {
        int columns = dots.PixelWidth, rows = dots.PixelHeight, width = columns * scale, height = rows * scale;
        var from = new byte[columns * rows * 3];
        dots.CopyPixels(from, columns * 3, 0);

        // First sideways, then downwards; between two dots the colour follows a smooth curve.
        var wide = new double[width * rows * 3];
        for (int x = 0; x < width; x++)
        {
            var (first, weights) = Curve(x, scale);
            for (int y = 0; y < rows; y++)
                for (int c = 0; c < 3; c++)
                    for (int k = 0; k < 4; k++)
                        wide[(y * width + x) * 3 + c] += weights[k] * from[(y * columns + Math.Clamp(first + k, 0, columns - 1)) * 3 + c];
        }
        var to = new byte[width * height * 3];
        var random = new Random(1); // a trace of noise, or such slow changes of colour would show as stripes
        var colour = new double[3];
        for (int y = 0; y < height; y++)
        {
            var (first, weights) = Curve(y, scale);
            for (int x = 0; x < width; x++)
            {
                for (int c = 0; c < 3; c++)
                {
                    colour[c] = 0;
                    for (int k = 0; k < 4; k++) colour[c] += weights[k] * wide[(Math.Clamp(first + k, 0, rows - 1) * width + x) * 3 + c];
                }
                double grey = (colour[0] + colour[1] + colour[2]) / 3, noise = random.NextDouble();
                for (int c = 0; c < 3; c++)
                {
                    double value = dark ? 6 + 0.25 * (grey + 1.6 * (colour[c] - grey)) : colour[c];
                    to[(y * width + x) * 3 + c] = (byte)Math.Clamp(value + noise, 0, 255);
                }
            }
        }
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, to, width * 3);
        picture.Freeze();
        return picture;
    }

    /// <summary>The first of the four dots that a point lies between, and how much each of them counts (a cubic B-spline).</summary>
    private static (int First, double[] Weights) Curve(int position, int scale)
    {
        double at = (position + 0.5) / scale - 0.5, dot = Math.Floor(at), t = at - dot;
        return ((int)dot - 1,
            [(1 - t) * (1 - t) * (1 - t) / 6, (3 * t * t * t - 6 * t * t + 4) / 6, (-3 * t * t * t + 3 * t * t + 3 * t + 1) / 6, t * t * t / 6]);
    }
}
