using System.Windows.Input;

namespace IRemember.Tests;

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
