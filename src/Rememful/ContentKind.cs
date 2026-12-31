using System.Windows.Media;

namespace Rememful;

/// <summary>What an item is to the user: its icon, its name and its colours in dark and light mode.</summary>
public sealed record ContentKind(string Label, string Plural, string Glyph, string DarkColor, string LightColor)
{
    // The glyphs exist in both Segoe Fluent Icons (Windows 11) and Segoe MDL2 Assets (Windows 10).
    public static readonly ContentKind
        Text = new("Text", "Texts", "\uE8D2", "#FF8126", "#F04E00"),
        Link = new("Link", "Links", "\uE71B", "#3D94FF", "#0A6CFF"),
        Colour = new("Colour", "Colours", "\uE790", "#FF4DFF", "#E000E0"),
        Image = new("Image", "Images", "\uEB9F", "#00FF66", "#009C3C"),
        ImageFile = new("Image file", "Image files", "\uEB9F", "#00FF66", "#009C3C"),
        Audio = new("Audio", "Audio files", "\uE8D6", "#FF4D9E", "#FF0073"),
        Video = new("Video", "Videos", "\uE714", "#B870FF", "#9333FF"),
        Pdf = new("PDF", "PDFs", "\uEA90", "#FF5C5C", "#FF1A2B"),
        Document = new("Document", "Documents", "\uE8A5", "#00C8FF", "#0088E0"),
        Archive = new("Archive", "Archives", "\uF012", "#9494FF", "#5247FF"),
        Program = new("Program", "Programs", "\uECAA", "#00FFE0", "#00948A"),
        Code = new("Code", "Code files", "\uE943", "#B0FF00", "#529400"),
        Model = new("3D model", "3D models", "\uE7B8", "#CBD5E1", "#475569"),
        Folder = new("Folder", "Folders", "\uE8B7", "#FFE100", "#C47000"),
        File = new("File", "Files", "\uE7C3", "#CBD5E1", "#475569"),
        Hidden = new("Hidden", "Hidden", "\uE72E", "#FFC21A", "#A86200");

    public static readonly ContentKind[] All =
        [Text, Link, Colour, Image, ImageFile, Audio, Video, Pdf, Document, Archive, Program, Code, Model, Folder, File, Hidden];

    private static readonly Dictionary<string, ContentKind> ByExtension = new(StringComparer.OrdinalIgnoreCase);

    static ContentKind()
    {
        Register(ImageFile, "png jpg jpeg jfif gif bmp webp tif tiff svg ico heic heif avif psd raw dng cr2 nef arw");
        Register(Audio, "mp3 wav flac aac m4a ogg oga opus wma aif aiff mid midi amr");
        Register(Video, "mp4 mov mkv avi wmv webm m4v mpg mpeg flv 3gp mts m2ts vob");
        Register(Pdf, "pdf");
        Register(Document, "txt md rtf doc docx odt xls xlsx ods csv ppt pptx odp epub log pages numbers key");
        Register(Archive, "zip rar 7z tar gz bz2 xz tgz iso cab");
        Register(Program, "exe msi msix appx bat cmd lnk apk dll");
        Register(Code, "cs js ts tsx jsx py java c cpp h hpp go rs rb php html htm css json xml yml yaml sql sh ps1 xaml ipynb");
        Register(Model, "stl obj 3mf step stp fbx blend gcode glb gltf");

        static void Register(ContentKind kind, string extensions)
        {
            foreach (var extension in extensions.Split(' ')) ByExtension.Add("." + extension, kind);
        }
    }

    public static ContentKind Of(ClipItem item) => item.Kind switch
    {
        ClipKind.Image => Image,
        ClipKind.Files => OfFiles(item),
        _ => item.Link != null ? Link : item.HexColour != null ? Colour : Text,
    };

    /// <summary>"Audio" for one file, "3 audio files" for several of a kind, "3 files" for a mixture.</summary>
    public static string Describe(ClipItem item)
    {
        var kind = Of(item);
        if (item.Files.Count < 2) return kind.Label;
        bool isName = kind == Pdf || kind == Model; // keeps its capitals
        return $"{item.Files.Count} {(isName ? kind.Plural : kind.Plural.ToLowerInvariant())}";
    }

    public Color Color(bool dark) => (Color)ColorConverter.ConvertFromString(dark ? DarkColor : LightColor);

    // Only the names are looked at: asking the disk could hang on a network drive that is gone.
    private static ContentKind OfFiles(ClipItem item)
    {
        if (item.IsFolder) return Folder;
        var kinds = item.Files.Select(f => ByExtension.GetValueOrDefault(Path.GetExtension(f), File)).Distinct().Take(2).ToList();
        return kinds.Count == 1 ? kinds[0] : File;
    }
}
