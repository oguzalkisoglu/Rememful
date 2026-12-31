using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Rememful;

/// <summary>All colours of the app, worked out from the one the user picked so that everything stays readable.</summary>
public sealed class Palette(Color picked)
{
    // Up to version 0.9.16 there were eight themes with names.
    private static readonly Dictionary<string, string> OldNames = new()
    {
        ["Emerald"] = "#34D399", ["Cyan"] = "#22D3EE", ["Indigo"] = "#818CF8", ["Violet"] = "#A78BFA",
        ["Rose"] = "#FB7185", ["Coral"] = "#FB923C", ["Amber"] = "#FBBF24", ["Graphite"] = "#D4D4D8",
    };
    /// <summary>Colours that look good everywhere in the app, for those who do not want to search on the wheel.</summary>
    public static readonly (string Name, string Color)[] Ready =
    [
        ("Blue", "#146CFF"), ("Turquoise", "#00CFC8"), ("Spring green", Default),
        ("Orange", "#FF7A1A"), ("Pink", "#FF2E93"), ("Violet", "#7653FF"),
    ];
    public const string Default = "#00FF7F";

    /// <summary>Takes "#RRGGBB" or an old name. Anything else, such as a typing mistake in the settings file, gives the default.</summary>
    public static Palette Of(string? color)
    {
        color = OldNames.GetValueOrDefault(color ?? "", color ?? "");
        bool valid = color.Length == 7 && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit);
        return new(Theme.Parse(valid ? color : Default));
    }

    public Color Picked => picked;

    /// <summary>Always the same in dark mode, whatever the colour; a light tint of it in light mode.</summary>
    public Color Background(bool dark) => dark ? Theme.Parse("#202023") : Theme.Mix(Theme.Parse("#F5F5F5"), picked, 0.04);

    /// <summary>
    /// Exactly the picked colour, unless it would all but vanish into the background. Neon colours are nearly as bright as
    /// a light background, so asking for more contrast would turn them dull; <see cref="AccentText"/> is for what must be read.
    /// </summary>
    public Color Accent(bool dark) => Until(picked, towardsWhite: dark, c => Theme.Contrast(c, Background(dark)) >= (dark ? 2.2 : 1.12));

    /// <summary>White where that can be read, or else nearly black: darkening the colour for the sake of white text would make it dull.</summary>
    public Color TextOnAccent(bool dark) => TextOn(Accent(dark));

    public static Color TextOn(Color area)
    {
        if (Theme.Contrast(area, Colors.White) >= 4.5) return Colors.White;
        return Until(Theme.Mix(area, Colors.Black, 0.85), towardsWhite: false, c => Theme.Contrast(area, c) >= 4.5);
    }

    /// <summary>For small things such as icons and marks, which need more contrast than areas.</summary>
    public Color AccentText(bool dark) => Until(Accent(dark), towardsWhite: dark, c => Theme.Contrast(c, Background(dark)) >= 3.2);

    /// <summary>Behind selected text, which is always white.</summary>
    public Color Selection => Until(picked, towardsWhite: false, c => Theme.Contrast(c, Colors.White) >= 4.6);

    /// <summary>Darkens by brightness alone, so the colour stays pure; lightens by brightness first and only then towards white.</summary>
    internal static Color Until(Color color, bool towardsWhite, Func<Color, bool> good)
    {
        var (hue, saturation, value) = ToHsv(color);
        while (!good(FromHsv(hue, saturation, value)))
        {
            if (!towardsWhite && value > 0) value = Math.Max(0, value - 0.02);
            else if (towardsWhite && value < 1) value = Math.Min(1, value + 0.02);
            else if (towardsWhite && saturation > 0) saturation = Math.Max(0, saturation - 0.02);
            else break;
        }
        return FromHsv(hue, saturation, value);
    }

    private static (double Hue, double Saturation, double Value) ToHsv(Color c)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B)), range = max - Math.Min(c.R, Math.Min(c.G, c.B));
        double hue = range == 0 ? 0 : max == c.R ? (c.G - c.B) / range : max == c.G ? 2 + (c.B - c.R) / range : 4 + (c.R - c.G) / range;
        return (hue * 60, max == 0 ? 0 : range / max, max / 255);
    }

    private static Color FromHsv(double hue, double saturation, double value)
    {
        return Color.FromRgb(Channel(5), Channel(3), Channel(1));
        byte Channel(int n)
        {
            double k = ((n + hue / 60) % 6 + 6) % 6;
            return (byte)Math.Round(255 * value * (1 - saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
        }
    }
}

/// <summary>Applies light or dark mode and a colour theme to the whole app.</summary>
public static class Theme
{
    // The built-in brushes that use the Windows accent, for the controls this app has.
    // Using another kind of control (a slider, say) means adding its brushes here.
    private static readonly string[] AccentKeys =
    [
        "AccentFillColorDefaultBrush", "AccentButtonBackground", "CheckBoxCheckBackgroundFillChecked",
        "CheckBoxCheckBackgroundStrokeChecked", "ComboBoxBorderBrushFocused", "ComboBoxItemPillFillBrush",
        "TextControlFocusedBorderBrush", "SliderThumbBackground", "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedStroke",
        "ToggleButtonBackgroundChecked",
    ];
    private static readonly string[] PointerOverKeys =
    [
        "AccentFillColorSecondaryBrush", "AccentButtonBackgroundPointerOver",
        "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPointerOver",
        "SliderThumbBackgroundPointerOver", "RadioButtonCheckOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedStrokePointerOver",
        "ToggleButtonBackgroundCheckedPointerOver",
    ];
    private static readonly string[] PressedKeys =
    [
        "AccentFillColorTertiaryBrush", "AccentButtonBackgroundPressed",
        "CheckBoxCheckBackgroundFillCheckedPressed", "CheckBoxCheckBackgroundStrokeCheckedPressed",
        "RadioButtonCheckOuterEllipseCheckedFillPressed", "RadioButtonCheckOuterEllipseCheckedStrokePressed",
        "ToggleButtonBackgroundCheckedPressed",
    ];

    public static event Action? Applied;
    /// <summary>Whether dark mode is on right now.</summary>
    public static bool Dark { get; private set; }

    public static void Apply(Application app, AppTheme theme, string color)
    {
        app.ThemeMode = theme switch
        {
            AppTheme.Light => ThemeMode.Light,
            AppTheme.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };

        bool dark = Dark = IsDark(theme);
        var palette = Palette.Of(color);
        var accent = palette.Accent(dark);
        var background = palette.Background(dark);
        Set(accent, AccentKeys);
        Set(Mix(accent, background, 0.12), PointerOverKeys);
        Set(Mix(accent, background, 0.24), PressedKeys);
        Set(palette.AccentText(dark), "AccentTextFillColorPrimaryBrush");
        Set(palette.TextOnAccent(dark), "TextOnAccentFillColorPrimaryBrush",
            "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed");
        Set(palette.Selection, "AccentFillColorSelectedTextBackgroundBrush", "TextControlSelectionHighlightColor");
        Set(background, "SolidBackgroundFillColorBaseBrush");
        SetBrush(FocusedTextBoxBorder(accent, dark), "TextControlBorderBrushFocused", "TextControlElevationBorderFocusedBrush");
        Applied?.Invoke();

        void Set(Color value, params string[] keys) => SetBrush(new SolidColorBrush(value), keys);

        void SetBrush(Brush brush, params string[] keys)
        {
            brush.Freeze();
            foreach (var key in keys)
            {
                // In high contrast mode the user's own colours must win.
                if (SystemParameters.HighContrast) app.Resources.Remove(key);
                else app.Resources[key] = brush;
            }
        }
    }

    /// <summary>A faint outline with a two pixel accent line at the bottom, like the built-in one.</summary>
    private static LinearGradientBrush FocusedTextBoxBorder(Color accent, bool dark) => new()
    {
        MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(0, 2),
        RelativeTransform = new ScaleTransform(1, -1, 0.5, 0.5), // measured from the bottom
        GradientStops =
        [
            new(accent, 1),
            new(dark ? Color.FromArgb(0x12, 255, 255, 255) : Color.FromArgb(0x0F, 0, 0, 0), 1),
        ],
    };

    public static Color Parse(string color) => (Color)ColorConverter.ConvertFromString(color);

    /// <summary>From 1 (the same brightness) to 21 (black and white), as defined for web pages. Text needs 4.5.</summary>
    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);

        static double Luminance(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        static double Linear(byte v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
    }

    /// <summary>Moves a colour towards another one; 0 changes nothing, 1 gives the other colour.</summary>
    public static Color Mix(Color from, Color to, double amount)
    {
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
    }

    public static bool IsDark(AppTheme theme) =>
        theme == AppTheme.Dark || (theme == AppTheme.System && WindowsUsesDarkMode());

    private static bool WindowsUsesDarkMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}
