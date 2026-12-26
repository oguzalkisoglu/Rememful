namespace IRemember.Tests;

public class UpdaterTests
{
    [Theory]
    [InlineData(false, 300, true)]
    [InlineData(false, 5, false)]
    [InlineData(true, 300, false)]
    public void Updates_wait_until_nobody_is_using_the_pc(bool windowOpen, int idleSeconds, bool good) =>
        Assert.Equal(good, Updater.IsGoodMoment(windowOpen, TimeSpan.FromSeconds(idleSeconds)));

    [Fact]
    public void Idle_time_is_plausible() => Assert.InRange(Native.IdleTime(), TimeSpan.Zero, TimeSpan.FromDays(50));

    [Fact]
    public void Updates_are_on_unless_turned_off() => Assert.True(new Settings().UpdateAutomatically);
}
