using System.Text;

namespace Rememful.Tests;

public sealed class HistoryStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "RememfulTests", Guid.NewGuid().ToString("N"));
    private HistoryStore New(bool persist = true, int max = 100, long maxImageBytes = long.MaxValue) =>
        new(_dir, persist, max) { MaxImageBytes = maxImageBytes };
    private static ClipItem Image(params byte[] png) => ClipItem.FromImage(png, [1], 10, 10);
    private int ImageFiles => Directory.Exists(Path.Combine(_dir, "images")) ? Directory.GetFiles(Path.Combine(_dir, "images")).Length : 0;

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Copying_the_same_text_again_moves_it_up_and_keeps_the_pin()
    {
        var store = New();
        store.TogglePin(store.Add(ClipItem.FromText("a")));
        store.Add(ClipItem.FromText("b"));
        store.Add(ClipItem.FromText("a"));
        Assert.Equal(["a", "b"], store.Items.Select(i => i.Text));
        Assert.True(store.Items[0].Pinned);
    }

    [Fact]
    public void The_limit_drops_the_oldest_but_never_pinned_items()
    {
        var store = New(max: 2);
        store.TogglePin(store.Add(ClipItem.FromText("pinned")));
        foreach (var t in new[] { "1", "2", "3" }) store.Add(ClipItem.FromText(t));
        Assert.Equal(["3", "2", "pinned"], store.Items.Select(i => i.Text));
    }

    [Fact]
    public void Clear_keeps_pinned_items_and_deletes_image_files()
    {
        var store = New();
        store.TogglePin(store.Add(ClipItem.FromText("keep")));
        store.Add(Image(1, 2), [1, 2]);
        Assert.Equal(1, ImageFiles);
        store.ClearUnpinned();
        Assert.Equal("keep", Assert.Single(store.Items).Text);
        Assert.Equal(0, ImageFiles);
    }

    [Fact]
    public void Deleting_can_be_undone_with_position_pin_and_image()
    {
        var store = New();
        store.Add(ClipItem.FromText("old"));
        var image = store.Add(Image(1, 2), [1, 2]);
        store.TogglePin(image);
        store.Add(ClipItem.FromText("new"));

        var removed = store.Remove(image)!;
        Assert.Equal(0, ImageFiles); // really gone from the disk
        store.Restore(removed);
        Assert.Same(image, store.Items[1]);
        Assert.True(image.Pinned);
        Assert.Equal([1, 2], store.LoadImage(image)!);

        store.Restore(removed); // a second undo must not duplicate it
        Assert.Equal(3, store.Items.Count);
    }

    [Fact]
    public void Image_size_limit_drops_the_oldest_image_only()
    {
        var store = New(maxImageBytes: 5);
        store.Add(ClipItem.FromText("text"));
        store.Add(Image(1, 1, 1), [1, 1, 1]);
        store.Add(Image(2, 2, 2), [2, 2, 2]);
        Assert.Equal([ClipKind.Image, ClipKind.Text], store.Items.Select(i => i.Kind));
        Assert.Equal([2, 2, 2], store.LoadImage(store.Items[0])!);
    }

    [Fact]
    public void Survives_a_restart_and_is_not_readable_on_disk()
    {
        var store = New();
        store.TogglePin(store.Add(ClipItem.FromText("my secret text", "<b>x</b>")));
        store.Add(ClipItem.FromFiles([@"C:\a.txt"]));
        store.Add(Image(7, 8), [7, 8]);
        store.Save();
        Assert.DoesNotContain("secret", Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_dir, "history.dat"))));

        var again = New();
        Assert.True(again.Load());
        Assert.Equal([7, 8], again.LoadImage(again.Items[0])!);
        Assert.Equal([@"C:\a.txt"], again.Items[1].Files);
        Assert.Equal(("my secret text", "<b>x</b>", true), (again.Items[2].Text, again.Items[2].Html, again.Items[2].Pinned));
    }

    [Fact]
    public void An_unreadable_history_file_is_kept_aside()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "history.dat"), "garbage");
        var store = New();
        Assert.False(store.Load());
        Assert.Empty(store.Items);
        Assert.Equal("garbage", File.ReadAllText(Path.Combine(_dir, "history.dat.bad")));
    }

    [Fact]
    public void Turning_persistence_off_leaves_nothing_on_disk_and_on_writes_it_back()
    {
        var store = New();
        store.Add(Image(1, 2), [1, 2]);
        store.Save();
        store.SetPersist(false);
        store.Save();
        Assert.Empty(Directory.GetFiles(_dir, "*", SearchOption.AllDirectories));
        Assert.Equal([1, 2], store.LoadImage(store.Items[0])!);

        store.SetPersist(true);
        var again = New();
        again.Load();
        Assert.Equal([1, 2], again.LoadImage(again.Items[0])!);
    }

    [Fact]
    public void Search_ignores_case_and_keeps_pinned_items_in_order()
    {
        var store = New();
        store.TogglePin(store.Add(ClipItem.FromText("Hello old")));
        store.Add(ClipItem.FromText("hello new"));
        store.Add(ClipItem.FromText("other"));
        Assert.Equal(["hello new", "Hello old"], store.Search(" HELLO ").Select(i => i.Text));
    }

    [Fact]
    public void Settings_round_trip_and_app_names_are_normalised()
    {
        var s = new Settings { MaxItems = 42, Theme = AppTheme.Dark, Paused = true, ExcludedApps = Settings.ParseApps("KeePass.exe\r\n\r\n foo , FOO") };
        s.Save(_dir);
        var again = Settings.Load(_dir);
        Assert.Equal((42, true, "Alt+V"), (again.MaxItems, again.Paused, again.HotkeyText));
        Assert.Equal(AppTheme.Dark, again.Theme);
        Assert.Equal(["KeePass", "foo"], again.ExcludedApps);
        Assert.True(again.IsExcluded("keepass"));
    }

    [Fact]
    public void An_item_whose_name_is_typed_comes_first_and_the_name_survives_a_restart()
    {
        var store = New();
        var iban = store.Add(ClipItem.FromText("TR00 0000"));
        var other = store.Add(ClipItem.FromText("my iban is somewhere"));
        Assert.True(store.SetName(iban, " IBAN "));
        Assert.True(iban.Pinned);
        Assert.Equal([iban, other], store.Search("iban"));
        Assert.Equal([iban], store.Search("ib").Take(1));
        Assert.Equal([other, iban], store.Search(""));
        Assert.False(store.SetName(other, "iban"));

        store.Save();
        var again = New();
        again.Load();
        Assert.Equal("IBAN", again.Search("iban").First().Name);
        Assert.True(store.SetName(iban, ""));
        Assert.Null(iban.Name);
    }

    [Fact]
    public void A_name_is_found_whatever_the_language_says_about_the_letter_i()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("tr-TR");
            var item = ClipItem.FromText("x");
            item.Name = "IBAN";
            Assert.Equal(0, item.NameRank("iban"));
            Assert.Equal(1, item.NameRank("ib"));
            Assert.Equal(2, item.NameRank("ban"));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Several_items_become_one_text_in_the_given_order()
    {
        var file = ClipItem.FromFiles([@"C:\a.txt"]);
        var both = ClipItem.Combine([ClipItem.FromText("second\r\n"), file, ClipItem.FromText("first")]);
        Assert.Equal(string.Join(Environment.NewLine, "second", @"C:\a.txt", "first"), both.Text);
        Assert.Equal([@"C:\a.txt", @"C:\b.txt"], ClipItem.Combine([file, ClipItem.FromFiles([@"C:\b.txt"])]).Files);
    }

    [Fact]
    public void Several_used_items_move_to_the_top_in_their_order()
    {
        var store = New();
        var (a, b, c) = (store.Add(ClipItem.FromText("a")), store.Add(ClipItem.FromText("b")), store.Add(ClipItem.FromText("c")));
        store.Touch([b, a]);
        Assert.Equal([b, a, c], store.Items);
    }
}
