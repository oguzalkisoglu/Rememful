using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRemember;

/// <summary>Scrolls a list to a place in a short, soft movement. WPF itself can only jump.</summary>
internal sealed class SmoothScroll
{
    private const double Milliseconds = 220;
    private readonly Stopwatch _time = new();
    private ScrollViewer? _scroller;
    private double _from, _to;

    /// <summary>Since the last movement began.</summary>
    public Stopwatch LastUsed { get; } = new();

    public void To(ScrollViewer scroller, double offset)
    {
        offset = Math.Clamp(offset, 0, scroller.ScrollableHeight);
        if (_scroller != null && Math.Abs(offset - _to) < 0.5) return; // already on its way
        Stop();
        if (Math.Abs(offset - scroller.VerticalOffset) < 0.5) return;
        if (!SystemParameters.ClientAreaAnimation) { scroller.ScrollToVerticalOffset(offset); return; }
        (_scroller, _from, _to) = (scroller, scroller.VerticalOffset, offset);
        _time.Restart();
        LastUsed.Restart();
        CompositionTarget.Rendering += OnFrame;
    }

    /// <summary>The wheel, the keys or a new list take over.</summary>
    public void Stop()
    {
        if (_scroller == null) return;
        CompositionTarget.Rendering -= OnFrame;
        _scroller = null;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        double left = 1 - Math.Min(1, _time.Elapsed.TotalMilliseconds / Milliseconds);
        _scroller!.ScrollToVerticalOffset(_to + (_from - _to) * left * left * left); // fast at first, then softly to a stop
        if (left == 0) Stop();
    }
}
