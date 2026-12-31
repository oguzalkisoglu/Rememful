using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Rememful;

/// <summary>Changing a text or drawing on an image before it is pasted. The result is a new item; the original stays as it is.</summary>
public partial class PopupWindow
{
    private const int LongestToEdit = 100_000; // a text box gets slow with more

    private ClipItem? _editing;
    internal bool EditorOpen => _editing != null;

    internal static bool CanEdit(ClipItem item) => item is { Kind: ClipKind.Image } or { Kind: ClipKind.Text, Text.Length: <= LongestToEdit };

    internal void StartEditing(ClipItem item)
    {
        if (!CanEdit(item)) return;
        if (item.Kind == ClipKind.Image) { _ = EditImageAsync(item); return; }
        ShowTour(false);
        ShowSettings(false);
        EndNaming();
        EndClearing();
        StopHover();
        StopScrolling();
        Qr.Close();
        _editing = item;
        EditBox.IsUndoEnabled = false; // or Ctrl+Z would go back to the text edited before
        EditBox.Text = item.Text;
        EditBox.IsUndoEnabled = true;
        EditPaste.Content = _pasteTarget != 0 ? "Paste" : "Copy";
        EditHint.Text = $"Ctrl+Enter: {(_pasteTarget != 0 ? "paste" : "copy")}. The original stays in the list.";
        ShowEditor(true);
        EditBox.Focus();
        EditBox.CaretIndex = item.Text!.Length;
        EditBox.ScrollToEnd();
    }

    internal void EndEditing()
    {
        if (_editing == null) return;
        _editing = null;
        EditBox.Clear();
        ShowEditor(false);
        SearchBox.Focus();
        PlaceHighlightsSoon(animate: false);
    }

    private void ShowEditor(bool show)
    {
        EditPage.Visibility = Logo.Visibility = TitleText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ListPage.Visibility = PauseButton.Visibility = ClearButton.Visibility = SettingsButton.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        TitleText.Text = show ? "Edit" : "Settings";
        if (IsVisible) FitHeight();
    }

    /// <summary>As high as the original text needs. Not as the text of now, or the window would move while typing.</summary>
    private double EditorHeight()
    {
        var text = new TextBlock { Text = _editing!.Text, FontFamily = FontFamily, FontSize = EditBox.FontSize, TextWrapping = TextWrapping.Wrap };
        text.Measure(new Size(Math.Max(100, Width / Zoom - 70), double.PositiveInfinity));
        return Math.Clamp(Math.Ceiling((text.DesiredSize.Height + 170) * Zoom), Math.Min(260 * Zoom, FullHeight), FullHeight);
    }

    internal void PasteEdited()
    {
        if (_editing is not { } item || string.IsNullOrWhiteSpace(EditBox.Text)) return;
        if (EditBox.Text != item.Text)
        {
            item = ClipItem.FromText(EditBox.Text);
            item.SourceApp = "Edited in Rememful";
            item.Hidden = _editing.Hidden == true ? true : null;
            item = _store.Add(item);
        }
        PasteRequested?.Invoke([item], true, _pasteTarget); // hides the window; the next time it opens with the list
    }

    // ---- Images, in a window of their own

    internal ImageEditor? ImageEditor { get; private set; }
    /// <summary>Before that window is shown. The checks make it invisible.</summary>
    internal Action<Window>? PreparingEditor { get; set; }

    internal async Task EditImageAsync(ClipItem item)
    {
        // What was already drawn must not get lost by opening another image.
        if (ImageEditor is { } open && (open.Item == item || open.Marks.Count > 0))
        {
            open.WindowState = open.WindowState == WindowState.Minimized ? WindowState.Normal : open.WindowState;
            open.Activate();
            Hide();
            return;
        }
        StopHover();
        nint target = _pasteTarget;
        BitmapSource? picture;
        try { picture = _store.LoadImage(item) is { } png ? await Task.Run(() => ClipboardFormats.DecodePng(new MemoryStream(png))) : null; }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException) { picture = null; }
        if (picture == null) { ShowToast("That image could not be read"); return; }
        if (!IsVisible || _pasteTarget != target) return; // the user has left
        ImageEditor?.Close();
        var editor = new ImageEditor(item, picture, target != 0, FontFamily, async marked =>
        {
            var result = item;
            if (marked != null)
            {
                var (made, png) = await Task.Run(new Capture(null, marked).Encode);
                made.SourceApp = "Edited in Rememful";
                try { result = _store.Add(made, png); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"The image could not be saved: {e.Message}"; }
            }
            PasteRequested?.Invoke([result], true, target);
            return null;
        });
        ImageEditor = editor;
        editor.Closed += (_, _) => { if (ImageEditor == editor) ImageEditor = null; };
        editor.Cancelled += BackToTheList;
        PreparingEditor?.Invoke(editor);
        editor.ShowNear(new WindowInteropHelper(this).Handle);
        Hide(); // not earlier: the other window may only come to the front while this one is there
    }

    /// <summary>As it was left, with the same search.</summary>
    private void BackToTheList()
    {
        if (IsVisible) { Activate(); return; }
        Refresh();
        FitHeight();
        Show();
        Activate();
        SearchBox.Focus();
    }

    private void OnEditPaste(object sender, RoutedEventArgs e) => PasteEdited();
    private void OnEditCancel(object sender, RoutedEventArgs e) => EndEditing();
    private void OnEditChanged(object sender, TextChangedEventArgs e) => EditPaste.IsEnabled = !string.IsNullOrWhiteSpace(EditBox.Text);
}
