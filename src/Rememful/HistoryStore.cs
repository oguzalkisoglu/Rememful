using System.Security.Cryptography;
using System.Text.Json;

namespace Rememful;

/// <summary>A deleted item with everything needed to undo that.</summary>
public sealed record RemovedItem(ClipItem Item, int Index, byte[]? Png);

/// <summary>
/// The clipboard history, newest first. On disk everything is encrypted with DPAPI, so only
/// the current Windows user can read it. Not thread-safe: use it from the UI thread.
/// </summary>
public sealed class HistoryStore
{
    private readonly string _historyFile;
    private readonly string _imageDir;
    private readonly List<ClipItem> _items = [];
    private readonly Dictionary<Guid, byte[]> _memoryImages = [];

    public HistoryStore(string dataDir, bool persist, int maxItems)
    {
        _historyFile = Path.Combine(dataDir, "history.dat");
        _imageDir = Path.Combine(dataDir, "images");
        Persist = persist;
        MaxItems = maxItems;
    }

    public event Action? Changed;
    /// <summary>Not part of <see cref="Changed"/>: the list looks the same, so it need not be redrawn.</summary>
    public event Action<ClipItem>? ImageTextRead;
    public bool Persist { get; private set; }
    public int MaxItems { get; private set; }
    /// <summary>Oldest unpinned images are dropped once all images together exceed this.</summary>
    public long MaxImageBytes { get; init; } = 500L * 1024 * 1024;
    public IReadOnlyList<ClipItem> Items => _items;

    /// <summary>The last used first; pinned items stay in their place. Only an item whose name was typed comes before the others.</summary>
    public IEnumerable<ClipItem> Search(string query, bool hideSecrets = true)
    {
        query = query.Trim();
        return query.Length == 0 ? _items : _items.Where(i => i.Matches(query, hideSecrets)).OrderBy(i => i.NameRank(query));
    }

    /// <summary>Adds an item, or moves the existing copy of the same content to the top.</summary>
    public ClipItem Add(ClipItem item, byte[]? imagePng = null)
    {
        var existing = _items.Find(i => i.Hash == item.Hash);
        if (existing != null)
        {
            existing.Html = item.Html;
            existing.Rtf = item.Rtf;
            existing.IsFolder = item.IsFolder;
            existing.SourceApp = item.SourceApp;
            Touch(existing);
            return existing;
        }

        if (imagePng != null) WriteImage(item.Id, imagePng);
        _items.Insert(0, item);
        Trim();
        Changed?.Invoke();
        return item;
    }

    /// <summary>These items were just used. The first of them ends up at the top.</summary>
    public void Touch(params IReadOnlyList<ClipItem> items)
    {
        foreach (var item in items.Reverse())
        {
            if (!_items.Remove(item)) continue;
            item.LastUsedUtc = DateTime.UtcNow;
            _items.Insert(0, item);
        }
        Changed?.Invoke();
    }

    /// <summary>Also pins the item, so that it is not dropped. No name takes the name away. Returns false if another item has it.</summary>
    public bool SetName(ClipItem item, string name)
    {
        name = name.Trim();
        if (_items.Exists(i => i != item && i.NameRank(name) == 0)) return false;
        item.Name = name.Length == 0 ? null : name;
        if (item.Name != null) item.Pinned = true;
        Changed?.Invoke();
        return true;
    }

    public void SetImageWords(ClipItem item, IEnumerable<ImageWord> words, string language)
    {
        item.SetImageWords(words, language);
        ImageTextRead?.Invoke(item);
    }

    public void TogglePin(ClipItem item)
    {
        item.Pinned = !item.Pinned;
        Trim();
        Changed?.Invoke();
    }

    public void SetHidden(ClipItem item, bool hidden, bool hideSecrets)
    {
        item.SetHidden(hidden, hideSecrets);
        Changed?.Invoke();
    }

    /// <summary>Deletes what is covered in the list and was last used before that time. Pinned items stay.</summary>
    public void DeleteCovered(DateTime lastUsedBeforeUtc, bool hideSecrets) => DeleteOld(lastUsedBeforeUtc, i => i.IsCovered(hideSecrets));

    /// <summary>Deletes what was last copied or pasted before that time. Pinned items stay.</summary>
    public void DeleteUnused(DateTime lastUsedBeforeUtc) => DeleteOld(lastUsedBeforeUtc, _ => true);

    private void DeleteOld(DateTime lastUsedBeforeUtc, Func<ClipItem, bool> which)
    {
        var old = _items.Where(i => !i.Pinned && i.LastUsedUtc < lastUsedBeforeUtc && which(i)).ToList();
        if (old.Count == 0) return;
        foreach (var item in old) Drop(item);
        Changed?.Invoke();
    }

    /// <summary>Deletes an item, from the disk too. The result can bring it back with <see cref="Restore"/>.</summary>
    public RemovedItem? Remove(ClipItem item)
    {
        int index = _items.IndexOf(item);
        if (index < 0) return null;
        var removed = new RemovedItem(item, index, item.Kind == ClipKind.Image ? LoadImage(item) : null);
        Drop(item);
        Changed?.Invoke();
        return removed;
    }

    public void Restore(RemovedItem removed)
    {
        if (_items.Exists(i => i.Hash == removed.Item.Hash)) return; // copied again in the meantime
        if (removed.Png != null) WriteImage(removed.Item.Id, removed.Png);
        _items.Insert(Math.Min(removed.Index, _items.Count), removed.Item);
        Trim();
        Changed?.Invoke();
    }

    public void ClearUnpinned()
    {
        foreach (var item in _items.Where(i => !i.Pinned).ToList()) Drop(item);
        Changed?.Invoke();
    }

    public void SetMaxItems(int maxItems)
    {
        MaxItems = maxItems;
        Trim();
        Changed?.Invoke();
    }

    /// <summary>Turning persistence off moves images to memory and deletes the files on disk.</summary>
    public void SetPersist(bool persist)
    {
        if (persist == Persist) return;
        var images = _items.Where(i => i.Kind == ClipKind.Image)
            .Select(i => (i.Id, Png: LoadImage(i))).Where(x => x.Png != null).ToList();
        Persist = persist;
        foreach (var (id, png) in images) WriteImage(id, png!);
        if (persist)
        {
            _memoryImages.Clear();
            Save();
        }
        else
        {
            File.Delete(_historyFile);
            if (Directory.Exists(_imageDir)) Directory.Delete(_imageDir, recursive: true);
        }
    }

    public byte[]? LoadImage(ClipItem item)
    {
        return _memoryImages.TryGetValue(item.Id, out var png) ? png : ReadImage(ImagePath(item.Id));
    }

    /// <summary>The same without keeping the UI thread waiting. Still call it from there.</summary>
    public Task<byte[]?> LoadImageAsync(ClipItem item)
    {
        string path = ImagePath(item.Id);
        return _memoryImages.TryGetValue(item.Id, out var png) ? Task.FromResult<byte[]?>(png) : Task.Run(() => ReadImage(path));
    }

    private static byte[]? ReadImage(string path)
    {
        try { return Unprotect(File.ReadAllBytes(path)); }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { return null; }
    }

    public void Save()
    {
        if (!Persist) return;
        WriteAtomically(_historyFile, Protect(JsonSerializer.SerializeToUtf8Bytes(_items)));
    }

    /// <summary>Returns false if a history file existed but was unreadable; it is kept as history.dat.bad.</summary>
    public bool Load()
    {
        if (!Persist || !File.Exists(_historyFile)) return true;
        try
        {
            var loaded = JsonSerializer.Deserialize<List<ClipItem>>(Unprotect(File.ReadAllBytes(_historyFile)));
            _items.Clear();
            _items.AddRange(loaded ?? []);
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            File.Move(_historyFile, _historyFile + ".bad", overwrite: true);
            return false;
        }
        Trim();
        DeleteOrphanedImages();
        return true;
    }

    private void Trim()
    {
        foreach (var item in _items.Where(i => !i.Pinned).Skip(MaxItems).ToList()) Drop(item);

        long total = _items.Sum(i => i.ImageBytes);
        for (int i = _items.Count - 1; i > 0 && total > MaxImageBytes; i--)
        {
            var item = _items[i];
            if (item.Pinned || item.Kind != ClipKind.Image) continue;
            total -= item.ImageBytes;
            Drop(item);
        }
    }

    private void Drop(ClipItem item)
    {
        _items.Remove(item);
        DeleteImage(item);
    }

    private string ImagePath(Guid id) => Path.Combine(_imageDir, id.ToString("N") + ".dat");

    private void WriteImage(Guid id, byte[] png)
    {
        if (Persist) WriteAtomically(ImagePath(id), Protect(png));
        else _memoryImages[id] = png;
    }

    private void DeleteImage(ClipItem item)
    {
        if (item.Kind != ClipKind.Image) return;
        _memoryImages.Remove(item.Id);
        TryDelete(ImagePath(item.Id));
    }

    private void DeleteOrphanedImages()
    {
        if (!Directory.Exists(_imageDir)) return;
        var known = _items.Select(i => ImagePath(i.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(_imageDir).Where(f => !known.Contains(f))) TryDelete(file);
    }

    // A file that cannot be deleted now is an orphan, and the next start removes it.
    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal static void WriteAtomically(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".tmp", bytes);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private static byte[] Protect(byte[] b) => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser);
    private static byte[] Unprotect(byte[] b) => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser);
}
