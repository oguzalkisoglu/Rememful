using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Velopack.Locators;
using Forms = System.Windows.Forms;

namespace Rememful;

public partial class App : Application
{
    /// <summary>An argument: start without showing the list, as when Windows starts.</summary>
    public const string Quiet = "--quiet";
    private const int MostErrors = 20;
    private bool _started;
    private int _errors;
    private const string InstanceName = @"Local\Rememful.Show";
    private string _dataDir = "";
    private Settings _settings = new();
    private HistoryStore _store = null!;
    private MessageWindow _messages = null!;
    private LastWindow _lastWindow = null!;
    private PopupWindow _popup = null!;
    private Forms.NotifyIcon _tray = null!;
    private Forms.ToolStripMenuItem _pauseItem = null!;
    private EventWaitHandle? _showSignal;
    private DispatcherTimer _saveTimer = null!;
    private int _captureGeneration;
    private bool _saveFailureShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, error) =>
        {
            if (!_started || ++_errors > MostErrors) return; // Program says so and stops
            ErrorLog.Write("running", error.Exception);
            error.Handled = true; // one thing did not work; the history goes on
        };

        // A second launch just asks the running copy to open its window.
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out bool first);
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(() => _popup?.Open(_lastWindow.Get())), null, Timeout.Infinite, false);

        int dirArg = Array.IndexOf(e.Args, "--data-dir");
        _dataDir = dirArg >= 0 && dirArg + 1 < e.Args.Length
            ? Path.GetFullPath(e.Args[dirArg + 1])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rememful");

        ErrorLog.Folder = _dataDir;
        _settings = Settings.Load(_dataDir);
        bool isNewVersion = _settings.NoteVersion(SettingsPage.AppVersion, DateOnly.FromDateTime(DateTime.Now));
        if (!StoreVersion.IsRunning && VelopackLocator.Current.CurrentlyInstalledVersion != null && Autostart.Enabled)
            Autostart.Enabled = true; // point the entry at the installed program, not at an older copy
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;
        _store = new HistoryStore(_dataDir, _settings.KeepAfterRestart, _settings.MaxItems);
        CreateTray();
        if (isNewVersion) SaveSettings(); // not earlier: a failure is shown by the tray icon
        if (!_store.Load())
            Notify("The saved history could not be read, so a new one was started. The old file was kept as history.dat.bad.");

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += (_, _) => SaveHistory();
        _store.Changed += () => { _saveTimer.Stop(); _saveTimer.Start(); };
        // Not restarted each time: the first run may read images for minutes, and that work should be kept.
        _store.ImageTextRead += _ => { if (!_saveTimer.IsEnabled) _saveTimer.Start(); };

        var oldItemsTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        oldItemsTimer.Tick += (_, _) => { if (!_popup.IsVisible) DeleteOldItems(); }; // nothing disappears before the user's eyes
        oldItemsTimer.Start();
        DeleteOldItems();

        DraggedImages.CleanUp(DraggedImages.Lifetime);
        _popup = new PopupWindow(_store, _settings);
        _lastWindow = new LastWindow();
        _popup.PasteRequested += async (items, plain, target) => await PasteAsync(items, plain, target);

        _popup.PauseToggled += TogglePause;
        _popup.SizeChosen += SaveSettings;
        _popup.LookChosen += SaveSettings;
        _popup.SettingsPage.ThemeChanged += ChangeTheme;
        _popup.SettingsPage.Saved += OnSettingsSaved;
        _popup.SettingsPage.TryHotkey = TryHotkey;
        _popup.SettingsPage.HotkeyChanged += () =>
        {
            SaveSettings();
            UpdateTray();
        };
        _popup.SettingsPage.HotkeyEditing += editing =>
        {
            if (editing) _messages.ClearHotkey(); // so the current hotkey can be pressed again
            else _messages.SetHotkey(_settings.HotkeyModifiers, _settings.HotkeyKey);
        };

        _messages = new MessageWindow();
        _messages.ClipboardChanged += async () =>
        {
            // Other programs can put anything on the clipboard. One bad item must not end the app.
            try { await CaptureAsync(); }
            catch (Exception ex) { Notify($"The last copied item could not be recorded: {ex.Message}"); }
        };
        _messages.HotkeyPressed += time =>
        {
            if (_popup.TourOpen && _popup.IsActive) _popup.Tour.KeysPressed();
            else if (_popup.IsVisible && _popup.IsActive)
            {
                if (!_popup.MoveDownWhileHeld(time)) _popup.Hide();
            }
            else
            {
                _popup.Hold.Begin(_settings.HotkeyModifiers, _settings.HotkeyKey);
                _popup.Open(_lastWindow.Get());
                if (!_popup.CanChoose) _popup.Hold.Cancel(); // the settings were still open
            }
        };
        RegisterStartupHotkey();
        if (_settings.TourSeen == false) _popup.OpenTour(); // not earlier: it shows the keys
        else if (OpensAtStart(e.Args, Program.IsAfterUpdate, StoreVersion.WasStartedByWindows)) _popup.Open(_lastWindow.Get());

        var imageText = new ImageTextReader(_store, TextRecognizer.Language, TextRecognizer.ReadWordsAsync);
        _store.Changed += () => _ = imageText.RunAsync();
        _ = imageText.RunAsync(); // images from before this existed

        if (dirArg < 0 && !StoreVersion.IsRunning) _ = Updater.RunAsync(() => _settings.UpdateAutomatically, () => _popup.IsVisible || _popup.Cards.Open.Count > 0 || _popup.ImageEditor != null || _popup.Selection != null, Shutdown);
        _started = true;
    }

    /// <summary>Whoever starts it wants to see something. Only what starts by itself stays out of the way.</summary>
    internal static bool OpensAtStart(string[] args, bool afterUpdate, bool byWindows) => !afterUpdate && !byWindows && !args.Contains(Quiet);

    private void RegisterStartupHotkey()
    {
        if (_messages.SetHotkey(_settings.HotkeyModifiers, _settings.HotkeyKey)) return;
        string taken = _settings.HotkeyText;
        // Only replace the default; a hotkey the user chose is theirs to change.
        if (_settings.HasDefaultHotkey)
        {
            foreach (var (modifiers, key) in Settings.FallbackHotkeys)
            {
                if (!_messages.SetHotkey(modifiers, key)) continue;
                (_settings.HotkeyModifiers, _settings.HotkeyKey) = (modifiers, key);
                SaveSettings();
                UpdateTray();
                Notify($"{taken} is already used by another program, so the hotkey is {_settings.HotkeyText}. You can change it in Settings.");
                return;
            }
        }
        Notify($"{taken} is already used by another program. Choose another hotkey in Settings.");
    }

    private async Task CaptureAsync()
    {
        int generation = ++_captureGeneration;
        var sources = Native.ClipboardSourceApps();
        // Other programs may hold the clipboard open for a moment, so try a few times. Wait before the
        // first try too: reading at once can lock out a program that is still finishing its copy.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            await Task.Delay(Math.Max(80, 40 * attempt));
            if (generation != _captureGeneration || _settings.Paused) return;

            uint sequence = Native.GetClipboardSequenceNumber();
            if (sources.Concat(Native.ClipboardSourceApps()).Any(_settings.IsExcluded)) return;

            Capture? capture;
            try
            {
                var data = Clipboard.GetDataObject();
                if (data == null || data.GetDataPresent(ClipboardFormats.OwnMarker, false)
                    || ClipboardFormats.IsPrivate(data)) return;
                capture = ClipboardFormats.Read(data);
            }
            catch (Exception e) when (e is ExternalException or OutOfMemoryException) { continue; }

            // If the clipboard changed while reading, the privacy checks may not match the content.
            if (sequence != Native.GetClipboardSequenceNumber()) continue;
            if (capture == null || generation != _captureGeneration) return;

            var (item, png) = await Task.Run(capture.Encode);
            item.SourceApp = sources.FirstOrDefault();
            try { _store.Add(item, png); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { NotifySaveFailure(e); }
            return;
        }
    }

    private async Task PasteAsync(IReadOnlyList<ClipItem> items, bool plainText, nint target)
    {
        var item = _popup.ToUse(items);
        var data = ClipboardFormats.Write(item, item.Kind == ClipKind.Image ? _store.LoadImage(item) : null, plainText);
        if (data == null)
        {
            _popup.Hide();
            Notify(item.Kind == ClipKind.Files ? "Those files no longer exist." : "That image could not be read.");
            return;
        }

        try { Clipboard.SetDataObject(data, copy: true); } // retries internally
        catch (ExternalException)
        {
            _popup.Hide();
            Notify("Another program is blocking the clipboard. Please try again.");
            return;
        }
        _store.Touch(items);

        // Switch back while this app is still in front; Windows only allows it then.
        if (target != 0) Native.SetForegroundWindow(target);
        _popup.Hide();
        if (target == 0) return;

        var wait = PasteDelay.Of(target);
        // In front, and ready for keys: some programs give the focus to their text field only a moment later.
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(20);
            if (Native.GetForegroundWindow() != target || (i < 20 && !Native.HasKeyboardFocus())) continue;
            await Task.Delay(wait);
            if (Native.GetForegroundWindow() != target) continue;
            if (Native.SendPaste()) return;
            break;
        }
        // The window is gone or another one took over. Never paste into the wrong window;
        // the item is on the clipboard, so Ctrl+V still works.
        ErrorLog.Write($"pasting into {Native.ClassOf(target)}, but {Native.ClassOf(Native.GetForegroundWindow())} was in front", new InvalidOperationException("Not pasted"));
        Notify("Copied, but that window did not take it. Press Ctrl+V there.");
    }

    private void CreateTray()
    {
        _pauseItem = new Forms.ToolStripMenuItem("Pause recording", null, (_, _) => TogglePause());
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open history", null, (_, _) => _popup.Open(_lastWindow.Get()));
        menu.Items.Add(_pauseItem);
        menu.Items.Add("Clear all…", null, (_, _) => ConfirmClear());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());

        _tray = new Forms.NotifyIcon
        {
            Icon = TrayIcon.Load(() => GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu, Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _popup.Open(_lastWindow.Get()); };
        UpdateTray();
    }

    private void ChangeTheme(AppTheme theme, string color)
    {
        (_settings.Theme, _settings.Color) = (theme, color);
        ApplyTheme();
        SaveSettings();
    }

    private void ApplyTheme() => Theme.Apply(this, _settings.Theme, _settings.Color);

    // Windows switched between light and dark, or high contrast was turned on or off.
    private void OnWindowsPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(ApplyTheme);

    private void UpdateTray()
    {
        _pauseItem.Checked = _settings.Paused;
        _tray.Text = _settings.Paused ? "Rememful (paused)" : $"Rememful ({_settings.HotkeyText})";
    }

    private void TogglePause()
    {
        _settings.Paused = !_settings.Paused;
        SaveSettings();
        UpdateTray();
    }

    private void DeleteOldItems()
    {
        if (_settings.UnusedDays > 0) _store.DeleteUnused(DateTime.UtcNow.AddDays(-_settings.UnusedDays));
        if (_settings.DeleteCovered) _store.DeleteCovered(DateTime.UtcNow - Settings.CoveredLifetime, _settings.HideSecrets);
    }

    private void ConfirmClear()
    {
        if (MessageBox.Show("Delete everything except pinned items?", "Rememful",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        _store.ClearUnpinned();
        SaveHistory();
    }

    private void OpenSettings()
    {
        _popup.Open(_lastWindow.Get()); // the user may go on to the list from there
        _popup.ShowSettings(true);
    }

    private void OnSettingsSaved()
    {
        SaveSettings();
        UpdateTray();
        try
        {
            _store.SetMaxItems(_settings.MaxItems);
            _store.SetPersist(_settings.KeepAfterRestart);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { NotifySaveFailure(e); }
    }

    private bool TryHotkey(System.Windows.Input.ModifierKeys modifiers, System.Windows.Input.Key key)
    {
        if (_messages.SetHotkey(modifiers, key)) return true;
        _messages.SetHotkey(_settings.HotkeyModifiers, _settings.HotkeyKey);
        return false;
    }

    private void SaveSettings()
    {
        try { _settings.Save(_dataDir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { NotifySaveFailure(e); }
    }

    private void SaveHistory()
    {
        _saveTimer.Stop();
        try
        {
            _store.Save();
            _saveFailureShown = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { NotifySaveFailure(e); }
    }

    private void NotifySaveFailure(Exception e)
    {
        if (_saveFailureShown) return;
        _saveFailureShown = true;
        Notify($"Could not save to {_dataDir}: {e.Message}");
    }

    private void Notify(string message) => _tray.ShowBalloonTip(5000, "Rememful", message, Forms.ToolTipIcon.Info);

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (_saveTimer != null) SaveHistory();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_messages != null)
        {
            SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
            _messages.Dispose();
            _lastWindow.Dispose();
            SaveHistory();
            _tray.Dispose();
        }
        base.OnExit(e);
    }
}
