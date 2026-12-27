using System.Windows;

namespace Rememful.Tests;

public sealed class PlacementTests
{
    // The mouse, and where a window of 400 × 600 goes on a screen of 1920 × 1040.
    [Theory]
    [InlineData(500, 300, 512, 200)]   // to the right, the mouse level with the first item
    [InlineData(1700, 300, 1288, 200)] // no room there: to the left
    [InlineData(500, 20, 512, 0)]      // not above the screen
    [InlineData(500, 1000, 512, 440)]  // nor below it
    [InlineData(1919, 1039, 1507, 440)]
    public void The_window_opens_beside_the_mouse(double x, double y, double left, double top) =>
        Assert.Equal(new Point(left, top), Native.Beside(new(x, y), new(400, 600), new(0, 0, 1920, 1040), gap: 12, level: 100));

    [Fact]
    public void A_screen_left_of_the_main_one_works_too() =>
        Assert.Equal(new Point(-1488, 0), Native.Beside(new(-1500, 50), new(400, 600), new(-1920, 0, 1920, 1040), gap: 12, level: 100));

    [Fact]
    public void Without_room_on_either_side_it_stays_on_the_screen() =>
        Assert.Equal(new Point(0, 0), Native.Beside(new(300, 50), new(500, 600), new(0, 0, 600, 1040), gap: 12, level: 100));
}
