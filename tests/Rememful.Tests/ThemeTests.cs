using System.Windows.Media;

namespace Rememful.Tests;

public class ThemeTests
{
    /// <summary>Every colour of the wheel, the old named ones, and the extremes.</summary>
    private static List<(string Name, Palette Palette)> All()
    {
        List<(string, Palette)> all = [];
        var thread = new Thread(() => all.AddRange(new ColorWheel().Cells.Select(c => (c.ColorName, new Palette(c.Color)))));
        thread.SetApartmentState(ApartmentState.STA); // controls need that
        thread.Start();
        thread.Join();
        Assert.Equal(121, all.Count);
        all.AddRange(new[] { "Emerald", "Cyan", "Indigo", "Violet", "Rose", "Coral", "Amber", "Graphite", "#000000", "#FFFFFF" }.Select(n => (n, Palette.Of(n))));
        return all;
    }

    [Fact]
    public void Every_colour_is_readable_in_dark_and_light_mode()
    {
        foreach (var (name, p) in All())
            foreach (bool dark in new[] { true, false })
            {
                AtLeast(4.5, p.TextOnAccent(dark), p.Accent(dark), $"{name} text on accent, dark={dark}");
                AtLeast(3, p.AccentText(dark), p.Background(dark), $"{name} accent icon, dark={dark}");
                AtLeast(dark ? 2.2 : 1.12, p.Accent(dark), p.Background(dark), $"{name} filled areas, dark={dark}");
                AtLeast(4.5, Colors.White, p.Selection, $"{name} selected text");
            }
    }

    [Fact]
    public void The_dark_background_does_not_depend_on_the_colour() =>
        Assert.Single(All().Select(c => c.Palette.Background(dark: true)).Distinct());

    [Theory]
    [InlineData("#00FF00")]
    [InlineData("#39FF14")]
    [InlineData("#FF6A00")]
    [InlineData("#FF00FF")]
    [InlineData("#0040FF")]
    public void A_neon_colour_is_used_exactly_as_picked(string color)
    {
        foreach (bool dark in new[] { true, false }) Assert.Equal(Theme.Parse(color), Palette.Of(color).Accent(dark));
    }

    [Theory]
    [InlineData("Cyan", "#FF22D3EE")] // from an older version
    [InlineData("#7D2985", "#FF7D2985")]
    [InlineData("nonsense", "#FF00FF7F")]
    [InlineData(null, "#FF00FF7F")]
    public void Saved_colours_are_understood(string? saved, string expected) =>
        Assert.Equal(expected, Palette.Of(saved).Picked.ToString());

    [Fact]
    public void Every_kind_icon_is_visible_on_every_background()
    {
        foreach (var kind in ContentKind.All)
            foreach (var (name, p) in All())
                foreach (bool dark in new[] { true, false })
                    AtLeast(dark ? 4.5 : 3, kind.Color(dark), p.Background(dark), $"{kind.Label} on {name}, dark={dark}");
    }

    [Fact]
    public void Every_set_of_kind_colours_is_readable_and_tells_the_kinds_apart()
    {
        var palettes = All();
        foreach (var set in KindColours.All)
        {
            Assert.Equal(KindColours.Kinds.Length, KindColours.Kinds.Select(set.Area).Distinct().Count());
            foreach (var kind in ContentKind.All)
            {
                AtLeast(4.5, Palette.TextOn(set.Area(kind)), set.Area(kind), $"{set.Name}: icon on the tile of {kind.Label}");
                foreach (var (name, p) in palettes)
                    foreach (bool dark in new[] { true, false })
                        AtLeast(dark ? 4.5 : 3, set.Icon(kind, dark), p.Background(dark), $"{set.Name}: {kind.Label} on {name}, dark={dark}");
            }
            // Most items are text: a grey would make the highlighted one look as if it had no colour.
            Color text = set.Area(ContentKind.Text);
            int high = Math.Max(text.R, Math.Max(text.G, text.B)), low = Math.Min(text.R, Math.Min(text.G, text.B));
            Assert.True(high - low >= 0.4 * high, $"{set.Name}: text is nearly grey");
            // Neighbours on the strip must differ clearly.
            foreach (var (a, b) in KindColours.Kinds.Zip(KindColours.Kinds.Skip(1)))
            {
                Color x = set.Area(a), y = set.Area(b);
                Assert.True(Math.Abs(x.R - y.R) + Math.Abs(x.G - y.G) + Math.Abs(x.B - y.B) >= 60, $"{set.Name}: {a.Label} and {b.Label} look alike");
            }
        }
    }

    [Fact]
    public void An_unknown_set_of_kind_colours_gives_the_first_one()
    {
        Assert.Equal("Neon", new Settings().KindColours);
        Assert.Equal("Neon", new Settings { KindColours = "Lava" }.KindColours);
        Assert.Equal("Neon", new Settings { KindColours = null! }.KindColours);
        Assert.Equal("Retro", new Settings { KindColours = "Retro" }.KindColours);
    }

    private static void AtLeast(double minimum, Color a, Color b, string what)
    {
        double contrast = Theme.Contrast(a, b);
        Assert.True(contrast >= minimum, $"{what}: contrast {contrast:0.0}, needs {minimum}");
    }
}
