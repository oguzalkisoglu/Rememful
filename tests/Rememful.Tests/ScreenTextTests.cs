using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rememful.Tests;

public class ScreenTextTests
{
    [Fact]
    public void The_part_gets_an_edge_in_the_colour_around_the_text()
    {
        int[] pixels = [1, 1, 1, 1, 1, 9, 5, 1, 1, 1, 1, 1]; // 4 × 3, two letters in the middle
        var image = BitmapSource.Create(4, 3, 96, 96, PixelFormats.Bgr32, null, pixels, 16);
        var (cut, width, height) = new ScreenPicture(image, new Rect(0, 0, 4, 3)).Cut(new Int32Rect(0, 0, 3, 3));
        Assert.Equal((23, 23), (width, height));
        int At(int x, int y) => BitConverter.ToInt32(cut, (y * width + x) * 4) & 0xFFFFFF;
        Assert.Equal(1, At(0, 0));
        Assert.Equal(1, At(22, 22));
        Assert.Equal(9, At(11, 11));
        Assert.Equal(5, At(12, 11));
    }

    [Theory]
    [InlineData(100, 100, 100, 160)] // below
    [InlineData(100, 950, 100, 850)] // no room: above
    [InlineData(950, 100, 700, 160)] // not beyond the right edge
    public void The_note_is_beside_the_box_and_on_the_screen(double x, double y, double left, double top) =>
        Assert.Equal(new Point(left, top), ScreenNote.PlaceFor(new Size(300, 90), new Rect(x, y, 50, 50), new Rect(0, 0, 1000, 1030)));
}
