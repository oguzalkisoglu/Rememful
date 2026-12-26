using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRemember.Tests;

/// <summary>These use in-memory data objects and never touch the real clipboard.</summary>
public class ClipboardFormatsTests
{
    private static void Sta(Action test)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { test(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new Exception(error.ToString(), error);
    }

    private static BitmapSource Pixels(int w, int h, params byte[] bgra)
    {
        var all = Enumerable.Repeat(bgra, w * h).SelectMany(p => p).ToArray();
        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, all, w * 4);
    }

    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing", 1, true)]
    [InlineData("Clipboard Viewer Ignore", 1, true)]
    [InlineData("CanIncludeInClipboardHistory", 0, true)]
    [InlineData("CanIncludeInClipboardHistory", 1, false)]
    [InlineData("Something else", 0, false)]
    public void Recognises_private_markers(string format, int value, bool expected) => Sta(() =>
    {
        var data = new DataObject();
        data.SetText("pw");
        data.SetData(format, new MemoryStream(BitConverter.GetBytes(value)));
        Assert.Equal(expected, ClipboardFormats.IsPrivate(data));
    });

    [Fact]
    public void Text_wins_over_an_image_and_keeps_its_formatting() => Sta(() =>
    {
        var data = new DataObject();
        data.SetText("cell");
        data.SetData(DataFormats.Html, "<b>cell</b>");
        data.SetImage(Pixels(2, 2, 1, 2, 3, 255));
        var item = ClipboardFormats.Read(data)!.Encode().Item;
        Assert.Equal((ClipKind.Text, "cell", "<b>cell</b>"), (item.Kind, item.Text, item.Html));

        Assert.True(ClipboardFormats.Write(item, null, plainText: false)!.GetDataPresent(DataFormats.Html));
        var plain = ClipboardFormats.Write(item, null, plainText: true)!;
        Assert.False(plain.GetDataPresent(DataFormats.Html));
        Assert.True(plain.GetDataPresent(ClipboardFormats.OwnMarker));
    });

    [Fact]
    public void An_image_with_an_empty_alpha_channel_stays_visible() => Sta(() =>
    {
        var data = new DataObject();
        data.SetImage(Pixels(1000, 10, 10, 20, 30, 0));
        var (item, png) = ClipboardFormats.Read(data)!.Encode();
        Assert.Equal((ClipKind.Image, 1000, 10), (item.Kind, item.Width, item.Height));
        var pixel = new byte[4];
        new FormatConvertedBitmap(ClipboardFormats.DecodePng(new MemoryStream(png!)), PixelFormats.Bgra32, null, 0)
            .CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        Assert.Equal([10, 20, 30, 255], pixel);
        Assert.NotNull(ClipboardFormats.Write(item, png, false));
    });

    [Fact]
    public void A_png_screenshot_can_be_encoded_on_another_thread() => Sta(() =>
    {
        var data = new DataObject();
        data.SetData("PNG", new MemoryStream(ClipboardFormats.EncodePng(Pixels(300, 200, 10, 20, 30, 128))));
        var capture = ClipboardFormats.Read(data)!;
        var (item, png) = Task.Run(capture.Encode).GetAwaiter().GetResult();
        Assert.Equal((300, 200), (item.Width, item.Height));
        var pixel = new byte[4];
        new FormatConvertedBitmap(ClipboardFormats.DecodePng(new MemoryStream(png!)), PixelFormats.Bgra32, null, 0)
            .CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        Assert.Equal([10, 20, 30, 128], pixel); // transparency is kept
    });

    [Fact]
    public void Files_that_no_longer_exist_are_not_pasted() => Sta(() =>
    {
        var here = Path.GetTempFileName();
        try
        {
            var data = ClipboardFormats.Write(ClipItem.FromFiles([here, here + ".gone"]), null, false)!;
            Assert.Equal([here], ClipboardFormats.Read(data)!.Item!.Files);
            Assert.Null(ClipboardFormats.Write(ClipItem.FromFiles([here + ".gone"]), null, false));
        }
        finally { File.Delete(here); }
    });

    [Fact]
    public void Blank_text_is_ignored() => Sta(() =>
    {
        var data = new DataObject();
        data.SetText(" \r\n");
        Assert.Null(ClipboardFormats.Read(data));
    });
}
