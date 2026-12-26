namespace IRemember;

/// <summary>
/// Reads the text in every image that has not been read yet in the current language, newest first and one at a time, so that
/// search can find it. Use it from the UI thread; the slow part runs in the background.
/// </summary>
public sealed class ImageTextReader(HistoryStore store, string? language, Func<byte[], Task<List<ImageWord>?>> recognise)
{
    private readonly HashSet<Guid> _unreadable = []; // tried again after the next start
    private bool _running;

    /// <summary>A rest after each image, so that a long history does not keep the PC busy.</summary>
    public TimeSpan Pause { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Call it whenever there may be new images. Does nothing if it is already working.</summary>
    public async Task RunAsync()
    {
        if (_running || language == null) return;
        _running = true;
        try
        {
            while (Next() is { } item)
            {
                List<ImageWord>? words = null;
                if (store.LoadImage(item) is { } png)
                {
                    try { words = await Task.Run(() => recognise(png)); }
                    catch (Exception) { } // whatever is wrong with one image, go on with the next
                }
                if (words == null) _unreadable.Add(item.Id);
                else store.SetImageWords(item, words, language);
                await Task.Delay(Pause);
            }
        }
        finally { _running = false; }
    }

    private ClipItem? Next() =>
        store.Items.FirstOrDefault(i => i.Kind == ClipKind.Image && i.ImageTextLanguage != language && !_unreadable.Contains(i.Id));
}
