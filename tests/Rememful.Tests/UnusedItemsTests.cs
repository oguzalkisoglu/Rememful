namespace Rememful.Tests;

public class UnusedItemsTests
{
    [Fact]
    public void Only_items_nobody_used_for_that_long_are_deleted()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var store = new HistoryStore(dir, persist: true, maxItems: 10);
            ClipItem Used(string text, double daysAgo) { var i = store.Add(ClipItem.FromText(text)); i.LastUsedUtc = DateTime.UtcNow.AddDays(-daysAgo); return i; }
            var image = store.Add(new ClipItem { Kind = ClipKind.Image, Hash = "image" }, [1, 2, 3]);
            image.LastUsedUtc = DateTime.UtcNow.AddDays(-31);
            Used("pinned", 400).Pinned = true;
            store.SetName(Used("named", 400), "address");
            Used("old", 30.1);
            Used("nearly old", 29.9);
            store.Touch(Used("old, but pasted now", 200));
            int changes = 0;
            store.Changed += () => changes++;

            store.DeleteUnused(DateTime.UtcNow.AddDays(-30));

            Assert.Equal(["old, but pasted now", "nearly old", "named", "pinned"], store.Items.Select(i => i.Text));
            Assert.Null(store.LoadImage(image)); // gone from the disk too
            Assert.Equal(1, changes);
            store.DeleteUnused(DateTime.UtcNow.AddDays(-30));
            Assert.Equal(1, changes); // nothing to do, nothing to save
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(0.5, "12 h ago (", "t")]
    [InlineData(1.1, "1 day ago (", "g")]
    [InlineData(29.9, "29 days ago (", "g")] // not 30 yet, so it is not deleted either
    [InlineData(30.1, "30 days ago (", "g")]
    public void The_details_say_how_many_days_an_item_was_not_used(double daysAgo, string start, string format)
    {
        var item = ClipItem.FromText("text");
        item.LastUsedUtc = DateTime.UtcNow.AddDays(-daysAgo);
        Assert.Equal(start + item.LastUsedUtc.ToLocalTime().ToString(format) + ")", new ClipRow(item).Details.Single(d => d.Name == "Last used").Value);
    }

    [Theory]
    [InlineData(null, 30)] // just installed
    [InlineData("""{ "MaxItems": 50 }""", 0)] // an update must not delete anything by surprise
    [InlineData("""{ "UnusedDays": 7 }""", 7)]
    [InlineData("""{ "UnusedDays": -5 }""", 0)]
    public void Only_new_users_start_with_30_days(string? saved, int days)
    {
        var dir = Directory.CreateTempSubdirectory();
        if (saved != null) File.WriteAllText(Path.Combine(dir.FullName, "settings.json"), saved);
        var settings = Settings.Load(dir.FullName);
        Assert.Equal(days, settings.UnusedDays);
        settings.Save(dir.FullName);
        Assert.Equal(days, Settings.Load(dir.FullName).UnusedDays);
        dir.Delete(recursive: true);
    }
}
