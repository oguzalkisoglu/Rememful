namespace Rememful;

/// <summary>
/// Folders, mails and web pages want a dragged image as a file. It is not encrypted like the history, so it only exists
/// for a while: some programs still read it some time after the drop.
/// </summary>
public static class DraggedImages
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "Rememful dragged images");

    public static string Save(byte[] png, DateTime now)
    {
        CleanUp(Lifetime);
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, $"Image {now:yyyy-MM-dd HH.mm.ss.fff}.png");
        File.WriteAllBytes(path, png);
        _ = CleanUpLaterAsync();
        return path;
    }

    private static async Task CleanUpLaterAsync()
    {
        await Task.Delay(Lifetime + TimeSpan.FromSeconds(5));
        CleanUp(Lifetime);
    }

    /// <summary>Deletes the files that are at least this old. One that is still in use goes the next time.</summary>
    public static void CleanUp(TimeSpan age)
    {
        if (!Directory.Exists(Folder)) return;
        foreach (var file in Directory.GetFiles(Folder, "*.png"))
        {
            try { if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) >= age) File.Delete(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
