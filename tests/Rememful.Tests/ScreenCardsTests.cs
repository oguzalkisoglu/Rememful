using System.Windows;

namespace Rememful.Tests;

public class ScreenCardsTests
{
    private static readonly Rect Area = new(100, 50, 1000, 700);

    [Fact]
    public void Cards_never_lie_on_each_other_while_there_is_room()
    {
        var taken = new List<Rect>();
        foreach (var size in new Size[] { new(360, 250), new(130, 70), new(300, 400), new(200, 200), new(80, 40) })
        {
            var place = ScreenCards.FreePlace(Area, size, taken);
            Assert.True(Area.Contains(place), $"{place} is outside");
            Assert.DoesNotContain(taken, t => t.IntersectsWith(place));
            taken.Add(place);
        }
        Assert.Equal(new Rect(728, 62, 360, 250), taken[0]); // the first in the top right corner
    }

    [Fact]
    public void Without_room_a_card_still_lands_on_the_screen()
    {
        var taken = Enumerable.Repeat(Area, 5).ToList();
        Assert.True(Area.Contains(ScreenCards.FreePlace(Area, new(360, 250), taken)));
        Assert.True(Area.Contains(ScreenCards.FreePlace(Area, new(950, 690), taken)));
    }

    [Fact]
    public void Covered_secrets_and_files_cannot_be_kept_on_the_screen()
    {
        var card = ClipItem.FromText("4111 1111 1111 1111");
        Assert.False(PopupWindow.CanKeep(card, hideSecrets: true));
        Assert.True(PopupWindow.CanKeep(card, hideSecrets: false));
        Assert.True(PopupWindow.CanKeep(ClipItem.FromText("hello"), hideSecrets: true));
        Assert.False(PopupWindow.CanKeep(ClipItem.FromFiles([@"C:\a\b.pdf"]), hideSecrets: true));
    }
}
