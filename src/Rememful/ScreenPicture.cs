using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace Rememful;

/// <summary>What is on all monitors at one moment. It only exists in memory, until the text in it has been read.</summary>
/// <param name="Bounds">In pixels; left or above the main monitor they are negative.</param>
internal sealed record ScreenPicture(BitmapSource Image, Rect Bounds)
{
    private const int Edge = 10;

    /// <exception cref="ExternalException">Windows does not allow it now, for example while it asks for permission.</exception>
    public static ScreenPicture Take()
    {
        var area = System.Windows.Forms.SystemInformation.VirtualScreen;
        using var bitmap = new Drawing.Bitmap(area.Width, area.Height, Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = Drawing.Graphics.FromImage(bitmap)) graphics.CopyFromScreen(area.Location, default, area.Size);
        var data = bitmap.LockBits(new(default, area.Size), Drawing.Imaging.ImageLockMode.ReadOnly, bitmap.PixelFormat);
        try
        {
            var image = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * area.Height, data.Stride);
            image.Freeze();
            return new(image, new Rect(area.X, area.Y, area.Width, area.Height));
        }
        finally { bitmap.UnlockBits(data); }
    }

    /// <summary>
    /// A part of it with a small edge in the colour that surrounds the text, because letters that touch the border of
    /// an image are read badly.
    /// </summary>
    /// <param name="area">In pixels from the top left corner of the picture.</param>
    public (byte[] Pixels, int Width, int Height) Cut(Int32Rect area)
    {
        int width = area.Width + 2 * Edge, height = area.Height + 2 * Edge;
        var inner = new int[area.Width * area.Height];
        new FormatConvertedBitmap(Image, PixelFormats.Bgr32, null, 0).CopyPixels(area, inner, area.Width * 4, 0);

        var border = new Dictionary<int, int>();
        void Count(int colour) => border[colour] = border.GetValueOrDefault(colour) + 1;
        for (int x = 0; x < area.Width; x++) { Count(inner[x]); Count(inner[^(x + 1)]); }
        for (int y = 0; y < area.Height; y++) { Count(inner[y * area.Width]); Count(inner[(y + 1) * area.Width - 1]); }

        var all = new int[width * height];
        Array.Fill(all, border.MaxBy(b => b.Value).Key);
        for (int y = 0; y < area.Height; y++) Array.Copy(inner, y * area.Width, all, (y + Edge) * width + Edge, area.Width);
        return (MemoryMarshal.AsBytes<int>(all).ToArray(), width, height);
    }
}
