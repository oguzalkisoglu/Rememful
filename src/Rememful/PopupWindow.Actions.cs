using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Rememful;

/// <summary>What can be done with one item: the right-click menu, delete with undo, and text from images.</summary>
public partial class PopupWindow
{
    private readonly List<RemovedItem> _removed = [];
    private DispatcherTimer? _toastTimer;

    private void OnItemRightClick(object sender, MouseButtonEventArgs e)
    {
        if (((ListBoxItem)sender).DataContext is not ClipRow row) return;
        e.Handled = true;
        List.SelectedItem = row;
        OpenMenu(row.Item, atMouse: true);
    }

    private void OpenMenu(ClipItem item, bool atMouse)
    {
        StopHover();
        var menu = BuildMenu(item);
        menu.PlacementTarget = List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) as UIElement ?? List;
        menu.Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Center;
        menu.IsOpen = true;
    }

    /// <summary>Only offers what makes sense for this item.</summary>
    internal ContextMenu BuildMenu(ClipItem item)
    {
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = 12 * Zoom };
        bool pastes = _pasteTarget != 0;
        Add(pastes ? "Paste" : "Copy", "\uE77F", "Enter", () => PasteRequested?.Invoke([item], false, _pasteTarget));
        if (item.Html != null || item.Rtf != null)
            Add(pastes ? "Paste as plain text" : "Copy as plain text", "\uE8D2", "Shift+Enter",
                () => PasteRequested?.Invoke([item], true, _pasteTarget));
        var forms = TextForm.For(item).ToList();
        if (forms.Count > 0)
        {
            var more = Add(pastes ? "Paste as" : "Copy as", "\uE8E9", "", null);
            foreach (var form in forms)
            {
                var entry = new MenuItem { Header = form.Name };
                entry.Click += (_, _) => PasteText(item, form.Apply(item.Text!), _pasteTarget);
                more.Items.Add(entry);
            }
        }
        if (CanEdit(item)) Add("Edit…", "\uE70F", "Ctrl+E",
            () => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => StartEditing(item))); // once the menu has given the focus back
        if (pastes) Add("Copy without pasting", "\uE8C8", "", () => PasteRequested?.Invoke([item], false, 0));

        if (item.Link is { } link) Add("Open link", "\uE71B", "", () => OpenLink(link));
        if (item.Link is { AbsoluteUri.Length: <= QrCard.MaxLength }) Add("Show QR code", "\uED14", "",
            () => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ShowQrCode(item))); // once the menu is gone
        if (item.Kind == ClipKind.Image || item.Kind == ClipKind.Files && !OnlyShown(item)) Add("Open", "\uE8A7", "Ctrl+O", () => OpenItem(item));
        if (CanKeep(item, _settings.HideSecrets)) Add("Keep on screen", "\uE70B", "Ctrl+K", () => _ = KeepOnScreenAsync(item));
        if (item.Kind == ClipKind.Files) Add("Show in folder", "\uE838", "", () => ShowInFolder(item));
        if (item.Kind == ClipKind.Image)
        {
            if (pastes) Add("Paste text from image", "\uE8D2", "", async () => await PasteTextFromImageAsync(item));
            Add("Copy text from image", "\uE8E9", "", async () => await CopyTextFromImageAsync(item));
        }

        menu.Items.Add(new Separator());
        Add(item.Pinned ? "Unpin" : "Pin", item.Pinned ? "\uE77A" : "\uE718", "Ctrl+P", () => _store.TogglePin(item));
        Add(item.Name == null ? "Name…" : "Rename…", "\uE8AC", "Ctrl+N",
            () => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => StartNaming(item))); // once the menu has given the focus back
        if (item.Kind == ClipKind.Text)
        {
            bool covered = item.IsCovered(_settings.HideSecrets);
            Add(covered ? "Show content" : "Hide content", covered ? "\uE7B3" : "\uED1A", "Ctrl+H", () => ToggleHidden(item));
        }
        if (item.CanCombine) Add(_picked.Contains(item) ? "Unpick" : "Pick several", "\uE762", "Ctrl+Click", () => TogglePick(item));
        Add("Delete", "\uE74D", "Delete", () => Delete(item));

        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            IsEnabled = false,
            Header = new TextBlock { Text = new ClipRow(item, hideSecrets: _settings.HideSecrets).Detail, FontSize = 11 * Zoom, MaxWidth = 320 * Zoom, TextWrapping = TextWrapping.Wrap },
        });
        return menu;

        MenuItem Add(string text, string glyph, string keys, Action? action)
        {
            var entry = new MenuItem
            {
                Header = text, InputGestureText = keys,
                Icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Icons"), FontSize = 14 * Zoom },
            };
            if (action != null) entry.Click += (_, _) => action();
            menu.Items.Add(entry);
            return entry;
        }
    }

    internal void ToggleHidden(ClipItem item)
    {
        if (item.Kind != ClipKind.Text) return;
        bool hide = !item.IsCovered(_settings.HideSecrets);
        _store.SetHidden(item, hide, _settings.HideSecrets);
        ShowToast(!hide ? "Shown in the list again" : item.Name == null ? "Hidden, but still pasted in full. Give it a name to find it" : "Hidden, but still pasted in full");
    }

    // ---- Several items pasted together, in the order they were picked. Searching and filtering keep them.

    private readonly List<ClipItem> _picked = [];

    internal void TogglePick(ClipItem item)
    {
        if (!item.CanCombine) { ShowToast("Images can only be pasted one at a time"); return; }
        if (!_picked.Remove(item)) _picked.Add(item);
        ShowPicks(List.Items.OfType<ClipRow>());
    }

    private void ClearPicks()
    {
        _picked.Clear();
        ShowPicks(List.Items.OfType<ClipRow>());
    }

    private void ShowPicks(IEnumerable<ClipRow> rows)
    {
        foreach (var row in rows) row.PickNumber = _picked.IndexOf(row.Item) + 1;
        PickText.Text = _picked.Count == 1 ? "1 item picked" : $"{_picked.Count} items picked";
        ShowBars();
    }

    internal void PastePicked()
    {
        if (_picked.Count > 0) PasteRequested?.Invoke([.. _picked], Keyboard.Modifiers == ModifierKeys.Shift, _pasteTarget);
    }

    private void OnPickPaste(object sender, RoutedEventArgs e) => PastePicked();
    private void OnPickClear(object sender, RoutedEventArgs e) => ClearPicks();

    /// <summary>Only one of the bars below the list at a time.</summary>
    private void ShowBars()
    {
        var bar = _clearing ? ClearBar : _naming != null ? NameBar : _picked.Count > 0 ? PickBar
            : Look.Of(_settings.Look).ShowsKeys ? KeysBar : null;
        Border[] bars = [ClearBar, NameBar, PickBar, KeysBar];
        if (bars.SingleOrDefault(b => b.Visibility == Visibility.Visible) == bar) return;
        foreach (var each in bars) each.Visibility = each == bar ? Visibility.Visible : Visibility.Collapsed;
        FitHeightSoon();
    }

    // ---- Clear all. It asks first, because it cannot be undone.

    private bool _clearing;

    internal void AskToClear()
    {
        EndNaming();
        int pinned = _store.Items.Count(i => i.Pinned), others = _store.Items.Count - pinned;
        if (others == 0) { ShowToast(pinned == 0 ? "Nothing to clear" : "Only pinned items are left"); return; }
        ClearText.Text = (others == 1 ? "Delete 1 item?" : $"Delete all {others} items?") + (pinned > 0 ? $" {pinned} pinned will stay." : "");
        _clearing = true;
        ShowBars();
    }

    internal void ClearAll()
    {
        if (!_clearing) return;
        EndClearing();
        EndUndo(); // an item deleted just before must not come back either
        _store.ClearUnpinned();
        DraggedImages.CleanUp(TimeSpan.Zero);
        ShowToast("History cleared");
    }

    private void EndClearing()
    {
        if (!_clearing) return;
        _clearing = false;
        ShowBars();
    }

    private void OnClearClick(object sender, RoutedEventArgs e) { if (_clearing) EndClearing(); else AskToClear(); }
    private void OnClearConfirmed(object sender, RoutedEventArgs e) => ClearAll();
    private void OnClearCancelled(object sender, RoutedEventArgs e) => EndClearing();

    // ---- Naming an item

    private ClipItem? _naming;

    internal void StartNaming(ClipItem item)
    {
        StopHover();
        StopScrolling();
        EndClearing();
        _naming = item;
        List.IsHitTestVisible = false; // the highlight stays on the item that gets the name
        NameBox.Text = item.Name ?? "";
        ShowBars();
        UpdateLayout();
        List.ScrollIntoView(List.SelectedItem); // the bar may cover it
        NameBox.Focus();
        NameBox.SelectAll();
    }

    internal void SaveName()
    {
        if (_naming is not { } item) return;
        string name = NameBox.Text.Trim();
        bool had = item.Name != null;
        if (!_store.SetName(item, name)) { ShowToast($"Another item is already called “{name}”"); return; }
        EndNaming();
        if (name.Length > 0) ShowToast($"Type “{name}” to find it first");
        else if (had) ShowToast("Name removed");
    }

    private void EndNaming()
    {
        if (_naming == null) return;
        _naming = null;
        List.IsHitTestVisible = true;
        ShowBars();
        SearchBox.Focus();
    }

    private void OnNameSave(object sender, RoutedEventArgs e) => SaveName();

    private void OpenLink(Uri link)
    {
        Hide();
        Browse(_settings.CleanLinks ? new Uri(Tracking.Remove(link.OriginalString, link.Host)) : link);
    }

    internal QrCard Qr { get; }

    internal void ShowQrCode(ClipItem item)
    {
        if (!IsVisible || ToUse([item]).Link is not { } link) return;
        StopHover();
        Qr.Show(link.AbsoluteUri, FontFamily, Zoom);
    }

    /// <summary>What is pasted or dragged for these items: several become one, and links lose their tracking.</summary>
    internal ClipItem ToUse(IReadOnlyList<ClipItem> items)
    {
        if (_settings.CleanLinks) items = [.. items.Select(i => i.WithoutTracking())];
        return items.Count == 1 ? items[0] : ClipItem.Combine(items);
    }

    /// <summary>The checks replace this, so they do not open a browser.</summary>
    internal Action<Uri> Browse { get; set; } = link =>
        Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    // ---- Keeping an item on the screen, see ScreenCards

    internal ScreenCards Cards { get; } = new();

    /// <summary>What is covered in the list must not end up in plain sight. The user can show its content first.</summary>
    internal static bool CanKeep(ClipItem item, bool hideSecrets) => item.Kind == ClipKind.Image || item.Kind == ClipKind.Text && !item.IsCovered(hideSecrets);

    internal async Task KeepOnScreenAsync(ClipItem item)
    {
        if (!CanKeep(item, _settings.HideSecrets))
        {
            ShowToast(item.Kind == ClipKind.Files ? "Only texts and images can stay on the screen" : "Show its content first (Ctrl+H)");
            return;
        }
        var png = item.Kind == ClipKind.Image ? _store.LoadImage(item) : null;
        bool kept = (png != null || item.Kind == ClipKind.Text)
            && await Cards.KeepAsync(item, png, FontFamily, _settings.TextSize * Zoom, new WindowInteropHelper(this).Handle);
        if (kept) Hide();
        else ShowToast("That image could not be read");
    }

    // ---- Opening an item: an image or a file in its own program, a link in the browser, a text in the editor here.

    /// <summary>These would run instead of being shown. One careless click must not start a program.</summary>
    private static readonly HashSet<string> Runnable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".msi", ".msix", ".appx", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".hta", ".lnk", ".url", ".reg", ".cpl", ".msc", ".jar", ".py", ".pyw", ".application", ".appref-ms", ".dll",
    };

    private static bool OnlyShown(ClipItem item) =>
        item.Files.Count > 1 || !item.IsFolder && item.Files.Any(f => Runnable.Contains(Path.GetExtension(f)));

    internal static string OpenLabel(ClipItem item) => item.Kind switch
    {
        ClipKind.Image => "Open image",
        ClipKind.Files => OnlyShown(item) ? "Show in folder" : item.IsFolder ? "Open folder" : "Open file",
        _ => item.Link != null ? "Open link" : "Open text",
    };

    /// <summary>Opens a file or folder with the program Windows has for it. The checks replace it.</summary>
    internal Action<string> Launch { get; set; } = path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    internal void OpenItem(ClipItem item)
    {
        if (item.Link is { } link) { OpenLink(link); return; }
        if (item.Kind == ClipKind.Text)
        {
            if (CanEdit(item)) StartEditing(item);
            else ShowToast("This text is too long to open here");
            return;
        }
        string? path;
        if (item.Kind == ClipKind.Files)
        {
            if (OnlyShown(item)) { ShowInFolder(item); return; }
            path = item.Files.Find(Path.Exists);
            if (path == null) { ShowToast("That file no longer exists"); return; }
        }
        else
        {
            // Other programs need a normal file.
            try { path = _store.LoadImage(item) is { } png ? DraggedImages.Save(png, DateTime.Now) : null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { path = null; }
            if (path == null) { ShowToast("That image could not be read"); return; }
        }
        try { Launch(path); }
        catch (System.ComponentModel.Win32Exception) { ShowToast("Windows has no program to open it"); return; }
        Hide(); // not earlier: the other window may only come to the front while this one is there
    }

    private void ShowInFolder(ClipItem item)
    {
        var path = item.Files.Find(Path.Exists);
        if (path == null) { ShowToast("That file no longer exists"); return; }
        Hide();
        Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
    }

    /// <summary>Pastes a text made from this item. The list keeps only the item itself, which counts as used.</summary>
    private void PasteText(ClipItem item, string text, nint target)
    {
        _store.Touch(item);
        PasteRequested?.Invoke([ClipItem.FromText(text)], true, target);
    }

    internal async Task PasteTextFromImageAsync(ClipItem item)
    {
        nint target = _pasteTarget;
        var text = await ReadTextAsync(item);
        // Reading takes a moment. If the user has left by then, nothing may be pasted into what they are doing now.
        if (text != null && IsVisible && _pasteTarget == target) PasteText(item, text, target);
    }

    /// <summary>The text in an image; null when there is none, which the user is then told.</summary>
    private async Task<string?> ReadTextAsync(ClipItem item)
    {
        ShowToast("Reading the text…");
        string? text;
        try { text = _store.LoadImage(item) is { } png ? await TextRecognizer.ReadAsync(png) : ""; }
        catch (Exception e) when (e is COMException or ArgumentException) { text = ""; }
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowToast(text == null
                ? "Windows has no text recognition for your language. Add one under Time & language in Windows Settings."
                : "No text found in this image");
            return null;
        }
        return text;
    }

    internal async Task CopyTextFromImageAsync(ClipItem item)
    {
        if (await ReadTextAsync(item) is not { } text) return;
        var result = ClipItem.FromText(text);
        result.SourceApp = "Text from image";
        result = _store.Add(result);
        try { Clipboard.SetDataObject(ClipboardFormats.Write(result, null, plainText: true)!, copy: true); }
        catch (ExternalException) { ShowToast("The text is in the list, but another program is blocking the clipboard"); return; }

        SearchBox.Clear();
        ((RadioButton)Filters.Children[0]).IsChecked = true;
        Select(List.Items.OfType<ClipRow>().ToList().FindIndex(r => r.Item == result));
        ShowToast("Text copied");
    }

    internal void Delete(ClipItem item)
    {
        if (_store.Remove(item) is not { } removed) return;
        _removed.Add(removed);
        ShowToast(_removed.Count == 1 ? "Item deleted" : $"{_removed.Count} items deleted", undo: true);
    }

    /// <summary>Brings back everything the message on screen is about.</summary>
    internal void Undo()
    {
        for (int i = _removed.Count - 1; i >= 0; i--) _store.Restore(_removed[i]);
        EndUndo();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => Undo();

    private void EndUndo()
    {
        _toastTimer?.Stop();
        _removed.Clear();
        Toast.Visibility = Visibility.Collapsed;
    }

    private void ShowToast(string message, bool undo = false)
    {
        if (!undo) _removed.Clear();
        ToastText.Text = message;
        UndoButton.Visibility = undo ? Visibility.Visible : Visibility.Collapsed;
        if (Toast.Visibility != Visibility.Visible && SystemParameters.ClientAreaAnimation)
        {
            var time = TimeSpan.FromMilliseconds(180);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time));
            ToastSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, time) { EasingFunction = ease });
        }
        Toast.Visibility = Visibility.Visible;

        if (_toastTimer == null)
        {
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _toastTimer.Tick += (_, _) => EndUndo();
        }
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}
