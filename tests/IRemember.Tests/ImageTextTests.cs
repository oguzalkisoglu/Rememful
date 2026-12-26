using System.Windows;

namespace IRemember.Tests;

public class ImageTextTests
{
    private static HistoryStore StoreWith(params string[] images)
    {
        var store = new HistoryStore(Path.GetTempPath(), persist: false, maxItems: 100);
        foreach (var name in images)
        {
            var png = System.Text.Encoding.UTF8.GetBytes(name);
            store.Add(ClipItem.FromImage(png, [], 400, 200), png);
        }
        return store;
    }

    private static List<ImageWord>? Words(string? text) =>
        text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => new ImageWord(w, new Rect(0, 0, 1, 1))).ToList();

    private static ImageTextReader Reader(HistoryStore store, Func<string, string?> read, string? language = "en-US") =>
        new(store, language, png => Task.FromResult(Words(read(System.Text.Encoding.UTF8.GetString(png))))) { Pause = TimeSpan.Zero };

    [Fact]
    public async Task Every_image_is_read_once_and_then_found_by_its_words()
    {
        var store = StoreWith("cat", "Invoice\r\nnumber 5");
        store.Add(ClipItem.FromText("plain"));
        int reads = 0;
        var reader = Reader(store, text => { reads++; return text; });
        await reader.RunAsync();
        await reader.RunAsync();
        Assert.Equal(2, reads);
        Assert.Equal("Invoice number 5", Assert.Single(store.Search("invoice number")).ImageText);
    }

    [Fact]
    public async Task A_damaged_image_does_not_stop_the_others()
    {
        var store = StoreWith("good", "damaged");
        await Reader(store, text => text == "damaged" ? throw new ArgumentException() : text).RunAsync();
        Assert.Single(store.Search("good"));
        Assert.Null(store.Items[0].ImageText);
    }

    [Fact]
    public async Task Without_a_recognition_language_nothing_is_marked_as_read()
    {
        var store = StoreWith("a", "b");
        int reads = 0;
        await Reader(store, text => { reads++; return text; }, language: null).RunAsync();
        Assert.Equal(0, reads);
        Assert.All(store.Items, i => Assert.Null(i.ImageText));
    }

    [Fact]
    public async Task Another_language_reads_the_images_again()
    {
        var store = StoreWith("a");
        await Reader(store, _ => "Dü#üs").RunAsync();
        await Reader(store, _ => "Düşüş", "tr").RunAsync();
        Assert.Single(store.Search("dusus"));
    }

    [Fact]
    public void Only_the_searched_words_are_marked_in_the_image()
    {
        var item = ClipItem.FromImage([1], [], 400, 200);
        Rect first = new(0.1, 0.2, 0.3, 0.1), second = new(0.5, 0.2, 0.2, 0.1), third = new(0.1, 0.6, 0.25, 0.1);
        item.SetImageWords([new("Invoice", first), new("number", second), new("INVOICES", third)], "en-US");
        Assert.Equal([first, third], item.FindInImage("invoice"));
        Assert.Equal([first, second], item.FindInImage("voice num"));
        Assert.Empty(item.FindInImage("missing"));
        Assert.Empty(item.FindInImage(""));
        Assert.Empty(ClipItem.FromImage([2], [], 4, 2).FindInImage("a")); // not read yet
        Assert.Contains("400 × 200", new ClipRow(item, "invoice").Detail);
    }

    [Theory]
    [InlineData("Düşüş.mov", "dusus")]
    [InlineData("dusus", "DÜŞÜŞ")]
    public void Accents_and_capitals_do_not_matter(string text, string query) =>
        Assert.True(ClipItem.FromText(text).Matches(query));

    [Fact]
    public void Image_text_survives_a_restart()
    {
        var folder = Directory.CreateTempSubdirectory("iremember");
        try
        {
            var store = new HistoryStore(folder.FullName, persist: true, maxItems: 100);
            store.SetImageWords(store.Add(ClipItem.FromImage([1], [], 4, 2), [1]), Words("kept words")!, "en-US");
            store.Save();
            var again = new HistoryStore(folder.FullName, persist: true, maxItems: 100);
            Assert.True(again.Load());
            Assert.Single(Assert.Single(again.Search("kept")).FindInImage("kept"));
        }
        finally { folder.Delete(recursive: true); }
    }
}
