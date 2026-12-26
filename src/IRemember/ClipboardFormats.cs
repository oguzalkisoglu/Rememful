using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRemember;

/// <summary>What was read from the clipboard. Images still need encoding, which is slow.</summary>
public sealed record Capture(ClipItem? Item, BitmapSource? Bitmap)
{
    /// <summary>Safe to call on a background thread: the bitmap is frozen.</summary>
    public (ClipItem Item, byte[]? Png) Encode()
    {
        if (Bitmap == null) return (Item!, null);
        var png = ClipboardFormats.EncodePng(Bitmap);
        double scale = Math.Min(1, Math.Min(240.0 / Bitmap.PixelWidth, 120.0 / Bitmap.PixelHeight));
        var thumb = ClipboardFormats.EncodePng(new TransformedBitmap(Bitmap, new ScaleTransform(
            Math.Max(scale, 1.0 / Bitmap.PixelWidth), Math.Max(scale, 1.0 / Bitmap.PixelHeight))));
        return (ClipItem.FromImage(png, thumb, Bitmap.PixelWidth, Bitmap.PixelHeight), png);
    }
}

/// <summary>Converts between clipboard data and history items.</summary>
public static class ClipboardFormats
{
    /// <summary>Marks data this app placed on the clipboard, so it is not recorded again.</summary>
    public const string OwnMarker = "IRemember.Own";
    private const string Png = "PNG";
    private const int MaxTextLength = 5_000_000;
    private const int MaxFormattedLength = 1_000_000;

    /// <summary>Password managers use these formats to ask clipboard tools not to record.</summary>
    public static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false)) return true;
        if (data.GetDataPresent("Clipboard Viewer Ignore", false)) return true;
        const string canInclude = "CanIncludeInClipboardHistory";
        if (!data.GetDataPresent(canInclude, false)) return false;
        // A DWORD: 0 means "do not record". If it cannot be read, assume private.
        return data.GetData(canInclude, false) is not MemoryStream s || s.ToArray().All(b => b == 0);
    }

    /// <summary>Returns null when there is nothing worth recording.</summary>
    public static Capture? Read(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.FileDrop) &&
            data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            return new(ClipItem.FromFiles(files), null);

        // Text wins over images: Excel, for example, offers a picture of the cells as well.
        if (data.GetDataPresent(DataFormats.UnicodeText) &&
            data.GetData(DataFormats.UnicodeText) is string text && !string.IsNullOrWhiteSpace(text))
            return text.Length > MaxTextLength
                ? null
                : new(ClipItem.FromText(text, Formatted(data, DataFormats.Html), Formatted(data, DataFormats.Rtf)), null);

        var bitmap = ReadBitmap(data);
        return bitmap == null ? null : new(null, bitmap);
    }

    /// <summary>Returns null if the content is gone (image unreadable, or no file exists any more).</summary>
    public static DataObject? Write(ClipItem item, byte[]? png, bool plainText)
    {
        var data = new DataObject();
        data.SetData(OwnMarker, new MemoryStream([1]));
        switch (item.Kind)
        {
            case ClipKind.Text:
                data.SetText(item.Text!);
                if (!plainText && item.Html != null) data.SetData(DataFormats.Html, item.Html);
                if (!plainText && item.Rtf != null) data.SetData(DataFormats.Rtf, item.Rtf);
                break;
            case ClipKind.Files:
                var existing = item.Files.Where(Path.Exists).ToArray();
                if (existing.Length == 0) return null;
                var list = new StringCollection();
                list.AddRange(existing);
                data.SetFileDropList(list);
                break;
            case ClipKind.Image:
                if (png == null) return null;
                data.SetImage(DecodePng(new MemoryStream(png)));
                data.SetData(Png, new MemoryStream(png)); // keeps transparency
                break;
        }
        return data;
    }

    public static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public static BitmapSource DecodePng(Stream stream)
    {
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        // Even a frozen frame stays tied to this thread through its decoder, so copy the pixels out.
        var copy = new WriteableBitmap(frame);
        copy.Freeze();
        return copy;
    }

    private static string? Formatted(IDataObject data, string format)
    {
        try
        {
            return data.GetDataPresent(format, false) && data.GetData(format, false) is string s
                && s.Length <= MaxFormattedLength ? s : null;
        }
        catch (ExternalException) { return null; } // plain text is still worth keeping
    }

    private static BitmapSource? ReadBitmap(IDataObject data)
    {
        if (data.GetDataPresent(Png, false) && data.GetData(Png, false) is MemoryStream stream)
        {
            try { return DecodePng(stream); }
            catch (Exception e) when (e is FileFormatException or NotSupportedException) { }
        }

        if (!data.GetDataPresent(DataFormats.Bitmap) || data.GetData(DataFormats.Bitmap) is not BitmapSource source)
            return null;
        // Plain clipboard bitmaps often have a meaningless, all-zero alpha channel: drop it.
        var opaque = new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);
        var copy = new CachedBitmap(opaque, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        copy.Freeze();
        return copy;
    }
}
