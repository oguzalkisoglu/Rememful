using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Rememful;

/// <summary>The settings, shown inside the main window. The keys and the theme change at once; the rest waits for Save.</summary>
public partial class SettingsPage : UserControl
{
    private Settings _settings = new();
    private (ModifierKeys Modifiers, Key Key)? _pressed;
    private bool _loading;

    /// <summary>Tries to switch to a hotkey; returns false if another program uses it.</summary>
    public Func<ModifierKeys, Key, bool> TryHotkey { get; set; } = (_, _) => true;
    /// <summary>True while a new hotkey is being typed, so the current one must not fire.</summary>
    public event Action<bool>? HotkeyEditing;
    /// <summary>New keys are in the settings object and already work.</summary>
    public event Action? HotkeyChanged;
    public event Action<AppTheme, string>? ThemeChanged;
    public event Action<AppLook>? LookChanged;
    public event Action<int, bool>? GlassChanged;
    /// <summary>Font name (empty for the usual one), text size and scale in percent.</summary>
    public event Action<string, int, int>? TextChanged;
    public event Action? Saved;
    /// <summary>Saved or cancelled: go back to the list.</summary>
    public event Action? Done;

    public static string AppVersion => typeof(SettingsPage).Assembly.GetName().Version!.ToString(3);

    public SettingsPage()
    {
        InitializeComponent();
        if (StoreVersion.IsRunning) UpdateBox.Visibility = Visibility.Collapsed; // the Store has its own setting for that
        DarkSwitch.Checked += (_, _) => ChangeTheme(AppTheme.Dark, _settings.Color);
        DarkSwitch.Unchecked += (_, _) => ChangeTheme(AppTheme.Light, _settings.Color);
        foreach (var look in Enum.GetValues<AppLook>())
        {
            var (name, description) = (Look.Of(look).Name, Look.Of(look).Description);
            var choice = new RadioButton { Content = $"{name}  –  {description}", GroupName = "Look", Tag = look };
            choice.Checked += (_, _) => { if (!_loading) LookChanged?.Invoke(look); };
            Looks.Children.Add(choice);
        }
        foreach (var font in InstalledFonts())
        {
            var choice = new ComboBoxItem { Content = font.Length == 0 ? "Windows default" : font, Tag = font };
            if (font.Length > 0) choice.FontFamily = new FontFamily(font); // each name in its own font
            FontBox.Items.Add(choice);
        }
        foreach (int size in Settings.TextSizes) TextSizeBox.Items.Add(new ComboBoxItem { Content = size == 13 ? "13 (normal)" : $"{size}", Tag = size });
        foreach (int scale in Settings.Scales) ScaleBox.Items.Add(new ComboBoxItem { Content = scale == 100 ? "100 % (normal)" : $"{scale} %", Tag = scale });
        foreach (var box in new[] { FontBox, TextSizeBox, ScaleBox }) box.SelectionChanged += (_, _) => ChangeText();
        OpacitySlider.Minimum = Settings.MinOpacity;
        OpacitySlider.ValueChanged += (_, _) => ChangeGlass();
        BlurSwitch.Checked += (_, _) => ChangeGlass();
        BlurSwitch.Unchecked += (_, _) => ChangeGlass();
        Wheel.Chosen += cell =>
        {
            ShowColour(cell.Color);
            ChangeTheme(_settings.Theme, $"#{cell.Color.R:X2}{cell.Color.G:X2}{cell.Color.B:X2}");
        };
        foreach (var (name, color) in Palette.Ready)
        {
            var choice = new RadioButton { Style = (Style)Resources["ReadyColour"], GroupName = "ReadyColour", ToolTip = name, Tag = name,
                Background = new SolidColorBrush(Theme.Parse(color)) };
            System.Windows.Automation.AutomationProperties.SetName(choice, name);
            choice.Checked += (_, _) =>
            {
                if (_loading || _showingColour) return;
                ShowColour(Theme.Parse(color));
                ChangeTheme(_settings.Theme, color);
            };
            ReadyColours.Children.Add(choice);
        }
    }

    private bool _showingColour;

    /// <summary>Marks it on the wheel and among the ready-made ones, if it is there. This does not count as choosing.</summary>
    private void ShowColour(Color color)
    {
        _showingColour = true;
        ColorName.Text = Wheel.Show(color).ColorName;
        foreach (RadioButton choice in ReadyColours.Children)
        {
            choice.IsChecked = ((SolidColorBrush)choice.Background).Color == color;
            if (choice.IsChecked == true) ColorName.Text = (string)choice.Tag;
        }
        _showingColour = false;
    }

    public void Load(Settings settings)
    {
        _loading = true;
        _settings = settings;
        DarkSwitch.IsChecked = Theme.IsDark(settings.Theme);
        ShowColour(Palette.Of(settings.Color).Picked);
        foreach (RadioButton choice in Looks.Children) choice.IsChecked = (AppLook)choice.Tag == settings.Look;
        (OpacitySlider.Value, BlurSwitch.IsChecked) = (settings.Opacity, settings.BlurBehind);
        ShowOpacity();
        Choose(FontBox, settings.Font);
        Choose(TextSizeBox, settings.TextSize);
        Choose(ScaleBox, settings.Scale);
        ShowSample();
        HotkeyButton.Content = settings.HotkeyText;
        HotkeyHint.Text = ClickHint;
        MaxItemsBox.Text = settings.MaxItems.ToString();
        AppsBox.Text = string.Join(Environment.NewLine, settings.ExcludedApps);
        PersistBox.IsChecked = settings.KeepAfterRestart;
        AutostartBox.IsChecked = Autostart.Enabled;
        CleanLinksBox.IsChecked = settings.CleanLinks;
        UpdateBox.IsChecked = settings.UpdateAutomatically;
        VersionText.Text = $"Rememful {AppVersion}" + (settings.UpdatedOn is { } day
            ? $"\nLast updated: {day.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}" : "");
        ErrorText.Visibility = Visibility.Collapsed;
        _loading = false;
    }

    /// <summary>Fonts that are easy to read in a list; only those this PC has.</summary>
    private static IEnumerable<string> InstalledFonts()
    {
        string[] good = ["Aptos", "Arial", "Bahnschrift", "Calibri", "Candara", "Cascadia Mono", "Comic Sans MS", "Consolas", "Corbel",
            "Georgia", "Segoe UI Variable Text", "Sitka Text", "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana"];
        var installed = Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return good.Where(installed.Contains).Prepend("");
    }

    /// <summary>A value typed into the settings file by hand may not be among the choices; then none is shown.</summary>
    private static void Choose(ComboBox box, object value) =>
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag.Equals(value));

    private void ShowSample() => Sample.FontSize = _settings.TextSize;

    private void ChangeText()
    {
        if (_loading) return;
        TextChanged?.Invoke(Chosen(FontBox, _settings.Font), Chosen(TextSizeBox, _settings.TextSize), Chosen(ScaleBox, _settings.Scale));
        ShowSample();
        static T Chosen<T>(ComboBox box, T current) => box.SelectedItem is ComboBoxItem { Tag: T value } ? value : current;
    }

    private void ChangeGlass()
    {
        if (_loading) return;
        ShowOpacity();
        GlassChanged?.Invoke((int)Math.Round(OpacitySlider.Value), BlurSwitch.IsChecked == true);
    }

    private void ShowOpacity()
    {
        OpacityText.Text = $"{OpacitySlider.Value:0} %";
        BlurLine.IsEnabled = Math.Round(OpacitySlider.Value) < 100; // nothing shows through a solid background
        BlurLine.Opacity = BlurLine.IsEnabled ? 1 : 0.4;
    }

    private void ChangeTheme(AppTheme theme, string color)
    {
        if (!_loading) ThemeChanged?.Invoke(theme, color);
    }

    // ---- Choosing other keys: click, press them, done. They work as soon as they are let go.

    private const string ClickHint = "Click the button to change them";

    internal bool IsRecordingHotkey { get; private set; }

    private void OnHotkeyClick(object sender, RoutedEventArgs e)
    {
        IsRecordingHotkey = true;
        _pressed = null;
        HotkeyEditing?.Invoke(true); // or pressing the current keys would close the window
        HotkeyButton.Content = "Press the keys…";
        HotkeyHint.Text = "For example Alt+A or Ctrl+Shift+Space. Esc cancels.";
        HotkeyButton.Focus();
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsRecordingHotkey) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;
        if (key == Key.Escape && modifiers == ModifierKeys.None) { StopRecording(ClickHint); return; }
        bool onlyModifier = key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed;
        _pressed = onlyModifier ? null : (modifiers, key);
        HotkeyButton.Content = onlyModifier
            ? (modifiers == ModifierKeys.None ? "Press the keys…" : Settings.DescribeHotkey(modifiers, Key.None) + "+…")
            : Settings.DescribeHotkey(modifiers, key);
    }

    // Not earlier: the keys would fire at once while they are still held down.
    private void OnHotkeyKeyUp(object sender, KeyEventArgs e)
    {
        if (!IsRecordingHotkey) return;
        e.Handled = true;
        if (_pressed is var (modifiers, key)) UseHotkey(modifiers, key);
        else if (Keyboard.Modifiers == ModifierKeys.None) HotkeyButton.Content = "Press the keys…";
    }

    private void OnHotkeyFocusLost(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (IsRecordingHotkey) StopRecording(ClickHint);
    }

    internal void UseHotkey(ModifierKeys modifiers, Key key)
    {
        string text = Settings.DescribeHotkey(modifiers, key);
        string? problem = Settings.HotkeyProblem(modifiers, key)
            ?? (TryHotkey(modifiers, key) ? null : $"{text} is already used by Windows or another program.");
        if (problem != null)
        {
            StopRecording($"{problem} Still {_settings.HotkeyText}.");
            return;
        }
        (_settings.HotkeyModifiers, _settings.HotkeyKey) = (modifiers, key);
        HotkeyChanged?.Invoke();
        StopRecording($"Done. {text} opens the list from now on.");
    }

    private void StopRecording(string hint)
    {
        IsRecordingHotkey = false;
        _pressed = null;
        HotkeyButton.Content = _settings.HotkeyText;
        HotkeyHint.Text = hint;
        HotkeyEditing?.Invoke(false);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(MaxItemsBox.Text, out int max) || max is < 10 or > 5000)
        {
            ShowError("Enter a number of items between 10 and 5000.");
            return;
        }
        _settings.MaxItems = max;
        _settings.ExcludedApps = Settings.ParseApps(AppsBox.Text);
        _settings.KeepAfterRestart = PersistBox.IsChecked == true;
        _settings.CleanLinks = CleanLinksBox.IsChecked == true;
        _settings.UpdateAutomatically = UpdateBox.IsChecked == true;
        bool autostart = AutostartBox.IsChecked == true;
        if (Autostart.Enabled != autostart) Autostart.Enabled = autostart;
        Saved?.Invoke();
        if (Autostart.Enabled != autostart)
        {
            ShowError("Saved, but Windows does not let Rememful start by itself. Turn it on in the Windows settings, under Apps, Startup.");
            return;
        }
        Done?.Invoke();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Done?.Invoke();

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
