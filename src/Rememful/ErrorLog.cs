namespace Rememful;

/// <summary>Errors nobody expected, in a file on this PC, so that the user can send it when they ask for help. Nothing is sent by itself.</summary>
public static class ErrorLog
{
    private const long Full = 200_000; // then it starts again

    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rememful");
    public static string File => Path.Combine(Folder, "errors.log");

    public static void Write(string during, Exception error)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            if (new FileInfo(File) is { Exists: true, Length: > Full } old) old.Delete();
            string version = typeof(ErrorLog).Assembly.GetName().Version!.ToString(3) + (StoreVersion.IsRunning ? " (Store)" : "");
            System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  Rememful {version}, {Environment.OSVersion.VersionString}, {during}\r\n{error}\r\n\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the log must not cause errors itself
    }
}
