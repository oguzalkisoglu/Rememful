using System.Windows.Input;

namespace Rememful.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData(ModifierKeys.Alt, Key.A, "Alt+A", true)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.Space, "Ctrl+Shift+Space", true)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Alt, Key.V, "Ctrl+Alt+V", true)]
    [InlineData(ModifierKeys.Windows, Key.D1, "Win+1", true)]
    [InlineData(ModifierKeys.Alt, Key.PageDown, "Alt+Page Down", true)]
    [InlineData(ModifierKeys.None, Key.F8, "F8", true)]
    [InlineData(ModifierKeys.None, Key.A, "A", false)]
    [InlineData(ModifierKeys.Shift, Key.A, "Shift+A", false)]
    [InlineData(ModifierKeys.Control, Key.V, "Ctrl+V", false)]
    [InlineData(ModifierKeys.Control, Key.C, "Ctrl+C", false)]
    [InlineData(ModifierKeys.Control, Key.B, "Ctrl+B", true)]
    [InlineData(ModifierKeys.Alt, Key.F4, "Alt+F4", false)]
    public void Keys_are_named_and_judged(ModifierKeys modifiers, Key key, string name, bool allowed)
    {
        Assert.Equal(name, Settings.DescribeHotkey(modifiers, key));
        Assert.Equal(allowed, Settings.HotkeyProblem(modifiers, key) == null);
    }
}

public class HotkeyHintTests
{
    [Fact]
    public void A_key_that_is_taken_is_taken_down_and_up()
    {
        using var catcher = new KeyCatcher(key => key == Key.Tab);
        const int tab = 0x09, a = 0x41;
        Assert.False(catcher.Handle(tab, isDown: false)); // was down before the list opened
        Assert.False(catcher.Handle(a, isDown: true));
        Assert.False(catcher.Handle(a, isDown: false));
        Assert.True(catcher.Handle(tab, isDown: true));
        Assert.True(catcher.Handle(tab, isDown: true)); // repeats while it is held
        Assert.True(catcher.Handle(tab, isDown: false));
        Assert.False(catcher.Handle(tab, isDown: false));
    }

    [Fact]
    public void Runs_down_the_list_faster_and_faster()
    {
        var times = Enumerable.Range(0, 60).Select(i => HoldToChoose.StepTime(i).TotalMilliseconds).ToList();
        Assert.Equal(200, times[0]);
        Assert.Equal(times.OrderDescending(), times);
        Assert.Equal(35, times[^1]); // still slow enough to see
    }

    [Theory]
    [InlineData(ModifierKeys.Alt, Key.V, "Hold Alt and press V again to move down, or Tab for the next category. Let go to paste. Click the button to change them.")]
    [InlineData(ModifierKeys.None, Key.F9, "Click the button to change them")] // nothing to hold
    public void Says_how_to_hold(ModifierKeys modifiers, Key key, string hint) =>
        Assert.Equal(hint, HotkeyRecorder.HintFor(new Settings { HotkeyModifiers = modifiers, HotkeyKey = key }));
}
