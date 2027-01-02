using System.Windows;
using System.Windows.Media;

namespace Rememful;

/// <summary>A ready-made set of colours, one for each kind of item. Neighbours differ clearly, so the kinds are easy to tell apart.</summary>
public sealed class KindColours
{
    /// <summary>The kinds in the order of the colours below; image files share the colour of images.</summary>
    public static readonly ContentKind[] Kinds =
        [ContentKind.Text, ContentKind.Link, ContentKind.Colour, ContentKind.Image, ContentKind.Audio, ContentKind.Video, ContentKind.Pdf, ContentKind.Document,
         ContentKind.Archive, ContentKind.Program, ContentKind.Code, ContentKind.Model, ContentKind.Folder, ContentKind.File, ContentKind.Hidden];

    public static readonly KindColours[] All =
    [
        new("Neon", "FF7A1A 00C8FF FF2BF0 00FF66 FF2E86 9D45FF FF3347 0040FF 6B5CFF 00F0D2 A6FF00 8CA0BC FFE100 A3B1C6 FFB800"),
        new("Rainbow", "5B6CFF 00AEEF FF5FC4 2ECC40 FF7A00 8E44EC F0203C 1C7DF2 B5651D 00B8A0 9BD400 FF4F2E FFD000 7A8CA0 E0A000"),
        new("Tropical", "FF7F11 00B4D8 FF6B9A 06D6A0 FF8C61 9B5DE5 EF476F 118AB2 5F77D8 2EC4B6 B5E048 3B6E8F FFD166 8FA6B2 F4A300"),
        new("Pastel", "FFAF80 8EC9FF F7B0E6 9BE8B0 FFB3C7 CDB5FF FF9F9F A0E4F5 B5B9FF 9EEBDC D4F09A B8C4E0 FFEE8A C9CFD8 F5D08A"),
        new("Nordic", "D9956B 5E81AC B48EAD A3BE8C D08770 8E7CC3 BF616A 88C0D0 6F7FB5 8FBCBB B5C77A 4C566A EBCB8B 9AA5B8 D8B25E"),
        new("Retro", "F08C4B 2A9D8F E07AA0 8AB17D E76F51 7B5EA7 C8442F 3D7EA6 8C5E3C 57B8A5 A8B545 5E6472 EBCB6A 9A9A8C D99A2B"),
        new("Earth", "C97B2A 4F7CAC B56576 6A994E D4713D 7D5A8C A63D2F 5C9EAD 8A6A45 3F8F80 A7B044 6B5D4F E0B04A A39888 B5892E"),
        new("Jewel", "C2480E 0F52BA B0127B 0B8A50 C2185B 6A1FB0 A8102A 006D8F 3F2FA8 00796B 5E7D0A 4B5D78 C98A00 5F6B7A 9A6A00"),
    ];

    /// <summary>The set in use, for the whole app like <see cref="Theme"/>.</summary>
    public static KindColours Current { get; set; } = All[0];

    /// <summary>Unknown names, such as a typing mistake in the settings file, give the first set.</summary>
    public static KindColours Of(string? name) => All.FirstOrDefault(s => s.Name == name) ?? All[0];

    private readonly Color[] _colours;

    private KindColours(string name, string colours)
    {
        Name = name;
        _colours = [.. colours.Split(' ').Select(c => Theme.Parse("#" + c))];
        Strip = NewStrip(_colours);
    }

    public string Name { get; }
    /// <summary>All colours side by side with sharp steps between them.</summary>
    public Brush Strip { get; }
    public override string ToString() => Name; // what a screen reader says

    /// <summary>For areas, such as the tile of the highlighted item.</summary>
    public Color Area(ContentKind kind) => _colours[Array.IndexOf(Kinds, kind == ContentKind.ImageFile ? ContentKind.Image : kind)];

    /// <summary>For the thin lines of an icon, which need more contrast than an area.</summary>
    public Color Icon(ContentKind kind, bool dark)
    {
        if (this == All[0]) return kind.Color(dark);
        var back = Theme.Parse(dark ? "#202023" : "#EBEBEB"); // the least favourable one of Palette.Background
        return Palette.Until(Area(kind), towardsWhite: dark, c => Theme.Contrast(c, back) >= (dark ? 4.6 : 3.1));
    }

    private static LinearGradientBrush NewStrip(Color[] colours)
    {
        var stops = colours.SelectMany((c, i) => new GradientStop[] { new(c, (double)i / colours.Length), new(c, (i + 1.0) / colours.Length) });
        var brush = new LinearGradientBrush([.. stops], new Point(0, 0), new Point(1, 0));
        brush.Freeze();
        return brush;
    }
}
