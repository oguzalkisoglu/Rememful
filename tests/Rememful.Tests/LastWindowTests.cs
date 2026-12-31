namespace Rememful.Tests;

public class LastWindowTests
{
    [Theory]
    [InlineData("Shell_TrayWnd", true)] // the taskbar
    [InlineData("TopLevelWindowForOverflowXamlIsland", true)] // the hidden icons of Windows 11
    [InlineData("NotifyIconOverflowWindow", true)] // and of Windows 10
    [InlineData("Windows.UI.Core.CoreWindow", true)] // the Start menu
    [InlineData("XamlExplorerHostIslandWindow_WASDK", true)] // newer versions of Windows 11
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData("Notepad", false)]
    [InlineData("ApplicationFrameWindow", false)] // apps from the Store
    public void The_way_to_the_app_is_not_where_the_user_was(string windowClass, bool passed) =>
        Assert.Equal(passed, LastWindow.IsPassedThrough(windowClass));
}
