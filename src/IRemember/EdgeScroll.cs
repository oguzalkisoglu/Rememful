using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRemember;

/// <summary>
/// Keeps a list scrolling after the mouse has left it at the top or the bottom, also outside the window. It goes on
/// while the mouse rests there, pauses when the mouse turns back, and goes on again when it turns once more.
/// </summary>
internal sealed class EdgeScroll(Window window, FrameworkElement area, Func<ScrollViewer?> findScroller, Action<int> moved)
{
    private const double TurnedBack = 20; // pixels; less is only an unsteady hand
    private static readonly TimeSpan GiveUpTime = TimeSpan.FromSeconds(5);

    private readonly Stopwatch _frame = new(), _idle = new();
    private ScrollViewer? _scroller;
    private int _direction;
    private bool _going;
    private double _furthest, _speed;

    /// <summary>In pixels of the screen. The checks replace it, so they do not have to move the real mouse.</summary>
    internal Func<Point> Cursor { get; set; } = Native.CursorPosition;
    internal bool IsTested { get; set; }
    public bool IsRunning => _scroller != null;

    /// <param name="direction">-1 for up, 1 for down.</param>
    public void Start(int direction)
    {
        Stop();
        if (findScroller() is not { ScrollableHeight: > 0 } scroller || AtEnd(scroller, direction)) return;
        (_scroller, _direction, _going, _speed, _furthest) = (scroller, direction, true, 0, Cursor().Y);
        _frame.Restart();
        _idle.Reset();
        CompositionTarget.Rendering += OnFrame;
    }

    public void Stop()
    {
        if (_scroller == null) return;
        CompositionTarget.Rendering -= OnFrame;
        _scroller = null;
    }

    /// <summary>
    /// Where a point on the screen is: above the list (-1), below it (1), beside it (0), or over it (null). The outermost
    /// pixels do not count as the list: that is where the window is resized, and the list hears nothing of the mouse there.
    /// </summary>
    public int? SideOf(Point cursor)
    {
        const double border = 8;
        if (PresentationSource.FromVisual(area) == null) return null;
        var p = area.PointFromScreen(cursor);
        if (p.Y < 0) return -1;
        if (p.Y >= area.ActualHeight - border) return 1;
        return p.X < border || p.X >= area.ActualWidth - border ? 0 : null;
    }

    private static bool AtEnd(ScrollViewer s, int direction) =>
        direction < 0 ? s.VerticalOffset <= 0 : s.VerticalOffset >= s.ScrollableHeight - 0.5;

    private void OnFrame(object? sender, EventArgs e)
    {
        double seconds = Math.Min(0.05, _frame.Elapsed.TotalSeconds);
        _frame.Restart();
        var cursor = Cursor();
        if (!window.IsVisible || SideOf(cursor) == null || AtEnd(_scroller!, _direction)) { Stop(); return; }

        double forward = (cursor.Y - _furthest) * _direction;
        if (_going ? forward > 0 : forward < 0) _furthest = cursor.Y;
        else if (Math.Abs(forward) > TurnedBack)
        {
            (_going, _furthest) = (!_going, cursor.Y);
            if (_going) _idle.Reset(); else _idle.Restart();
        }
        if (_idle.Elapsed > GiveUpTime) { Stop(); return; }

        double top = area.PointToScreen(new Point()).Y, bottom = area.PointToScreen(new Point(0, area.ActualHeight)).Y;
        double beyond = Math.Max(0, _direction < 0 ? top - cursor.Y : cursor.Y - bottom);
        double wanted = _going ? Math.Min(2200, 450 + 4 * beyond) : 0; // the further away, the faster
        _speed += (wanted - _speed) * Math.Min(1, seconds * 10); // softly
        if (_speed < 5) return;
        _scroller!.ScrollToVerticalOffset(_scroller.VerticalOffset + _direction * _speed * seconds);
        moved(_direction);
    }
}
