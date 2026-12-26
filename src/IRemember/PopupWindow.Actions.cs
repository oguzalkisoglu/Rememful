using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace IRemember;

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
        Add(pastes ? "Paste" : "Copy", "\uE77F", "Enter", () => PasteRequested?.Invoke(item, false, _pasteTarget));
        if (item.Html != null || item.Rtf != null)
            Add(pastes ? "Paste as plain text" : "Copy as plain text", "\uE8D2", "Shift+Enter",
                () => PasteRequested?.Invoke(item, true, _pasteTarget));
        if (pastes) Add("Copy without pasting", "\uE8C8", "", () => PasteRequested?.Invoke(item, false, 0));

        if (item.Link is { } link) Add("Open link", "\uE71B", "", () => OpenLink(link));
        if (item.Kind == ClipKind.Files) Add("Show in folder", "\uE838", "", () => ShowInFolder(item));
        if (item.Kind == ClipKind.Image) Add("Copy text from image", "\uE8E9", "", async () => await CopyTextFromImageAsync(item));

        menu.Items.Add(new Separator());
        Add(item.Pinned ? "Unpin" : "Pin", item.Pinned ? "\uE77A" : "\uE718", "Ctrl+P", () => _store.TogglePin(item));
        Add("Delete", "\uE74D", "Delete", () => Delete(item));

        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            IsEnabled = false,
            Header = new TextBlock { Text = new ClipRow(item).Detail, FontSize = 11 * Zoom, MaxWidth = 320 * Zoom, TextWrapping = TextWrapping.Wrap },
        });
        return menu;

        void Add(string text, string glyph, string keys, Action action)
        {
            var entry = new MenuItem
            {
                Header = text, InputGestureText = keys,
                Icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Icons"), FontSize = 14 * Zoom },
            };
            entry.Click += (_, _) => action();
            menu.Items.Add(entry);
        }
    }

    private void OpenLink(Uri link)
    {
        Hide();
        Browse(link);
    }

    /// <summary>The checks replace this, so they do not open a browser.</summary>
    internal Action<Uri> Browse { get; set; } = link =>
        Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    private void ShowInFolder(ClipItem item)
    {
        var path = item.Files.Find(Path.Exists);
        if (path == null) { ShowToast("That file no longer exists"); return; }
        Hide();
        Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
    }

    internal async Task CopyTextFromImageAsync(ClipItem item)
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
            return;
        }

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
