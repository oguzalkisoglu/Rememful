using System.Windows;
using System.Windows.Media;

namespace Rememful;

public enum AppLook { Clean, Polished, Timeline }

/// <summary>
/// What differs between the looks of the list. The window's styles read these values as resources, so a
/// look can be changed while the window is open.
/// </summary>
public sealed record Look
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    /// <summary>Whether the keys are explained below the list.</summary>
    public bool ShowsKeys { get; init; }
    /// <summary>How far from the start of a row the highlight begins.</summary>
    public double HighlightInset { get; init; }
    /// <summary>Headings: Last hour, Today, Yesterday and so on.</summary>
    public bool ByDay { get; init; }
    /// <summary>The website of a link and the name of a file are strong, the rest of them is grey.</summary>
    public bool StressesNames { get; init; }
    /// <summary>Where the search box starts. Its text and icon stay exactly above those of the items.</summary>
    public double SearchInset { get; init; } = 12;

    private static readonly Look Clean = new() { Name = "Clean", Description = "Only your items, and the most of them" };
    private static readonly Look Polished = new() { Name = "Polished", Description = "Icons on tiles, and names that stand out", StressesNames = true, SearchInset = 10 };
    private static readonly Look Timeline = new() { SearchInset = 16, Name = "Timeline", Description = "Your day along a line", ShowsKeys = true, ByDay = true, HighlightInset = 38 };

    public static Look Of(AppLook look) => look switch
    {
        AppLook.Polished => Polished,
        AppLook.Timeline => Timeline,
        _ => Clean,
    };
    public static AppLook Next(AppLook look) => (AppLook)(((int)look + 1) % Enum.GetValues<AppLook>().Length);

    /// <summary>The heading an item belongs under; both times are local.</summary>
    public static string DayOf(DateTime used, DateTime now) => (now.Date - used.Date).Days switch
    {
        _ when used <= now && now - used < TimeSpan.FromHours(1) => "Last hour",
        <= 0 => "Today",
        1 => "Yesterday",
        < 7 => used.DayOfWeek.ToString(),
        _ => "Earlier",
    };

    /// <summary>Has to run again whenever the theme changes, because the colours are worked out from it.</summary>
    public static void Apply(FrameworkElement window, AppLook look, bool glass)
    {
        bool clean = look == AppLook.Clean, polished = look == AppLook.Polished, timeline = look == AppLook.Timeline, dark = Theme.Dark, highContrast = SystemParameters.HighContrast;
        Brush accent = Of("AccentFillColorDefaultBrush"), none = Brushes.Transparent;
        Color under = ColorOf(Of("SolidBackgroundFillColorBaseBrush")), colour = ColorOf(accent);

        // In high contrast mode only the plain system colours are safe: just an outline then.
        Color tint = highContrast ? under : Tint(under, colour, dark, gentle: polished);
        Set("Glow", new SolidColorBrush(tint));
        Set("GlowLine", new Thickness(highContrast ? 2 : polished ? 0 : 1.5));
        Set("GlowCorner", new CornerRadius(clean ? 6 : 8));

        // Timeline has round icons on a line, Polished has them on tiles, Clean has bare ones.
        Set("Rail", timeline ? Visibility.Visible : Visibility.Hidden);
        Set("RailBrush", highContrast ? Of("TextFillColorPrimaryBrush") : new SolidColorBrush(Theme.Mix(under, dark ? Colors.White : Colors.Black, 0.15)));
        Set("TileOpacity", clean ? 0.0 : 1.0);
        Set("TileCorner", new CornerRadius(polished ? 8 : 14));
        Set("TileChosen", polished ? 1.0 : 0.0); // the tile of the highlighted row gets the full colour of its kind
        Set("InkOpacity", clean && !dark ? 1.0 : 0.0); // the icons of Timeline are beside the highlight
        Set("Ink", Of("TextFillColorPrimaryBrush"));
        Set("ImageCorner", new CornerRadius(polished ? 6 : 3));
        Set("TileRing", new Thickness(timeline ? 1.5 : 0));

        Set("RowButtonsBack", FadeIn(under));
        Set("RowButtonsBackSelected", FadeIn(tint));

        // The list disappears softly at the top and the bottom. On glass the window does that another way.
        Set("EdgeTop", glass ? none : Edge(under, 0, 1));
        Set("EdgeBottom", glass ? none : Edge(under, 1, 0));

        // Filters: outlined buttons, the chosen one filled with the colour; or bare words, the chosen one softly tinted.
        Set("FilterMargin", new Thickness(polished ? 10 : 16, clean ? 17 : 12, 16, 0));
        Set("FilterCorner", new CornerRadius(clean ? 14 : polished ? 7 : 6));
        Set("FilterLine", new Thickness(clean ? 1 : 0));
        // On glass everything that lies on it is glass too: thinner or thicker, never a solid grey.
        Set("FilterBack", !clean ? none : glass ? Sheer(Colors.White, dark ? 0.09 : 0.5) : Of("CardBackgroundFillColorDefaultBrush"));
        Set("FilterStroke", !clean ? none : glass ? Sheer(Colors.White, dark ? 0.16 : 0.7) : Of("CardStrokeColorDefaultBrush"));
        Set("GlassRim", glass ? Sheer(Colors.White, dark ? 0.22 : 0.75) : none); // the light on the edge of a pane
        if (glass) Set("TextFillColorSecondaryBrush", Sheer(dark ? Colors.White : Colors.Black, dark ? 0.86 : 0.76)); // grey text would drown in what is behind
        else window.Resources.Remove("TextFillColorSecondaryBrush");
        Set("FilterText", Of(clean ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush"));

        Set("FilterGlow", accent);
        Set("FilterTextChecked", Of("TextOnAccentFillColorPrimaryBrush"));

        Set("SearchIcon", Of(clean || polished ? "AccentTextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush"));
        Set("SearchLine", clean ? Visibility.Visible : Visibility.Collapsed);
        Set("KeyBack", glass ? SheerField(dark) : Field(under, dark));

        Brush Of(string key) => window.TryFindResource(key) as Brush ?? Brushes.Transparent;
        void Set(string key, object value)
        {
            if (value is Freezable { CanFreeze: true } freezable) freezable.Freeze();
            window.Resources[key] = value;
        }
    }

    private static readonly string[] FieldBacks =
        ["TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused"];
    private static readonly string[] FieldLines =
        ["TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused",
         "TextControlElevationBorderBrush", "TextControlElevationBorderFocusedBrush"];

    /// <summary>The normal text box, but as a plain field (Timeline, Polished) or without any box (Clean). High contrast mode keeps its own.</summary>
    public static void ApplyToSearch(FrameworkElement box, AppLook look, bool glass)
    {
        foreach (var key in FieldBacks.Concat(FieldLines)) box.Resources.Remove(key);
        box.Resources.Remove("ControlCornerRadius");
        if (SystemParameters.HighContrast) return;
        if (look == AppLook.Polished) box.Resources["ControlCornerRadius"] = new CornerRadius(7);
        bool dark = Theme.Dark;
        Color under = ColorOf((Brush)box.FindResource("SolidBackgroundFillColorBaseBrush")), ink = dark ? Colors.White : Colors.Black;
        Brush back = Brushes.Transparent, line = Brushes.Transparent;
        // Clearly a place to type in: a stronger area than the key caps have, and a thin outline.
        if (look != AppLook.Clean) (back, line) = glass ? (Sheer(ink, dark ? 0.16 : 0.1), Sheer(ink, dark ? 0.34 : 0.32))
            : (Field(under, dark, 0.1), Field(under, dark, 0.32));
        foreach (var key in FieldBacks) box.Resources[key] = back;
        foreach (var key in FieldLines) box.Resources[key] = line;
    }

    /// <summary>Behind the highlighted row: as much of the theme's colour as the text on it allows.</summary>
    public static Color Tint(Color under, Color accent, bool dark, bool gentle = false)
    {
        var text = dark ? Colors.White : Theme.Parse("#1B1B1B");
        // On a light background a pale colour needs more to be seen at all, while a pure one soon becomes glaring.
        double strongest = Math.Max(accent.R, Math.Max(accent.G, accent.B)), weakest = Math.Min(accent.R, Math.Min(accent.G, accent.B));
        double purity = strongest == 0 ? 0 : 1 - weakest / strongest;
        double amount = dark ? 0.34 : 0.78 - (gentle ? 0.66 : 0.42) * purity; // gentle: the tile shows the full colour already
        while (amount > 0.05 && Theme.Contrast(Theme.Mix(under, accent, amount), text) < 7.2) amount -= 0.02;
        return Theme.Mix(under, accent, amount);
    }

    /// <summary>Lets the text fade out before the buttons instead of cutting it off.</summary>
    private static LinearGradientBrush FadeIn(Color color) =>
        new([new(Color.FromArgb(0, color.R, color.G, color.B), 0), new(color, 1)], new(0, 0), new(28, 0)) { MappingMode = BrushMappingMode.Absolute };

    private static LinearGradientBrush Edge(Color color, double solid, double clear) =>
        new([new(color, solid), new(Color.FromArgb(0, color.R, color.G, color.B), clear)], new(0, 0), new(0, 1));

    private static SolidColorBrush SheerField(bool dark) => Sheer(dark ? Colors.White : Colors.Black, dark ? 0.1 : 0.08);

    private static SolidColorBrush Sheer(Color color, double amount)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * amount), color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Field(Color background, bool dark, double amount = 0.055)
    {
        var brush = new SolidColorBrush(Theme.Mix(background, dark ? Colors.White : Colors.Black, amount));
        brush.Freeze();
        return brush;
    }

    private static Color ColorOf(Brush brush) => (brush as SolidColorBrush)?.Color ?? Colors.Gray;
}
