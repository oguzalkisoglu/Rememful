using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rememful.Tests;

public class ImageMarksTests
{
    /// <summary>Fine black stripes on white, about as dense as text.</summary>
    private static BitmapSource Picture(int width, int height, double dpi = 96, byte alpha = 255)
    {
        var pixels = new byte[4 * width * height];
        for (int i = 0; i < width * height; i++)
        {
            pixels[4 * i] = pixels[4 * i + 1] = pixels[4 * i + 2] = (byte)(i % width % 5 == 0 ? 0 : 255);
            pixels[4 * i + 3] = alpha;
        }
        return BitmapSource.Create(width, height, dpi, dpi, PixelFormats.Bgra32, null, pixels, 4 * width);
    }

    private static Color[,] Read(BitmapSource image)
    {
        var bytes = new byte[4 * image.PixelWidth * image.PixelHeight];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(bytes, 4 * image.PixelWidth, 0);
        var all = new Color[image.PixelWidth, image.PixelHeight];
        for (int y = 0, i = 0; y < image.PixelHeight; y++)
            for (int x = 0; x < image.PixelWidth; x++, i += 4) all[x, y] = Color.FromArgb(bytes[i + 3], bytes[i + 2], bytes[i + 1], bytes[i]);
        return all;
    }

    private static bool IsRed(Color c) => c is { R: > 230, G: < 90, B: < 120 };

    [Theory]
    [InlineData(300, 200, 96)]
    [InlineData(1920, 1080, 144)]
    [InlineData(3840, 2160, 192)]
    [InlineData(400, 5000, 96)]
    public void Marks_are_exactly_where_they_were_drawn_in_full_size(int width, int height, double dpi)
    {
        var image = new ImageMarks(Picture(width, height, dpi));
        Point from = new(width * 0.1, height * 0.1), to = new(width * 0.8, height * 0.7);
        var arrow = Read(image.Render([new Mark(MarkTool.Arrow, from, to)]));
        Assert.Equal((width, height), (arrow.GetLength(0), arrow.GetLength(1)));
        var back = from - to;
        back.Normalize();
        var nearTip = to + back * 2.5 * image.Thickness; // inside the head
        Assert.True(IsRed(arrow[(int)nearTip.X, (int)nearTip.Y]));
        Assert.True(IsRed(arrow[(int)((from.X + to.X) / 2), (int)((from.Y + to.Y) / 2)]));
        var past = to - back * (image.Thickness + 3);
        Assert.False(IsRed(arrow[(int)past.X, (int)past.Y]));

        var before = Read(image.Source);
        var box = Read(image.Render([new Mark(MarkTool.Box, to, from)])); // also drawn backwards
        foreach (double x in new[] { from.X, to.X }) Assert.True(IsRed(box[(int)x, height / 2]));
        foreach (double y in new[] { from.Y, to.Y }) Assert.True(IsRed(box[width / 2, (int)y]));
        Assert.Equal(before[width / 2, height / 2], box[width / 2, height / 2]);
        Assert.Equal(before[1, 1], box[1, 1]);
    }

    [Fact]
    public void Every_colour_is_drawn_as_chosen_and_can_be_seen_against_its_edge()
    {
        var image = new ImageMarks(Picture(600, 400));
        for (int i = 0; i < ImageMarks.Colours.Count; i++)
        {
            var (name, fill, edge) = ImageMarks.Colours[i];
            Assert.Equal(fill.Color, Read(image.Render([new Mark(MarkTool.Arrow, new(100, 200), new(500, 200), i)]))[300, 200]);
            Assert.Equal(fill.Color, Read(image.Render([new Mark(MarkTool.Box, new(100, 100), new(500, 300), i)]))[300, 100]);
            Assert.True(Theme.Contrast(fill.Color, edge.Color) > 2.4, name);
        }
    }

    [Theory]
    [InlineData(40, 30, 240, 54)]
    [InlineData(-20, -20, 500, 400)]
    [InlineData(10.4, 10.4, 11.2, 11.2)]
    public void Nothing_is_left_of_what_is_blurred(double x1, double y1, double x2, double y2)
    {
        var image = new ImageMarks(Picture(300, 200));
        var mark = new Mark(MarkTool.Blur, new(x2, y2), new(x1, y1));
        var area = image.AreaOf(mark);
        var (before, after) = (Read(image.Source), Read(image.Render([mark])));
        var blocks = image.BlocksOf(mark).ToList();
        for (int y = 0; y < 200; y++)
            for (int x = 0; x < 300; x++)
            {
                bool inside = x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom;
                var expected = inside ? blocks.Single(b => x >= b.Place.X && x < b.Place.X + b.Place.Width && y >= b.Place.Y && y < b.Place.Y + b.Place.Height).Colour : before[x, y];
                Assert.Equal(expected, after[x, y]);
            }
        // A block is always wider than a few letters of a normal text, or as wide as all of the area.
        Assert.All(blocks, b => Assert.True(b.Place.Width >= 32 || b.Place.Width == area.Width));
    }

    [Fact]
    public void Two_different_texts_of_the_same_kind_look_the_same_when_blurred()
    {
        var one = Picture(300, 200);
        var other = new TransformedBitmap(one, new ScaleTransform(-1, 1)); // the stripes are elsewhere
        var mark = new Mark(MarkTool.Blur, new(20, 20), new(280, 60));
        Assert.Equal(new ImageMarks(one).BlocksOf(mark).ToList(), new ImageMarks(other).BlocksOf(mark).ToList());
    }

    [Fact]
    public void What_is_see_through_stays_so_but_not_where_it_is_blurred()
    {
        var after = Read(new ImageMarks(Picture(300, 200, alpha: 0)).Render([new Mark(MarkTool.Blur, new(0, 0), new(100, 100)), new Mark(MarkTool.Arrow, new(150, 150), new(250, 150))]));
        Assert.Equal((255, 0), ((int)after[50, 50].A, (int)after[299, 5].A));
        Assert.True(IsRed(after[200, 150]));
    }

    [Fact]
    public void A_mark_without_length_does_no_harm()
    {
        var image = new ImageMarks(Picture(1, 1));
        foreach (var tool in Enum.GetValues<MarkTool>())
            Assert.Equal(1, image.Render([new Mark(tool, new(0, 0), new(0, 0))]).PixelWidth);
    }
}
