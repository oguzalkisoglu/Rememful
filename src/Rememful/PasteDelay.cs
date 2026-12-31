namespace Rememful;

/// <summary>How long a program needs, once it is in front again, before it takes Ctrl+V.</summary>
internal static class PasteDelay
{
    private static readonly TimeSpan Usual = TimeSpan.FromMilliseconds(60);
    /// <summary>
    /// VS Code pastes by itself into the web pages inside it, such as chats, and ignores Ctrl+V until it knows that the
    /// page has the focus. It only looks every 250 ms (trackFocus in its webview/browser/pre/index.html). The rest is for
    /// passing that on while it is busy.
    /// </summary>
    private static readonly TimeSpan OfVsCode = TimeSpan.FromMilliseconds(400);

    public static TimeSpan Of(nint window)
    {
        try { return Native.ProgramOf(window) is { } program && IsVsCode(program) ? OfVsCode : Usual; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Usual; }
    }

    /// <summary>Also the editors made from it, whatever they are called. Newer versions have their files in one more folder.</summary>
    internal static bool IsVsCode(string program)
    {
        const string inside = @"resources\app\out\vs\workbench";
        return Path.GetDirectoryName(program) is { } folder && Directory.Exists(folder)
            && (Directory.Exists(Path.Combine(folder, inside)) || Directory.EnumerateDirectories(folder).Any(f => Directory.Exists(Path.Combine(f, inside))));
    }
}
