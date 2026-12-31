using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rememful.LiveChecks;

/// <summary>Drives the real program from the outside, as a user would.</summary>
internal sealed class AppChecks(string exe, string dir)
{
    private readonly string _data = Path.Combine(dir, "app");
    private Process _app = null!;

    public async Task RunAsync()
    {
        Console.WriteLine("The app: " + exe);
        Directory.CreateDirectory(_data);
        new Settings { TourSeen = true }.Save(_data); // it would be in front of the list
        _app = Start();
        try
        {
            await Task.Delay(2500);
            await RecordAsync();
            await PasteAsync();
            if (Window() == null) await Start().WaitForExitAsync(); // a second start opens the window
            Check.That(await Check.Until(() => Window() != null), "a second start opens the window of the first and ends");
            await Task.Run(CheckSettings);
            await ResizeAsync();
            Check.That(!_app.HasExited, "the app is still running");
        }
        finally { if (!_app.HasExited) _app.Kill(); }
    }

    private Process Start() => Process.Start(exe, ["--data-dir", _data, App.Quiet]);

    private List<ClipItem> History()
    {
        var store = new HistoryStore(_data, persist: true, maxItems: 300);
        store.Load();
        return store.Items.ToList();
    }

    private string Summary() => string.Join(", ", History().Select(i => i.Text ?? i.Kind.ToString()));

    private async Task RecordAsync()
    {
        Clipboard.SetText("one");
        await Task.Delay(400);

        var pixels = BitmapSource.Create(400, 200, 96, 96, PixelFormats.Bgr24, null, new byte[400 * 200 * 3], 1200);
        var screenshot = new DataObject();
        screenshot.SetImage(pixels);
        screenshot.SetData("PNG", new MemoryStream(ClipboardFormats.EncodePng(pixels)));
        Clipboard.SetDataObject(screenshot, copy: true);
        await Task.Delay(700);

        var secret = new DataObject();
        secret.SetText("SECRET");
        secret.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream([1]));
        Clipboard.SetDataObject(secret, copy: true);
        await Task.Delay(400);

        Clipboard.SetText("two");
        await Check.Until(() => Summary().StartsWith("two"));
        Check.Same("two, Image, one", Summary(), "records text and a screenshot, but nothing marked private");
    }

    private async Task PasteAsync()
    {
        var box = new TextBox();
        var target = new Window { Title = "Live check", Width = 300, Height = 120, Content = box, Topmost = true };
        target.Activated += (_, _) => target.Dispatcher.BeginInvoke(() => Keyboard.Focus(box));
        target.Show();
        // Windows only lets a program take the focus after user input. F24 is our own hotkey, so nobody else sees it.
        using (var keys = new MessageWindow())
        {
            keys.HotkeyPressed += () => target.Activate();
            if (keys.SetHotkey(ModifierKeys.None, Key.F24)) await Screen.PressAsync(0x87);
            await Check.Until(() => Screen.ForegroundProcess() == Environment.ProcessId, 1500);
        }

        // Never press keys unless one of our own windows receives them.
        bool focused = Screen.ForegroundProcess() == Environment.ProcessId;
        Check.That(focused, "the test window has the focus");
        if (focused)
        {
            var settings = Settings.Load(_data);
            var hotkey = new List<byte>();
            if (settings.HotkeyModifiers.HasFlag(ModifierKeys.Control)) hotkey.Add(0x11);
            if (settings.HotkeyModifiers.HasFlag(ModifierKeys.Alt)) hotkey.Add(0x12);
            if (settings.HotkeyModifiers.HasFlag(ModifierKeys.Shift)) hotkey.Add(0x10);
            hotkey.Add((byte)KeyInterop.VirtualKeyFromKey(settings.HotkeyKey));
            await Screen.PressAsync([.. hotkey]);
            bool opened = await Check.Until(() => Screen.ForegroundProcess() == _app.Id, 3000);
            Check.That(opened, $"{settings.HotkeyText} opens the list");
            await Task.Delay(300);
            foreach (byte key in new byte[] { 0x28, 0x28, 0x0D }) // Down, Down, Enter
                if (Screen.ForegroundProcess() == _app.Id) await Screen.PressAsync(key);
            await Check.Until(() => box.Text != "", 2000);
            Check.Same("one", box.Text, "the arrow keys and Enter paste the third item into the window the user came from");
            await Check.Until(() => Summary().StartsWith("one"));
            Check.Same("one, two, Image", Summary(), "the pasted item moves to the top and is not recorded twice");

            // Without the hotkey, as from the Start menu: it has to know by itself where the user was.
            box.Clear();
            target.Activate();
            await Check.Until(() => Screen.ForegroundProcess() == Environment.ProcessId, 1500);
            await Start().WaitForExitAsync();
            await Check.Until(() => Screen.ForegroundProcess() == _app.Id, 3000);
            await Task.Delay(300);
            if (Screen.ForegroundProcess() == _app.Id) await Screen.PressAsync(0x0D);
            await Check.Until(() => box.Text != "", 2000);
            Check.Same("one", box.Text, "opened without the hotkey, it pastes into the window used last");
        }
        target.Close();
    }

    // ---- The window, through UI Automation (the interface screen readers use)

    private AutomationElement? Window() => AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(
        new PropertyCondition(AutomationElement.ProcessIdProperty, _app.Id),
        new PropertyCondition(AutomationElement.NameProperty, "Rememful")));

    private AutomationElement? Find(AutomationProperty property, object value)
    {
        for (int i = 0; i < 40; i++)
        {
            if (Window()?.FindFirst(TreeScope.Descendants, new PropertyCondition(property, value)) is { } found) return found;
            Thread.Sleep(50);
        }
        return null;
    }

    private T Pattern<T>(AutomationProperty property, object value, AutomationPattern pattern) where T : BasePattern =>
        (T)(Find(property, value) ?? throw new InvalidOperationException($"'{value}' is not on the screen")).GetCurrentPattern(pattern);

    private void Toggle(string id) => Pattern<TogglePattern>(AutomationElement.AutomationIdProperty, id, TogglePattern.Pattern).Toggle();
    private void Click(string name) => Pattern<InvokePattern>(AutomationElement.NameProperty, name, InvokePattern.Pattern).Invoke();
    private void SetMaxItems(string value) =>
        Pattern<ValuePattern>(AutomationElement.AutomationIdProperty, "MaxItemsBox", ValuePattern.Pattern).SetValue(value);
    private bool ShowsList() => Find(AutomationElement.AutomationIdProperty, "SearchBox") != null;
    private bool ShowsSettings() => Find(AutomationElement.AutomationIdProperty, "DarkSwitch") != null;

    private bool Saved(Func<Settings, bool> condition)
    {
        for (int i = 0; i < 60; i++, Thread.Sleep(50))
            if (condition(Settings.Load(_data))) return true;
        return false;
    }

    private void CheckSettings()
    {
        Toggle("SettingsButton");
        Check.That(ShowsSettings(), "the gear opens the settings");
        Toggle("SettingsButton");
        Check.That(ShowsList(), "the gear goes back to the list");

        Toggle("SettingsButton");
        bool dark = Theme.IsDark(Settings.Load(_data).Theme);
        Toggle("DarkSwitch");
        Check.That(Saved(s => Theme.IsDark(s.Theme) != dark), "dark mode is saved without Save");
        Pattern<SelectionItemPattern>(AutomationElement.NameProperty, "Purple", SelectionItemPattern.Pattern).Select();
        Check.That(Saved(s => s.Color == "#7D2985"), "a colour theme is saved without Save");

        SetMaxItems("200");
        Click("Cancel");
        Check.That(ShowsList() && Settings.Load(_data).MaxItems == 300, "Cancel goes back to the list and changes nothing");
        Toggle("SettingsButton");
        SetMaxItems("5");
        Click("Save");
        Check.That(ShowsSettings() && Settings.Load(_data).MaxItems == 300, "Save refuses an invalid number");
        // A valid Save is not tried: it would also write the real "start with Windows" entry.
        Click("Cancel");
    }

    private async Task ResizeAsync()
    {
        nint window = Window()!.Current.NativeWindowHandle;
        var r = Screen.BoundsOf(window);
        int right = r.X + r.Width - 3, bottom = r.Y + r.Height - 3, midX = r.X + r.Width / 2, midY = r.Y + r.Height / 2;
        int[] parts =
        [
            Screen.HitTest(window, r.X + 2, midY), Screen.HitTest(window, right, midY),
            Screen.HitTest(window, midX, r.Y + 2), Screen.HitTest(window, r.X + 2, r.Y + 2), Screen.HitTest(window, right, r.Y + 2),
            Screen.HitTest(window, midX, bottom), Screen.HitTest(window, r.X + 2, bottom), Screen.HitTest(window, right, bottom),
        ];
        Check.Same("10 11 12 13 14 15 16 17", string.Join(' ', parts), "all four edges and corners can be dragged");

        const int WM_EXITSIZEMOVE = 0x232, WM_CLOSE = 0x10;
        double before = Settings.Load(_data).WindowWidth;
        Screen.Resize(window, r.Width + 150, r.Height - 90);
        Screen.Send(window, WM_EXITSIZEMOVE);
        var resized = Screen.BoundsOf(window);
        Check.That(await Check.Until(() => Settings.Load(_data).WindowWidth > before), "a new size is saved");
        Screen.Send(window, WM_CLOSE);
        await Check.Until(() => Window() == null);
        await Start().WaitForExitAsync();
        await Check.Until(() => Window() != null);
        await Task.Delay(200);
        var reopened = Screen.BoundsOf(window);
        Check.Same((resized.Width, resized.Height), (reopened.Width, reopened.Height), "the window opens at that size again");
    }
}
