using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Rememful;

/// <summary>Makes a button that shows the hotkey and changes it: click, press other keys, done. They work as soon as they are let go.</summary>
public sealed class HotkeyRecorder
{
    private const string ClickHint = "Click the button to change them";
    private readonly Button _button;
    private readonly TextBlock _hint;
    private readonly SettingsPage _page;
    private readonly bool _explains;
    private Settings _settings = new();
    private (ModifierKeys Modifiers, Key Key)? _pressed;

    /// <summary>The page knows how to try keys, and tells the app about new ones. With room for it, the hint explains how to hold them.</summary>
    public HotkeyRecorder(Button button, TextBlock hint, SettingsPage page, bool explains = false)
    {
        (_button, _hint, _page, _explains) = (button, hint, page, explains);
        button.Click += OnClick;
        button.PreviewKeyDown += OnKeyDown;
        button.PreviewKeyUp += OnKeyUp;
        button.LostKeyboardFocus += (_, _) => { if (IsRecording) { Stop(""); ShowUsualHint(); } };
    }

    public bool IsRecording { get; private set; }

    private void ShowUsualHint()
    {
        _hint.Text = _explains ? HintFor(_settings) : ClickHint;
        _button.ToolTip = _settings.HotkeyModifiers == ModifierKeys.None ? null : HintFor(_settings);
    }

    internal static string HintFor(Settings settings)
    {
        if (settings.HotkeyModifiers == ModifierKeys.None) return ClickHint;
        string held = Settings.DescribeHotkey(settings.HotkeyModifiers, Key.None), key = Settings.DescribeHotkey(ModifierKeys.None, settings.HotkeyKey);
        return $"Hold {held} and press {key} again to move down, or Tab for the next category. Let go to paste. {ClickHint}.";
    }

    public void Load(Settings settings)
    {
        _settings = settings;
        _button.Content = settings.HotkeyText;
        ShowUsualHint();
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        IsRecording = true;
        _pressed = null;
        _page.EditHotkey(true); // or pressing the current keys would close the window
        _button.Content = "Press the keys…";
        _hint.Text = "For example Alt+A or Ctrl+Shift+Space. Esc cancels.";
        _button.Focus();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsRecording) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;
        if (key == Key.Escape && modifiers == ModifierKeys.None) { Stop(""); ShowUsualHint(); return; }
        bool onlyModifier = key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed;
        _pressed = onlyModifier ? null : (modifiers, key);
        _button.Content = onlyModifier
            ? (modifiers == ModifierKeys.None ? "Press the keys…" : Settings.DescribeHotkey(modifiers, Key.None) + "+…")
            : Settings.DescribeHotkey(modifiers, key);
    }

    // Not earlier: the keys would fire at once while they are still held down.
    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (!IsRecording) return;
        e.Handled = true;
        if (_pressed is var (modifiers, key)) Use(modifiers, key);
        else if (Keyboard.Modifiers == ModifierKeys.None) _button.Content = "Press the keys…";
    }

    internal void Use(ModifierKeys modifiers, Key key)
    {
        string text = Settings.DescribeHotkey(modifiers, key);
        string? problem = Settings.HotkeyProblem(modifiers, key)
            ?? (_page.TryHotkey(modifiers, key) ? null : $"{text} is already used by Windows or another program.");
        if (problem != null)
        {
            Stop($"{problem} Still {_settings.HotkeyText}.");
            return;
        }
        (_settings.HotkeyModifiers, _settings.HotkeyKey) = (modifiers, key);
        _page.UseNewHotkey();
        ShowUsualHint(); // for the tooltip
        Stop($"Done. {text} opens the list from now on.");
    }

    private void Stop(string hint)
    {
        IsRecording = false;
        _pressed = null;
        _button.Content = _settings.HotkeyText;
        _hint.Text = hint;
        _page.EditHotkey(false);
    }
}
