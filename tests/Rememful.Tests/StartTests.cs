using System.Drawing;

namespace Rememful.Tests;

[Collection("ErrorLog")]
public class StartTests : IDisposable
{
    private readonly string _folder = ErrorLog.Folder, _dir = Directory.CreateTempSubdirectory().FullName;
    public StartTests() => ErrorLog.Folder = _dir;
    public void Dispose() { ErrorLog.Folder = _folder; Directory.Delete(_dir, true); }

    private static byte[] AppIcon()
    {
        using var all = typeof(App).Assembly.GetManifestResourceStream("Rememful.g.resources")!;
        using var reader = new System.Resources.ResourceReader(all);
        using var stream = (Stream)reader.Cast<System.Collections.DictionaryEntry>().First(e => (string)e.Key == "app.ico").Value!;
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>PNG pictures in an icon cannot be read on every PC; 64 pixels are the tray icon at 400 %.</summary>
    [Fact]
    public void The_small_sizes_of_the_icon_are_plain_bitmaps()
    {
        var icon = AppIcon();
        for (int i = 0; i < BitConverter.ToUInt16(icon, 4); i++)
        {
            int entry = 6 + 16 * i, width = icon[entry], start = BitConverter.ToInt32(icon, entry + 12);
            if (width is > 0 and <= 64) Assert.Equal(40, BitConverter.ToInt32(icon, start)); // the header of a bitmap
        }
        foreach (int size in new[] { 16, 20, 24, 32, 40, 48, 64 })
        {
            using var loaded = TrayIcon.Load(() => new MemoryStream(icon), new Size(size, size));
            Assert.Equal(size, loaded.Width);
            using var picture = loaded.ToBitmap();
            Assert.InRange(picture.GetPixel(0, 0).A, 0, 20); // a clear corner around the logo
            Assert.True(picture.GetPixel(size / 2, size / 2).A > 200);
        }
        Assert.False(File.Exists(ErrorLog.File));
    }

    [Fact]
    public void An_icon_that_cannot_be_read_does_not_stop_the_start()
    {
        using var broken = TrayIcon.Load(() => new MemoryStream([1, 2, 3]), new Size(16, 16));
        using var missing = TrayIcon.Load(() => throw new IOException("gone"), new Size(16, 16));
        Assert.True(broken.Width > 0 && missing.Width > 0);
        string log = File.ReadAllText(ErrorLog.File);
        Assert.Contains("tray icon", log);
        Assert.Contains("gone", log);
    }

    [Fact]
    public void The_log_does_not_grow_forever()
    {
        File.WriteAllText(ErrorLog.File, new string('x', 300_000));
        ErrorLog.Write("a check", new InvalidOperationException("new"));
        Assert.InRange(new FileInfo(ErrorLog.File).Length, 20, 5000);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false, "--quiet")]
    [InlineData(true, "--data-dir", "C:/x")]
    public void The_window_opens_when_the_user_starts_it(bool opens, params string[] args)
    {
        Assert.Equal(opens, App.OpensAtStart(args, afterUpdate: false, byWindows: false));
        Assert.False(App.OpensAtStart(args, afterUpdate: true, byWindows: false));
        Assert.False(App.OpensAtStart(args, afterUpdate: false, byWindows: true));
    }
}
