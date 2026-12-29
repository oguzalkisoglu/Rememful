using System.Windows.Media;

namespace Rememful.Tests;

public class BackdropTests
{
    [Fact]
    public void Text_is_readable_everywhere_on_every_background()
    {
        foreach (var name in Backdrop.Names)
            foreach (bool dark in new[] { true, false })
            {
                var picture = Backdrop.Picture(name, dark);
                int stride = picture.PixelWidth * 3;
                var pixels = new byte[stride * picture.PixelHeight];
                picture.CopyPixels(pixels, stride, 0);
                Color text = dark ? Colors.White : Theme.Parse("#1B1B1B"), ink = dark ? Colors.White : Colors.Black;
                for (int i = 0; i < pixels.Length; i += 3 * 97)
                {
                    var back = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]);
                    Assert.True(Theme.Contrast(text, back) >= 7, $"{name}, dark={dark}: text on {back}");
                    var grey = Theme.Mix(back, ink, dark ? 0.86 : 0.76); // see Look.Apply
                    Assert.True(Theme.Contrast(grey, back) >= 4.5, $"{name}, dark={dark}: grey text on {back}");
                }
            }
    }

    [Fact]
    public void A_background_that_does_not_exist_is_see_through()
    {
        Assert.Equal("", new Settings { Background = "Lava" }.Background);
        Assert.Equal("", new Settings { Background = null! }.Background);
        Assert.Equal("Daydream", new Settings { Background = "Daydream" }.Background);
    }
}
