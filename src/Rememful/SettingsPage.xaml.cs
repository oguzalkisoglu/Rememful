using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Rememful;

/// <summary>The settings, shown inside the main window. The keys and the theme change at once; the rest waits for Save.</summary>
public partial class SettingsPage : UserControl
{
    private Settings _settings = new();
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
    /// <summary>One of <see cref="Backdrop.Names"/>, or empty.</summary>
    public event Action<string>? BackgroundChanged;
    /// <summary>The name of one of <see cref="KindColours.All"/>.</summary>
    public event Action<string>? KindColoursChanged;
    /// <summary>Font name (empty for the usual one), text size and scale in percent.</summary>
    public event Action<string, int, int>? TextChanged;
    public event Action? TourWanted;
    public event Action? Saved;
    /// <summary>Saved or cancelled: go back to the list.</summary>
    public event Action? Done;

    public static string AppVersion => typeof(SettingsPage).Assembly.GetName().Version!.ToString(3);

    public SettingsPage()
    {
        InitializeComponent();
        _recorder = new HotkeyRecorder(HotkeyButton, HotkeyHint, this);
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
        foreach (int days in Settings.UnusedChoices) UnusedBox.Items.Add(new ComboBoxItem { Tag = days,
            Content = days switch { 0 => "Never", 1 => "1 day", 365 => "1 year", _ => $"{days} days" } });
        foreach (var box in new[] { FontBox, TextSizeBox, ScaleBox }) box.SelectionChanged += (_, _) => ChangeText();
        BackdropBox.SelectionChanged += (_, _) =>
        {
            if (BackdropBox.SelectedValue is not string name) return;
            GlassLines.IsEnabled = name.Length == 0;
            if (!_loading && name != _settings.Background) BackgroundChanged?.Invoke(name);
        };
        KindColoursBox.ItemsSource = KindColours.All;
        KindColoursBox.DropDownOpened += (_, _) => KindStrip.Visibility = Visibility.Visible;
        KindColoursBox.SelectionChanged += (_, _) =>
        {
            if (KindColoursBox.SelectedItem is not KindColours set) return;
            ShowKindColours(set);
            if (!_loading && set.Name != _settings.KindColours) KindColoursChanged?.Invoke(set.Name);
        };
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
            var choice = NewReadyColour(name, color);
            choice.Checked += (_, _) =>
            {
                if (_loading || _showingColour) return;
                ShowColour(Theme.Parse(color));
                ChangeTheme(_settings.Theme, color);
            };
            ReadyColours.Children.Add(choice);
        }
    }

    internal RadioButton NewReadyColour(string name, string color)
    {
        var choice = new RadioButton { Style = (Style)Resources["ReadyColour"], GroupName = "ReadyColour", ToolTip = name, Tag = name,
            Background = new SolidColorBrush(Theme.Parse(color)) };
        System.Windows.Automation.AutomationProperties.SetName(choice, name);
        return choice;
    }

    /// <summary>The pictures are deeper in dark mode, and so are the samples of them.</summary>
    private void ShowBackdrops()
    {
        BackdropBox.ItemsSource = Backdrop.Names.Select(n => new BackdropChoice(n, n, Backdrop.Brush(n, Theme.Dark, sample: true)))
            .Prepend(new BackdropChoice("", "See-through", null)).ToList();
        BackdropBox.SelectedValue = _settings.Background;
    }

    /// <summary>One strip of all colours, each with the icon of the kind it belongs to.</summary>
    private void ShowKindColours(KindColours set)
    {
        KindStrip.Background = set.Strip;
        KindIcons.Children.Clear();
        foreach (var kind in KindColours.Kinds)
            KindIcons.Children.Add(new Border
            {
                Background = Brushes.Transparent, ToolTip = kind.Label, // see-through, but the mouse finds it everywhere
                Child = new TextBlock
                {
                    Text = kind.Glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12,
                    Foreground = new SolidColorBrush(Palette.TextOn(set.Area(kind))),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            });
    }

    private void OnColours(object sender, RoutedEventArgs e)
    {
        ShowColours(Colours.Visibility != Visibility.Visible);
        // The wheel may lie below the edge. Once it has its place.
        if (Colours.IsVisible) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => Colours.BringIntoView());
    }

    private void ShowColours(bool show)
    {
        Colours.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ColourArrow.Text = show ? "\uE70E" : "\uE70D";
    }

    private bool _showingColour;

    /// <summary>Marks it on the wheel and among the ready-made ones, if it is there. This does not count as choosing.</summary>
    private void ShowColour(Color color)
    {
        _showingColour = true;
        ColorName.Text = Wheel.Show(color).ColorName;
        ColourDot.Fill = new SolidColorBrush(color);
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
        ShowColours(false);
        KindStrip.Visibility = Visibility.Collapsed;
        DarkSwitch.IsChecked = Theme.IsDark(settings.Theme);
        ShowColour(Palette.Of(settings.Color).Picked);
        foreach (RadioButton choice in Looks.Children) choice.IsChecked = (AppLook)choice.Tag == settings.Look;
        (OpacitySlider.Value, BlurSwitch.IsChecked) = (settings.Opacity, settings.BlurBehind);
        ShowOpacity();
        ShowBackdrops();
        KindColoursBox.SelectedItem = KindColours.Of(settings.KindColours);
        Choose(FontBox, settings.Font);
        Choose(TextSizeBox, settings.TextSize);
        Choose(ScaleBox, settings.Scale);
        ShowSample();
        _recorder.Load(settings);
        MaxItemsBox.Text = settings.MaxItems.ToString();
        Choose(UnusedBox, settings.UnusedDays);
        AppsBox.Text = string.Join(Environment.NewLine, settings.ExcludedApps);
        PersistBox.IsChecked = settings.KeepAfterRestart;
        AutostartBox.IsChecked = Autostart.Enabled;
        CleanLinksBox.IsChecked = settings.CleanLinks;
        SecretsBox.IsChecked = settings.HideSecrets;
        DeleteCoveredBox.IsChecked = settings.DeleteCovered;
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

    internal void ChangeTheme(AppTheme theme, string color)
    {
        if (_loading) return;
        ThemeChanged?.Invoke(theme, color);
        ShowBackdrops();
    }

    // ---- Choosing other keys, see HotkeyRecorder

    private readonly HotkeyRecorder _recorder;
    internal bool IsRecordingHotkey => _recorder.IsRecording;
    internal void UseHotkey(ModifierKeys modifiers, Key key) => _recorder.Use(modifiers, key);
    internal void EditHotkey(bool editing) => HotkeyEditing?.Invoke(editing);
    internal void UseNewHotkey() => HotkeyChanged?.Invoke();

    private void OnTour(object sender, RoutedEventArgs e) => TourWanted?.Invoke();

    private void OnSave(object sender, RoutedEventArgs e) => Save();

    internal void Save()
    {
        if (!int.TryParse(MaxItemsBox.Text, out int max) || max is < 10 or > 5000)
        {
            ShowError("Enter a number of items between 10 and 5000.");
            return;
        }
        _settings.MaxItems = max;
        if (UnusedBox.SelectedItem is ComboBoxItem { Tag: int days }) _settings.UnusedDays = days;
        _settings.ExcludedApps = Settings.ParseApps(AppsBox.Text);
        _settings.KeepAfterRestart = PersistBox.IsChecked == true;
        _settings.CleanLinks = CleanLinksBox.IsChecked == true;
        _settings.HideSecrets = SecretsBox.IsChecked == true;
        _settings.DeleteCovered = DeleteCoveredBox.IsChecked == true;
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

/// <summary>A line in the list of backgrounds.</summary>
public sealed record BackdropChoice(string Name, string Label, System.Windows.Media.Brush? Sample)
{
    public override string ToString() => Label; // what a screen reader says
}
