using System.Windows;
using System.Windows.Controls;

namespace Rememful;

/// <summary>Changing a text before it is pasted. The result is a new item; the original stays as it is.</summary>
public partial class PopupWindow
{
    private const int LongestToEdit = 100_000; // a text box gets slow with more

    private ClipItem? _editing;
    internal bool EditorOpen => _editing != null;

    internal static bool CanEdit(ClipItem item) => item is { Kind: ClipKind.Text, Text.Length: <= LongestToEdit };

    internal void StartEditing(ClipItem item)
    {
        if (!CanEdit(item)) return;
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

    private void OnEditPaste(object sender, RoutedEventArgs e) => PasteEdited();
    private void OnEditCancel(object sender, RoutedEventArgs e) => EndEditing();
    private void OnEditChanged(object sender, TextChangedEventArgs e) => EditPaste.IsEnabled = !string.IsNullOrWhiteSpace(EditBox.Text);
}
