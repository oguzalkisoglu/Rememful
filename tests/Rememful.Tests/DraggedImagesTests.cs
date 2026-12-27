namespace Rememful.Tests;

public sealed class DraggedImagesTests
{
    [Fact]
    public void A_dragged_image_is_a_file_that_goes_away_once_it_is_old()
    {
        var old = DraggedImages.Save([1, 2], new DateTime(2001, 1, 1));
        Assert.Equal([1, 2], File.ReadAllBytes(old));
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-2));

        var recent = DraggedImages.Save([3], new DateTime(2001, 1, 2));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        File.Delete(recent);
    }
}
