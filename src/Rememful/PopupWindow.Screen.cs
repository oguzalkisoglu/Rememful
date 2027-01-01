using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Rememful;

/// <summary>Copying text from anywhere on the screen: the list makes room, the user drags a box, and the words in it are copied.</summary>
public partial class PopupWindow
{
    /// <summary>The checks use a picture of their own, and read nothing from the user's screen.</summary>
    internal Func<ScreenPicture> TakePicture { get; set; } = ScreenPicture.Take;
    /// <summary>Before one of its windows is shown. The checks make them invisible.</summary>
    internal Action<Window>? PreparingScreen { get; set; }
    /// <summary>The checks leave the user's clipboard alone.</summary>
    internal Action<DataObject> PutOnClipboard { get; set; } = data => Clipboard.SetDataObject(data, copy: true);

    internal ScreenSelection? Selection { get; private set; }
    internal ScreenNote? Note { get; private set; }
    private bool _takingPicture;

    private void OnReadScreenClick(object sender, RoutedEventArgs e) => _ = ReadScreenAsync();

    internal async Task ReadScreenAsync()
    {
        if (_takingPicture || Selection != null || !IsVisible) return;
        _takingPicture = true;
        Hold.Cancel();
        StopHover(animate: false);
        Qr.Close();
        Note?.Close();
        nint list = new WindowInteropHelper(this).Handle, target = _pasteTarget;
        // Hiding a window fades it out, which would be in the picture. This takes it away at once.
        bool cloaked = Native.Cloak(list);
        ScreenPicture picture;
        try
        {
            picture = TakePicture();
            TextRecognizer.WarmUp(); // while the user drags
            Selection = new ScreenSelection(picture, target);
            PreparingScreen?.Invoke(Selection);
            Selection.Show();
            if (PreparingScreen == null) Selection.Activate();
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or OutOfMemoryException)
        {
            ErrorLog.Write("taking a picture of the screen", e);
            Selection = null;
            if (cloaked) Native.Uncloak(list);
            ShowToast("Windows did not allow a picture of the screen");
            return;
        }
        finally { _takingPicture = false; }
        Hide();
        if (cloaked) Native.Uncloak(list);

        var area = await Selection.Chosen;
        Selection = null;
        if (area is not { } box) return;
        var near = new Rect(picture.Bounds.X + box.X, picture.Bounds.Y + box.Y, box.Width, box.Height);
        string? text;
        try { text = await Task.Run(() => { var (pixels, width, height) = picture.Cut(box); return TextRecognizer.ReadAsync(pixels, width, height); }); }
        catch (Exception e) // whatever it is, the user is waiting for an answer
        {
            ErrorLog.Write("reading the screen", e);
            ShowNote("The text could not be read", null, near);
            return;
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowNote(text == null ? "Windows cannot read text in your language" : "No text found there",
                text == null ? "Add a language under Time & language in Windows Settings." : null, near);
            return;
        }

        var item = ClipItem.FromText(text);
        item.SourceApp = "Text from the screen";
        item = _store.Add(item);
        string title = "Copied";
        try { PutOnClipboard(ClipboardFormats.Write(item, null, plainText: true)!); }
        catch (ExternalException) { title = "In the list, but another program is blocking the clipboard"; }
        ShowNote(title, item.ShownText(_settings.HideSecrets), near);
    }

    private void ShowNote(string title, string? text, Rect near)
    {
        Note?.Close();
        var note = Note = new ScreenNote(title, text, near, FontFamily);
        note.Closed += (_, _) => { if (Note == note) Note = null; };
        PreparingScreen?.Invoke(note);
        note.Show();
    }
}
