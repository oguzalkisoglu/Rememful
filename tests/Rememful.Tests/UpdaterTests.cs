namespace Rememful.Tests;

public class UpdaterTests
{
    [Theory]
    [InlineData(false, 300, true)]
    [InlineData(false, 5, false)]
    [InlineData(true, 300, false)]
    public void Updates_wait_until_nobody_is_using_the_pc(bool windowOpen, int idleSeconds, bool good) =>
        Assert.Equal(good, Updater.IsGoodMoment(windowOpen, TimeSpan.FromSeconds(idleSeconds)));

    [Fact]
    public void The_day_of_the_last_update_is_remembered()
    {
        string dir = Directory.CreateTempSubdirectory("rememful").FullName;
        try
        {
            var (first, second) = (new DateOnly(2026, 12, 26), new DateOnly(2027, 1, 5));
            var settings = new Settings();
            Assert.True(settings.NoteVersion("1.0.0", first));
            settings.Save(dir);
            settings = Settings.Load(dir);
            Assert.False(settings.NoteVersion("1.0.0", second)); // an ordinary start
            Assert.Equal(first, settings.UpdatedOn);
            Assert.True(settings.NoteVersion("1.0.1", second));
            Assert.Equal(second, settings.UpdatedOn);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Idle_time_is_plausible() => Assert.InRange(Native.IdleTime(), TimeSpan.Zero, TimeSpan.FromDays(50));

    [Fact]
    public void Updates_are_on_unless_turned_off() => Assert.True(new Settings().UpdateAutomatically);
}
