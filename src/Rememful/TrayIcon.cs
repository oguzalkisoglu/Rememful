using System.Drawing;

namespace Rememful;

public static class TrayIcon
{
    /// <summary>
    /// The icon beside the clock. Some PCs cannot read every picture, and that must not keep the app from starting:
    /// then it gets the plain icon that Windows has for programs.
    /// </summary>
    public static Icon Load(Func<Stream> open, Size size)
    {
        try
        {
            using var stream = open();
            return new Icon(stream, size);
        }
        catch (Exception e)
        {
            ErrorLog.Write("tray icon", e);
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
