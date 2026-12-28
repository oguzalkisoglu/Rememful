using ZXing;

namespace Rememful.Tests;

public sealed class LinkTests
{
    [Theory]
    [InlineData("https://a.com/x?utm_source=n&utm_medium=mail", "https://a.com/x")]
    [InlineData("https://a.com/x?id=7&utm_source=n&page=2#part", "https://a.com/x?id=7&page=2#part")]
    [InlineData("https://a.com/x?fbclid=abc#part", "https://a.com/x#part")]
    [InlineData("https://a.com/?q=a%20b+c&GCLID=1", "https://a.com/?q=a%20b+c")]
    [InlineData("https://youtu.be/abc?si=xyz&t=42", "https://youtu.be/abc?t=42")]
    [InlineData("https://open.spotify.com/track/1?si=xyz", "https://open.spotify.com/track/1")]
    public void Tracking_is_removed(string link, string clean) => Assert.Equal(clean, ClipItem.FromText(link).WithoutTracking().Text);

    [Theory]
    [InlineData("https://a.com/x?id=7&&b=&c")]
    [InlineData("https://a.com/x?si=7")]                 // means something else here
    [InlineData("https://notyoutube.com/x?si=7")]
    [InlineData("https://a.com/x#?utm_source=n")]         // not a query
    [InlineData("https://a.com/x?next=utm_source")]
    [InlineData("see https://a.com/x?utm_source=n")]      // a text, not a link
    public void Everything_else_stays_as_it_is(string text)
    {
        var item = ClipItem.FromText(text, "<b>html</b>");
        Assert.Same(item, item.WithoutTracking());
    }

    [Fact]
    public void The_formatted_version_does_not_bring_the_tracking_back()
    {
        var clean = ClipItem.FromText("https://a.com/?utm_source=n", "<a href='https://a.com/?utm_source=n'>A</a>", "{rtf}").WithoutTracking();
        Assert.Equal((null, null), (clean.Html, clean.Rtf));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(250)]
    [InlineData(400)]
    [InlineData(QrCard.MaxLength)]
    public void A_qr_code_can_be_read_again(int length)
    {
        string link = "https://example.com/".PadRight(length, 'x');
        var code = QrCard.Draw(link);
        int size = code.PixelWidth, large = 4 * size;
        var squares = new byte[size * size];
        code.CopyPixels(squares, size, 0);
        var pixels = Enumerable.Range(0, large * large).Select(i => squares[i / large / 4 * size + i % large / 4]).ToArray();
        var read = new BarcodeReaderGeneric { Options = { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = true } }.Decode(new RGBLuminanceSource(pixels, large, large, RGBLuminanceSource.BitmapFormat.Gray8));
        Assert.Equal(link, read?.Text);
    }
}
