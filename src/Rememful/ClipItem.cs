using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Windows;

namespace Rememful;

public enum ClipKind { Text, Image, Files }

/// <summary>One history entry. Full-size images live in <see cref="HistoryStore"/>, not here.</summary>
public sealed class ClipItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public ClipKind Kind { get; init; }
    public string Hash { get; init; } = "";
    public string? Text { get; init; }
    public string? Html { get; set; }
    public string? Rtf { get; set; }
    public List<string> Files { get; init; } = [];
    /// <summary>The files are folders. Noted while copying, when they certainly can be reached.</summary>
    public bool IsFolder { get; set; }
    public byte[]? Thumbnail { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public long ImageBytes { get; init; }
    /// <summary>The words in the image with one space between them; null until they have been read, "" when there are none.</summary>
    public string? ImageText { get; set; }
    /// <summary>Where each of those words is: left, top, width and height, in 1/10000 of the image. Kept small, as it is saved often.</summary>
    public int[]? ImageTextPlaces { get; set; }
    /// <summary>How it was read: <see cref="TextRecognizer.Language"/>. When that changes, it is worth reading again.</summary>
    public string? ImageTextLanguage { get; set; }
    public string? SourceApp { get; set; }
    public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;
    public bool Pinned { get; set; }
    /// <summary>A short name the user gave it. Typing that name finds the item first.</summary>
    public string? Name { get; set; }
    /// <summary>What the user chose; null leaves it to the app, which covers the <see cref="Secrets"/> in a text.</summary>
    public bool? Hidden { get; set; }

    public static ClipItem FromText(string text, string? html = null, string? rtf = null) => new()
    {
        Kind = ClipKind.Text, Text = text, Html = html, Rtf = rtf,
        Hash = HashOf(ClipKind.Text, Encoding.UTF8.GetBytes(text)),
    };

    public static ClipItem FromFiles(IEnumerable<string> files)
    {
        var list = files.ToList();
        return new()
        {
            Kind = ClipKind.Files, Files = list, IsFolder = list.Count > 0 && list.All(Directory.Exists),
            Hash = HashOf(ClipKind.Files, Encoding.UTF8.GetBytes(string.Join('\n', list))),
        };
    }

    public static ClipItem FromImage(byte[] png, byte[] thumbnail, int width, int height) => new()
    {
        Kind = ClipKind.Image, Thumbnail = thumbnail, Width = width, Height = height,
        ImageBytes = png.LongLength, Hash = HashOf(ClipKind.Image, png),
    };

    public void SetImageWords(IEnumerable<ImageWord> words, string language)
    {
        var list = words.Where(w => w.Text.Length > 0 && !w.Text.Any(char.IsWhiteSpace)).ToList();
        ImageText = string.Join(' ', list.Select(w => w.Text));
        ImageTextPlaces = list.SelectMany(w => new[] { w.Place.X, w.Place.Y, w.Place.Width, w.Place.Height })
            .Select(v => (int)Math.Round(v * 10000)).ToArray();
        ImageTextLanguage = language;
    }

    /// <summary>Where the searched words are in the image. A word that matches in part counts as a whole.</summary>
    public IReadOnlyList<Rect> FindInImage(string query)
    {
        var found = new List<Rect>();
        if (string.IsNullOrEmpty(ImageText) || ImageTextPlaces == null || query.Length == 0) return found;
        var words = ImageText.Split(' ');
        var matches = MarkedText.FindAll(ImageText, query).ToList();
        var misread = matches.Count == 0 ? Misreading.Find(words, query) : [];
        int start = 0;
        for (int i = 0; i < words.Length && 4 * i + 4 <= ImageTextPlaces.Length; i++)
        {
            int end = start + words[i].Length;
            if (misread.Contains(i) || matches.Exists(m => m.Start < end && m.Start + m.Length > start))
            {
                var p = ImageTextPlaces.AsSpan(4 * i, 4);
                found.Add(new Rect(p[0] / 10000.0, p[1] / 10000.0, p[2] / 10000.0, p[3] / 10000.0));
            }
            start = end + 1;
        }
        return found;
    }

    /// <summary>
    /// Several items as one, in the given order: the files together, or else everything as text with each item on its own
    /// line. Images cannot take part, see <see cref="CanCombine"/>.
    /// </summary>
    public static ClipItem Combine(IReadOnlyList<ClipItem> items)
    {
        if (items.All(i => i.Kind == ClipKind.Files)) return FromFiles(items.SelectMany(i => i.Files).Distinct());
        return FromText(string.Join(Environment.NewLine, items.SelectMany(i => i.Kind == ClipKind.Files ? i.Files : [i.Text!.Trim('\r', '\n')])));
    }

    [JsonIgnore]
    public bool CanCombine => Kind != ClipKind.Image;

    /// <summary>How well the name fits what was typed: 0 is the whole name, 1 its beginning, 2 neither.</summary>
    public int NameRank(string query)
    {
        if (string.IsNullOrEmpty(Name) || query.Length == 0) return 2;
        const CompareOptions loosely = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        // Both, because in Turkish "IBAN" and "iban" are different words.
        CompareInfo[] ways = [CultureInfo.CurrentCulture.CompareInfo, CultureInfo.InvariantCulture.CompareInfo];
        return ways.Any(w => w.Compare(Name, query, loosely) == 0) ? 0 : ways.Any(w => w.IsPrefix(Name, query, loosely)) ? 1 : 2;
    }

    /// <summary>The address when the text is nothing but a web link.</summary>
    [JsonIgnore]
    public Uri? Link => Text is { Length: < 2000 } text && !text.Trim().Any(char.IsWhiteSpace)
        && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is ("http" or "https") ? uri : null;

    /// <summary>The same item, or for a link with tracking in it, one with the clean address.</summary>
    public ClipItem WithoutTracking()
    {
        if (Link is not { } link) return this;
        string clean = Tracking.Remove(Text!, link.Host);
        return clean == Text ? this : FromText(clean); // the formatted versions still have the tracking
    }

    /// <summary>The text when it is nothing but a hex colour such as #2F6FDE.</summary>
    [JsonIgnore]
    public string? HexColour => Text is { Length: < 20 } text && text.Trim() is { Length: 4 or 7 } hex
        && hex[0] == '#' && hex.Skip(1).All(char.IsAsciiHexDigit) ? hex : null;

    private List<Secret> FoundSecrets => _foundSecrets ??= Text == null ? [] : Secrets.Find(Text);
    private List<Secret>? _foundSecrets;
    private string? _coveredText;

    /// <summary>Something in it is covered in the list. It is still pasted in full.</summary>
    public bool IsCovered(bool hideSecrets) => Text != null && (Hidden ?? (hideSecrets && FoundSecrets.Count > 0));

    /// <summary>What it is when nothing else can be seen of it, such as "IBAN"; null when it is not covered, or only in part.</summary>
    public string? CoveredKind(bool hideSecrets)
    {
        if (!IsCovered(hideSecrets)) return null;
        if (Hidden == true) return "Hidden text";
        return FoundSecrets is [var only] && only.Length >= Text!.Trim().Length ? only.Label : null;
    }

    /// <summary>The text as the list may show it.</summary>
    public string? ShownText(bool hideSecrets) => !IsCovered(hideSecrets) ? Text
        : Hidden == true ? Secrets.Dots : _coveredText ??= Secrets.Cover(Text!, FoundSecrets);

    /// <summary>Hiding a text with secrets in it covers only those, any other text all of it.</summary>
    public void SetHidden(bool hidden, bool hideSecrets) => Hidden = !hidden ? false : hideSecrets && FoundSecrets.Count > 0 ? null : true;

    private static string HashOf(ClipKind kind, byte[] content) =>
        $"{kind}:{Convert.ToHexString(SHA256.HashData(content))}";

    /// <summary>What is covered is not found either, or searching would tell what it is.</summary>
    public bool Matches(string query, bool hideSecrets = true)
    {
        return NameRank(query) < 2 || Has(Name) || Has(ShownText(hideSecrets)) || (IsCovered(hideSecrets) && (Has("Hidden") || Has(CoveredKind(hideSecrets)))) || FindInImage(query).Count > 0 || Has(SourceApp) || Files.Any(Has) || Has(Kind.ToString()) || Has(ContentKind.Of(this).Label);
        bool Has(string? s) => s != null && MarkedText.Find(s, query) != null;
    }
}
