using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Rememful;

/// <summary>Dragging items out of the list into another program.</summary>
public partial class PopupWindow
{
    private const double DragDistance = 10; // more than Windows asks for, or a hasty click would become a drag
    private ListBoxItem? _pressed;
    private Point _pressedAt;
    private bool _canDrag, _dragging;

    /// <summary>The checks replace this, because a real one follows the real mouse.</summary>
    internal Func<DataObject, DragDropEffects> Drag { get; set; }

    private DragDropEffects DragWithMouse(DataObject data)
    {
        // The list gets out of the way as soon as the mouse leaves it: the target may be behind it.
        void Follow(object sender, QueryContinueDragEventArgs e)
        {
            if (IsVisible && !new Rect(0, 0, ActualWidth, ActualHeight).Contains(PointFromScreen(Native.CursorPosition()))) Hide();
        }
        QueryContinueDrag += Follow;
        // Only copying: dragging a file to a folder must never move the original.
        try { return DragDrop.DoDragDrop(this, data, DragDropEffects.Copy); }
        finally { QueryContinueDrag -= Follow; }
    }

    private void OnItemPressed(object sender, MouseButtonEventArgs e)
    {
        _pressed = (ListBoxItem)sender;
        _pressedAt = e.GetPosition(this);
        _canDrag = !(e.OriginalSource is DependencyObject source && IsInsideButton(source));
    }

    /// <summary>Returns whether the mouse button is held on an item, so that moving the mouse means nothing else.</summary>
    private bool DragIfFarEnough(MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) _pressed = null;
        if (_pressed is not { DataContext: ClipRow row } || !_canDrag) return false;
        if ((e.GetPosition(this) - _pressedAt).Length >= DragDistance) DragOut(row.Item);
        return true;
    }

    /// <summary>A picked item takes the other picked ones along.</summary>
    internal void DragOut(ClipItem item)
    {
        _pressed = null; // letting go after Esc is not a click
        if (_dragging) return;
        StopHover(animate: false);
        StopScrolling();
        IReadOnlyList<ClipItem> items = _picked.Contains(item) ? [.. _picked] : [item];
        if (DragData(items.Count == 1 ? items[0] : ClipItem.Combine(items)) is not { } data)
        {
            ShowToast(item.Kind == ClipKind.Image ? "That image could not be read" : "Those files no longer exist");
            return;
        }
        _dragging = true;
        DragDropEffects result;
        try { result = Drag(data); }
        finally { _dragging = false; }
        if (result != DragDropEffects.None)
        {
            Hide();
            _store.Touch(items);
        }
        else if (!IsActive) Hide();
    }

    private DataObject? DragData(ClipItem item)
    {
        var png = item.Kind == ClipKind.Image ? _store.LoadImage(item) : null;
        if (ClipboardFormats.Write(item, png, plainText: false) is not { } data) return null;
        if (png == null) return data;
        try { data.SetFileDropList(new StringCollection { DraggedImages.Save(png, DateTime.Now) }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still a picture for programs that take one
        return data;
    }
}
