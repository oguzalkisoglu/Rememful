using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace IRemember;

/// <summary>A highlight on a canvas that slides to its next place instead of jumping there.</summary>
internal sealed class Glider(Border highlight)
{
    private static readonly Duration Time = TimeSpan.FromMilliseconds(130);
    private static readonly IEasingFunction Ease = CreateEase();
    private Rect? _place;

    public Rect? Place => _place;

    public void MoveTo(Rect? place, bool animate)
    {
        if (place == _place) return; // or a second call would cut the movement short
        // Coming out of nowhere there is nothing to slide from.
        animate &= _place != null && SystemParameters.ClientAreaAnimation;
        _place = place;
        highlight.Visibility = place == null ? Visibility.Hidden : Visibility.Visible;
        if (place is not { } to) return;
        Set(Canvas.LeftProperty, to.X);
        Set(Canvas.TopProperty, to.Y);
        Set(FrameworkElement.WidthProperty, to.Width);
        Set(FrameworkElement.HeightProperty, to.Height);

        void Set(DependencyProperty property, double value)
        {
            double from = (double)highlight.GetValue(property);
            highlight.BeginAnimation(property, null);
            highlight.SetValue(property, value);
            if (animate && !double.IsNaN(from))
                highlight.BeginAnimation(property, new DoubleAnimation(from, value, Time) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
        }
    }

    private static CubicEase CreateEase()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }
}
