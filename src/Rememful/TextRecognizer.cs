using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Rememful;

/// <summary>Reads text in images with the recognition built into Windows. Nothing leaves this PC.</summary>
public static class TextRecognizer
{
    private const double MaxPixels = 34e6; // a 4K screenshot at double size
    // Raise it when images are read better than before, so that all of them are read again.
    private const int Version = 2;

    /// <summary>The language Windows would use now and the version of this code, such as "en-US 2"; null when no language is installed.</summary>
    public static string? Language
    {
        get
        {
            try { return OcrEngine.TryCreateFromUserProfileLanguages() is { } engine ? $"{engine.RecognizerLanguage.LanguageTag} {Version}" : null; }
            catch (Exception e) // some editions of Windows come without it
            {
                ErrorLog.Write("text recognition", e);
                return null;
            }
        }
    }

    /// <summary>Returns "" when there is no text, and null when Windows has no recognition language installed.</summary>
    public static async Task<string?> ReadAsync(byte[] png) => await RecogniseAsync(png) is var (result, _, _)
        ? string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)) : null;

    private const double QuickPixels = 8e6; // more takes longer without being read better
    private static Task? _warm;

    /// <summary>Windows needs a moment for the first image, so let it start before there is one.</summary>
    public static void WarmUp() => _warm ??= Task.Run(async () =>
    {
        try { await ReadAsync(new byte[100 * 50 * 4], 100, 50); }
        catch (Exception e) { ErrorLog.Write("text recognition", e); } // the real image shows what is wrong
    });

    /// <summary>The same for pixels in memory (4 bytes each), as fast as possible. Somebody is waiting for it.</summary>
    public static async Task<string?> ReadAsync(byte[] pixels, int width, int height)
    {
        if (OcrEngine.TryCreateFromUserProfileLanguages() is not { } engine) return null;
        double scale = Math.Min(Math.Clamp(Math.Sqrt(QuickPixels / width / height), 1, 2), (double)OcrEngine.MaxImageDimension / Math.Max(width, height));
        if (scale != 1)
        {
            var source = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, pixels, width * 4);
            var scaled = new System.Windows.Media.Imaging.TransformedBitmap(source, new System.Windows.Media.ScaleTransform(scale, scale));
            (width, height) = (scaled.PixelWidth, scaled.PixelHeight);
            pixels = new byte[width * height * 4];
            scaled.CopyPixels(pixels, width * 4, 0);
        }
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        return string.Join(Environment.NewLine, (await engine.RecognizeAsync(bitmap)).Lines.Select(l => l.Text));
    }

    /// <summary>Every word with its place in the image; null when Windows has no recognition language installed.</summary>
    public static async Task<List<ImageWord>?> ReadWordsAsync(byte[] png) => await RecogniseAsync(png) is var (result, width, height)
        ? result.Lines.SelectMany(l => l.Words).Select(w => new ImageWord(w.Text, new System.Windows.Rect(
            w.BoundingRect.X / width, w.BoundingRect.Y / height, w.BoundingRect.Width / width, w.BoundingRect.Height / height))).ToList()
        : null;

    /// <summary>The size is that of the enlarged image, which the places in the result refer to.</summary>
    private static async Task<(OcrResult Result, double Width, double Height)?> RecogniseAsync(byte[] png)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null) return null;

        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);

        // Screen text is small for the recogniser, so enlarge it; very large images must shrink to its limit.
        double longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        double enlarge = Math.Clamp(Math.Sqrt(MaxPixels / decoder.PixelWidth / decoder.PixelHeight), 1, 2);
        double scale = Math.Min(enlarge, OcrEngine.MaxImageDimension / longest);
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, decoder.PixelWidth * scale),
            ScaledHeight = (uint)Math.Max(1, decoder.PixelHeight * scale),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return (await engine.RecognizeAsync(bitmap), bitmap.PixelWidth, bitmap.PixelHeight);
    }
}
