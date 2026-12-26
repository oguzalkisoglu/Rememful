namespace IRemember.Tests;

public class MisreadingTests
{
    [Theory]
    [InlineData("SMULATOR STATUS:", "simulator", "0")]
    [InlineData("SMULATOR STATUS:", "Simulator status", "0,1")]
    [InlineData("SMULATOR", "simula", "0")] // while typing
    [InlineData("RACE NULTIPLAYER", "multiplayer", "1")]
    [InlineData("Dü#üs hizi", "düşüş", "")] // five letters: must be exact
    [InlineData("the mouse", "house", "")]
    [InlineData("SMULATOR", "simulator racing", "")] // every word is needed
    [InlineData("stimulation", "simulator", "")]
    [InlineData("SMULATOR", "", "")]
    public void Finds_words_that_were_read_wrongly(string read, string query, string expected) =>
        Assert.Equal(expected, string.Join(',', Misreading.Find(read.Split(' '), query).Order()));

    [Fact]
    public void Only_images_are_searched_that_way()
    {
        Assert.False(ClipItem.FromText("SMULATOR").Matches("simulator"));
        var image = ClipItem.FromImage([1], [], 4, 2);
        image.SetImageWords([new("SMULATOR", new System.Windows.Rect(0, 0, 0.5, 0.5))], "en-US");
        Assert.True(image.Matches("simulator"));
        Assert.Single(image.FindInImage("simulator"));
    }
}
