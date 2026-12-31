using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rememful;

/// <summary>Four short steps for somebody who has just installed the app, shown inside the main window.</summary>
public partial class TourPage : UserControl
{
    /// <summary>How high the window is meanwhile.</summary>
    public const double WindowHeight = 500;

    private static readonly (string Heading, string Explanation)[] Steps =
    [
        ("Welcome to Rememful", "Everything you copy is remembered. Press these keys in any program to open the list. Try it now!"),
        ("Find anything", "Just type. Words inside your screenshots are found too, and everything stays on your PC."),
        ("Click to paste, right-click for more", "A click pastes into the program you came from. A right-click can change a text, read an image, show a link as a QR code and more."),
        ("Make it yours", "This is how your list will look. You can change it at any time in the settings."),
    ];

    private Settings _settings = new();
    private SettingsPage? _page;
    private bool _loading;

    internal HotkeyRecorder? Recorder { get; private set; }
    internal int Step { get; private set; }

    public event Action<AppLook>? LookChanged;
    /// <summary>Finished or skipped.</summary>
    public event Action? Done;

    public TourPage()
    {
        InitializeComponent();
        foreach (var _ in Steps) Dots.Children.Add(new Ellipse { Width = 7, Height = 7, Margin = new(4, 0, 4, 0) });
        foreach (var look in Enum.GetValues<AppLook>())
        {
            var choice = new RadioButton { Content = Look.Of(look).Name, ToolTip = Look.Of(look).Description, Tag = look, GroupName = "TourLook", Style = (Style)Resources["Choice"] };
            choice.Checked += (_, _) => { if (!_loading) LookChanged?.Invoke(look); };
            Looks.Children.Add(choice);
        }
        LightChoice.Checked += (_, _) => ChangeTheme(AppTheme.Light, _settings.Color);
        DarkChoice.Checked += (_, _) => ChangeTheme(AppTheme.Dark, _settings.Color);
    }

    /// <summary>The settings page passes the keys and the colours on to the app; the list says how its rows look.</summary>
    internal void Attach(Settings settings, SettingsPage page, ListBox list)
    {
        (_settings, _page) = (settings, page);
        Recorder = new HotkeyRecorder(KeysButton, KeysHint, page, explains: true);
        (Sample.ItemTemplate, Sample.ItemContainerStyle) = (list.ItemTemplate, list.ItemContainerStyle);
        foreach (var (name, color) in Palette.Ready)
        {
            var choice = page.NewReadyColour(name, color);
            (choice.GroupName, choice.Margin) = ("TourColour", new(2, 0, 2, 0));
            choice.Checked += (_, _) => ChangeTheme(_settings.Theme, color);
            Colours.Children.Add(choice);
        }
    }

    internal void Start()
    {
        _loading = true;
        Recorder?.Load(_settings);
        bool dark = Theme.IsDark(_settings.Theme);
        (LightChoice.IsChecked, DarkChoice.IsChecked) = (!dark, dark);
        foreach (RadioButton choice in Looks.Children) choice.IsChecked = (AppLook)choice.Tag == _settings.Look;
        var picked = Palette.Of(_settings.Color).Picked;
        foreach (RadioButton choice in Colours.Children) choice.IsChecked = ((SolidColorBrush)choice.Background).Color == picked;
        _loading = false;
        GoTo(0);
    }

    internal void GoTo(int step)
    {
        Step = step;
        (Heading.Text, Explanation.Text) = Steps[step];
        for (int i = 0; i < Pictures.Children.Count; i++) Pictures.Children[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
        bool last = step == Steps.Length - 1;
        Choices.Visibility = last ? Visibility.Visible : Visibility.Collapsed;
        SkipButton.Visibility = last ? Visibility.Hidden : Visibility.Visible;
        BackButton.Visibility = step > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = last ? "Start" : "Next";
        for (int i = 0; i < Dots.Children.Count; i++)
            ((Ellipse)Dots.Children[i]).SetResourceReference(Shape.FillProperty, i == step ? "AccentTextFillColorPrimaryBrush" : "ControlStrongStrokeColorDefaultBrush");
        ShowSample();
        NextButton.Focus();
    }

    /// <summary>The user pressed the keys that open the list, as the first step asks for.</summary>
    internal void KeysPressed() { if (Step == 0) GoTo(1); }

    /// <summary>Again after each change of the look or the colours.</summary>
    internal void ShowSample()
    {
        if (Step != Steps.Length - 1) { Sample.ItemsSource = null; return; }
        ClipItem[] items = [ClipItem.FromText("Meet at the station at 18:30"), ClipItem.FromText("https://en.wikipedia.org/wiki/Elephant"), ClipItem.FromFiles([@"C:\Travel plan.pdf"])];
        var look = Look.Of(_settings.Look);
        Sample.ItemsSource = items.Select(i => new ClipRow(i, stressName: look.StressesNames)).ToList();
        Sample.SelectedIndex = 0;
        Sample.UpdateLayout();
        if (Sample.ItemContainerGenerator.ContainerFromIndex(0) is not ListBoxItem first) return;
        SampleGlow.Margin = new(10 + look.HighlightInset, 0, 10, 0);
        SampleGlow.Height = Math.Max(0, first.ActualHeight - 2);
    }

    private void ChangeTheme(AppTheme theme, string color) { if (!_loading) _page?.ChangeTheme(theme, color); }

    private void OnNext(object sender, RoutedEventArgs e) { if (Step == Steps.Length - 1) Done?.Invoke(); else GoTo(Step + 1); }
    private void OnBack(object sender, RoutedEventArgs e) => GoTo(Step - 1);
    private void OnSkip(object sender, RoutedEventArgs e) => Done?.Invoke();
}
