using System.Windows.Media.Imaging;

namespace IRemember;

/// <summary>
/// Pictures for the list, made from the full images. The small ones stored with the history are shown until
/// these are ready. Use it from the UI thread; reading and decoding happen in the background.
/// </summary>
public sealed class SharpThumbnails(HistoryStore store)
{
    private const int MaxKept = 40; // about 20 MB
    private readonly Dictionary<Guid, BitmapSource?> _ready = []; // null: the image cannot be read
    private readonly Queue<Guid> _order = [];
    private readonly Dictionary<Guid, Task> _loading = [];

    public BitmapSource? Find(ClipItem item) => _ready.GetValueOrDefault(item.Id);

    public void Clear()
    {
        _ready.Clear();
        _order.Clear();
    }

    /// <summary>Calls <paramref name="done"/> when the picture is ready; not at all if it is already there or unreadable.</summary>
    public async Task LoadAsync(ClipItem item, int pixelWidth, Action done)
    {
        if (_ready.ContainsKey(item.Id)) return;
        if (!_loading.TryGetValue(item.Id, out var loading))
            _loading[item.Id] = loading = LoadAsync(item, pixelWidth);
        await loading;
        if (Find(item) != null) done();
    }

    private async Task LoadAsync(ClipItem item, int pixelWidth)
    {
        await Task.Yield(); // never finishes before it is noted in _loading
        BitmapSource? picture = null;
        try
        {
            if (await store.LoadImageAsync(item) is { } png)
                picture = await Task.Run(() => HoverPreview.Decode(png, pixelWidth));
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or OutOfMemoryException) { } // damaged
        _loading.Remove(item.Id);
        _ready[item.Id] = picture;
        _order.Enqueue(item.Id);
        if (_order.Count > MaxKept) _ready.Remove(_order.Dequeue());
    }
}
