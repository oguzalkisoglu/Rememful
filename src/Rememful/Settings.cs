using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Input;
using Microsoft.Win32;

namespace Rememful;

public enum AppTheme { System, Light, Dark }

public sealed class Settings
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, Converters = { new LookConverter(), new JsonStringEnumConverter() },
    };

    /// <summary>Tried in order when another program already uses the default hotkey.</summary>
    public static readonly (ModifierKeys Modifiers, Key Key)[] FallbackHotkeys =
        [(ModifierKeys.Alt, Key.C), (ModifierKeys.Alt, Key.Q)];

    public ModifierKeys HotkeyModifiers { get; set; } = ModifierKeys.Alt;
    public Key HotkeyKey { get; set; } = Key.V;
    /// <summary>Follows Windows until the user flips the dark mode switch.</summary>
    public AppTheme Theme { get; set; } = AppTheme.System;
    /// <summary>See <see cref="Palette.Of"/>.</summary>
    public string Color { get; set; } = Palette.Default;
    /// <summary>Of the background only, in percent. Less than the minimum would hide the window from its owner.</summary>
    public int Opacity { get => _opacity; set => _opacity = Math.Clamp(value, MinOpacity, 100); }
    private int _opacity = 80;
    public const int MinOpacity = 30;
    /// <summary>Frosted glass instead of clear glass, when the background is see-through.</summary>
    public bool BlurBehind { get; set; } = true;
    /// <summary>One of <see cref="Backdrop.Names"/>, or empty for a see-through or plain background.</summary>
    public string Background { get => _background; set => _background = value != null && Backdrop.Exists(value) ? value : ""; }
    private string _background = "";
    /// <summary>The name of one of <see cref="KindColours.All"/>.</summary>
    public string KindColours { get => _kindColours; set => _kindColours = Rememful.KindColours.Of(value).Name; }
    private string _kindColours = Rememful.KindColours.All[0].Name;
    public AppLook Look { get; set; } = AppLook.Clean;
    /// <summary>A font name, or empty for the one Windows uses.</summary>
    public string Font { get => _font; set => _font = value ?? ""; }
    private string _font = "";
    /// <summary>Of the items; everything else grows and shrinks with <see cref="Scale"/>.</summary>
    public int TextSize { get => _textSize; set => _textSize = Math.Clamp(value, TextSizes[0], TextSizes[^1]); }
    private int _textSize = 13;
    /// <summary>Of the whole window, in percent.</summary>
    public int Scale { get => _scale; set => _scale = Math.Clamp(value, Scales[0], Scales[^1]); }
    private int _scale = 100;
    public static readonly int[] TextSizes = [11, 12, 13, 14, 15, 16, 18, 20], Scales = [80, 90, 100, 110, 125, 150];

    /// <summary>The next larger (1) or smaller (-1) size of the window, or the same at the end.</summary>
    public static int NextScale(int scale, int direction) => direction > 0
        ? Scales.FirstOrDefault(s => s > scale, Scales[^1]) : Scales.LastOrDefault(s => s < scale, Scales[0]);

    public int MaxItems { get; set; } = 300;
    /// <summary>Items that were not copied or pasted for so many days are deleted, unless pinned. 0 keeps them.</summary>
    public int UnusedDays { get => _unusedDays; set => _unusedDays = Math.Clamp(value, 0, 3650); }
    private int _unusedDays;
    public static readonly int[] UnusedChoices = [0, 1, 7, 30, 90, 365];
    public bool KeepAfterRestart { get; set; } = true;
    /// <summary>Leave out <see cref="Tracking"/> when a link is used. The history keeps it as it was copied.</summary>
    public bool CleanLinks { get; set; } = true;
    /// <summary>Cover card numbers, IBANs and secret keys in the list, see <see cref="Secrets"/>.</summary>
    public bool HideSecrets { get; set; } = true;
    /// <summary>Delete covered items once they have not been used for <see cref="CoveredLifetime"/>.</summary>
    public bool DeleteCovered { get; set; }
    public static readonly TimeSpan CoveredLifetime = TimeSpan.FromHours(1);
    public bool UpdateAutomatically { get; set; } = true;
    /// <summary>The version that ran last, and the day it ran for the first time.</summary>
    public string Version { get; set; } = "";
    public DateOnly? UpdatedOn { get; set; }

    /// <summary>Remembers the day when this is another version than last time; returns whether it is.</summary>
    public bool NoteVersion(string version, DateOnly today)
    {
        if (Version == version && UpdatedOn != null) return false;
        (Version, UpdatedOn) = (version, today);
        return true;
    }

    /// <summary>False after a new installation. Whoever used the app before there was a tour does not need it.</summary>
    public bool? TourSeen { get; set; }

    public double WindowWidth { get; set; } = 480;
    public double WindowHeight { get; set; } = 660;
    public bool Paused { get; set; }
    /// <summary>Process names without ".exe".</summary>
    public List<string> ExcludedApps { get; set; } = ["KeePass", "KeePassXC", "1Password", "Bitwarden"];

    [JsonIgnore]
    public bool HasDefaultHotkey => (HotkeyModifiers, HotkeyKey) == (ModifierKeys.Alt, Key.V);

    [JsonIgnore]
    public string HotkeyText => DescribeHotkey(HotkeyModifiers, HotkeyKey);

    public bool IsExcluded(string? app) => app != null && ExcludedApps.Contains(app, StringComparer.OrdinalIgnoreCase);

    public static string DescribeHotkey(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (key != Key.None) parts.Add(NameOf(key));
        return string.Join("+", parts);
    }

    private static string NameOf(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => key.ToString()[1..],
        // Several keys have two names, and .NET prints the odd one.
        Key.Return => "Enter", Key.Prior => "Page Up", Key.Next => "Page Down", Key.Back => "Backspace",
        Key.Capital => "Caps Lock", Key.Snapshot => "Print Screen",
        // Punctuation depends on the keyboard layout.
        _ => key.ToString().StartsWith("Oem") && Native.CharacterOf(key) is { } character ? character.ToString() : key.ToString(),
    };

    /// <summary>Why these keys would be a bad choice, or null if they are fine.</summary>
    public static string? HotkeyProblem(ModifierKeys modifiers, Key key)
    {
        string text = DescribeHotkey(modifiers, key);
        if ((modifiers & ~ModifierKeys.Shift) == 0 && key is not (>= Key.F1 and <= Key.F24))
            return $"{text} is needed for typing. Add Ctrl, Alt or Win.";
        bool everyday = key is Key.A or Key.C or Key.S or Key.V or Key.X or Key.Z;
        if ((modifiers == ModifierKeys.Control && everyday) || (modifiers, key) == (ModifierKeys.Alt, Key.F4))
            return $"{text} is needed in every program.";
        return null;
    }

    public static List<string> ParseApps(string text) => text
        .Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(a => a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a[..^4] : a)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>There used to be more looks. Such a name must not make the whole file unreadable.</summary>
    private sealed class LookConverter : JsonConverter<AppLook>
    {
        public override AppLook Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && Enum.GetNames<AppLook>().Contains(reader.GetString())
                ? Enum.Parse<AppLook>(reader.GetString()!) : AppLook.Clean;
        public override void Write(Utf8JsonWriter writer, AppLook look, JsonSerializerOptions options) => writer.WriteStringValue(look.ToString());
    }

    public static Settings Load(string dataDir)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathIn(dataDir)), Json) ?? new();
            s.MaxItems = Math.Clamp(s.MaxItems, 10, 5000);
            s.ExcludedApps ??= [];
            s.TourSeen ??= true;
            return s;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new() { TourSeen = false, UnusedDays = 30 }; } // an update must not start deleting what somebody has
        catch (JsonException)
        {
            File.Move(PathIn(dataDir), PathIn(dataDir) + ".bad", overwrite: true);
            return new();
        }
    }

    public void Save(string dataDir) =>
        HistoryStore.WriteAtomically(PathIn(dataDir), JsonSerializer.SerializeToUtf8Bytes(this, Json));

    private static string PathIn(string dataDir) => Path.Combine(dataDir, "settings.json");
}

/// <summary>"Start with Windows": a registry entry of the user, or in the Store version what Windows offers for that.</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Enabled
    {
        get
        {
            if (StoreVersion.IsRunning) return StoreVersion.StartsWithWindows;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Rememful") != null;
        }
        set
        {
            if (StoreVersion.IsRunning) { StoreVersion.StartsWithWindows = value; return; }
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Rememful", $"\"{Environment.ProcessPath}\" {App.Quiet}");
            else key.DeleteValue("Rememful", throwOnMissingValue: false);
        }
    }
}
