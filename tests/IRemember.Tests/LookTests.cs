using System.Windows.Media;

namespace IRemember.Tests;

public class LookTests
{
    [Theory]
    [InlineData(true, 40, "Pinned")]
    [InlineData(false, 0, "Last hour")]
    [InlineData(false, 1, "Yesterday")]
    [InlineData(false, 6, "Wednesday")]
    [InlineData(false, 7, "Earlier")]
    [InlineData(false, -1, "Today")] // the clock was set back
    public void Items_are_grouped_by_calendar_day(bool pinned, int daysAgo, string heading)
    {
        var now = new DateTime(2026, 3, 10, 0, 5, 0); // shortly after midnight
        Assert.Equal(heading, Look.DayOf(pinned, now.AddDays(-daysAgo), now));
    }

    [Fact]
    public void The_last_hour_comes_before_the_day()
    {
        var now = new DateTime(2026, 3, 10, 0, 5, 0);
        Assert.Equal("Last hour", Look.DayOf(false, now.AddMinutes(-59), now));
        Assert.Equal("Yesterday", Look.DayOf(false, now.AddMinutes(-61), now));
        Assert.Equal("Today", Look.DayOf(false, now.AddHours(13), now.AddHours(15)));
    }

    [Fact]
    public void F2_switches_between_the_two_looks()
    {
        Assert.Equal(AppLook.Timeline, Look.Other(AppLook.Clean));
        Assert.Equal(AppLook.Clean, Look.Other(AppLook.Timeline));
    }

    [Theory]
    [InlineData("Cards", AppLook.Clean)] // no longer exists
    [InlineData("Timeline", AppLook.Timeline)]
    public void A_removed_look_does_not_reset_the_settings(string saved, AppLook expected)
    {
        var dir = Directory.CreateTempSubdirectory();
        File.WriteAllText(Path.Combine(dir.FullName, "settings.json"), $$"""{ "Look": "{{saved}}", "MaxItems": 123 }""");
        var settings = Settings.Load(dir.FullName);
        settings.Save(dir.FullName);
        Assert.Equal((expected, 123), (settings.Look, Settings.Load(dir.FullName).MaxItems));
        dir.Delete(recursive: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Text_stays_readable_on_the_highlighted_row(bool dark)
    {
        foreach (var color in new[] { "#34D399", "#1FB8E9", "#FFEC00", "#4A3388", "#E8610C", "#00FF00", "#0040FF", "#FF00FF", "#000000", "#FFFFFF" })
        {
            var palette = Palette.Of(color);
            var sheet = Theme.Parse(dark ? "#2A2A2E" : "#FFFFFF");
            foreach (var under in new[] { palette.Background(dark), sheet })
            {
                var back = Look.Tint(under, palette.Accent(dark), dark);
                Assert.True(Theme.Contrast(back, dark ? Colors.White : Theme.Parse("#1B1B1B")) >= 7, $"{color} {under} {back}");
            }
        }
    }

    [Fact]
    public void Sizes_stay_within_their_limits()
    {
        var settings = new Settings { Scale = 1000, TextSize = 1, Font = null! };
        Assert.Equal((150, 11, ""), (settings.Scale, settings.TextSize, settings.Font));
        Assert.Equal((110, 90, 150, 80), (Settings.NextScale(100, 1), Settings.NextScale(100, -1), Settings.NextScale(150, 1), Settings.NextScale(80, -1)));
        Assert.Equal(110, Settings.NextScale(105, 1)); // typed into the file by hand
    }

    [Fact]
    public void Details_say_what_the_list_leaves_out()
    {
        var text = ClipItem.FromText("one\ntwo");
        text.SourceApp = "notepad";
        var details = new ClipRow(text).Details.ToDictionary(d => d.Name, d => d.Value);
        Assert.Equal("7 characters, 2 lines", details["Length"]);
        Assert.Equal("notepad", details["From"]);
        Assert.StartsWith("just now", details["Last used"]);

        var files = ClipItem.FromFiles(Enumerable.Range(1, 6).Select(i => $@"C:\x\{i}.mp3"));
        details = new ClipRow(files).Details.ToDictionary(d => d.Name, d => d.Value);
        Assert.StartsWith(@"C:\x\1.mp3", details["Places"]);
        Assert.EndsWith("and 2 more", details["Places"]);
        Assert.Equal(".mp3", details["Extension"]);
        details = new ClipRow(ClipItem.FromFiles([@"C:\x\a.PDF", @"C:\x\b.txt", @"C:\x\LICENSE"])).Details.ToDictionary(d => d.Name, d => d.Value);
        Assert.Equal(".pdf, .txt", details["Extensions"]);
        details = new ClipRow(ClipItem.FromFiles([Environment.GetFolderPath(Environment.SpecialFolder.Windows)])).Details.ToDictionary(d => d.Name, d => d.Value);
        Assert.DoesNotContain("Extension", details.Keys);
    }
}
