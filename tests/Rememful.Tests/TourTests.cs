namespace Rememful.Tests;

public class TourTests
{
    [Theory]
    [InlineData(null, false)] // just installed
    [InlineData("""{ "MaxItems": 50 }""", true)] // used before there was a tour
    [InlineData("""{ "TourSeen": false }""", false)]
    [InlineData("""{ "TourSeen": true }""", true)]
    public void Only_new_users_get_the_tour(string? saved, bool seen)
    {
        var dir = Directory.CreateTempSubdirectory();
        if (saved != null) File.WriteAllText(Path.Combine(dir.FullName, "settings.json"), saved);
        var settings = Settings.Load(dir.FullName);
        Assert.Equal(seen, settings.TourSeen);
        settings.Save(dir.FullName); // happens before the tour is on the screen
        Assert.Equal(seen, Settings.Load(dir.FullName).TourSeen);
        dir.Delete(recursive: true);
    }
}
