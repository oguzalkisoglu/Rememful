namespace IRemember.Tests;

public class HighlightTests
{
    [Fact]
    public void Every_match_is_marked_and_no_text_is_lost()
    {
        var pieces = new MarkedText("Image of an image.", "image").Pieces().ToList();
        Assert.Equal([("Image", true), (" of an ", false), ("image", true), (".", false)], pieces);
        Assert.Equal([("a.b", false)], new MarkedText("a.b", "").Pieces());
        string many = string.Concat(Enumerable.Repeat("ab", 3000));
        Assert.Equal(many, string.Concat(new MarkedText(many, "a").Pieces().Select(p => p.Text)));
    }

    [Fact]
    public void A_match_far_into_the_text_is_visible_in_the_row()
    {
        var item = ClipItem.FromText(string.Join(' ', Enumerable.Repeat("filler", 1000)) + " needle end");
        var row = new ClipRow(item, "NEEDLE");
        Assert.StartsWith("…", row.Preview);
        Assert.InRange(row.Preview.IndexOf("needle"), 1, 40);
        Assert.StartsWith("filler", new ClipRow(item).Preview);
        Assert.StartsWith("filler", new ClipRow(item, "filler").Preview);
    }

    [Fact]
    public void A_shortened_text_starts_with_a_whole_line_or_word()
    {
        Assert.Equal("…\nsecond needle", MarkedText.StartingNear("first line\nsecond needle", 18, 10));
        Assert.Equal("…three needle", MarkedText.StartingNear("one two three needle", 14, 9));
        Assert.Equal("short needle", MarkedText.StartingNear("short needle", 6, 30));
    }
}
