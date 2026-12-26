using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRemember;

/// <summary>One colour of the wheel. It is a radio button, so screen readers and the keyboard can use it.</summary>
public sealed class WheelCell : RadioButton
{
    public required Geometry Shape { get; init; }
    public required string ColorName { get; init; }
    public required Color Color { get; init; }
    public Brush Fill => new SolidColorBrush(Color);
}

/// <summary>Twenty-four neon hues around, five shades from full at the edge to pale inside, and grey in the middle.</summary>
public sealed class ColorWheel : Canvas
{
    private const int Shades = 5;
    private const double Radius = 130, Hole = 24, Edge = 2; // the edge leaves room for the outline of the chosen colour
    private static readonly (string Name, string Color)[] Hues =
    [
        ("Red", "#FF0022"), ("Scarlet", "#FF3300"), ("Orange", "#FF6A00"), ("Amber", "#FF9F00"),
        ("Gold", "#FFC800"), ("Yellow", "#FFF000"), ("Lemon lime", "#D4FF00"), ("Chartreuse", "#80FF00"),
        ("Neon green", "#39FF14"), ("Electric green", "#00FF00"), ("Spring green", "#00FF7F"), ("Neon mint", "#00FFB0"),
        ("Aqua", "#00FFE0"), ("Cyan", "#00E5FF"), ("Sky blue", "#00B7FF"), ("Azure", "#0080FF"),
        ("Electric blue", "#0040FF"), ("Ultraviolet", "#5A1FFF"), ("Violet", "#8F00FF"), ("Purple", "#BF00FF"),
        ("Magenta", "#FF00FF"), ("Hot pink", "#FF00B7"), ("Neon pink", "#FF0080"), ("Crimson", "#FF0050"),
    ];

    private readonly WheelCell[,] _cells = new WheelCell[Hues.Length, Shades];
    private readonly WheelCell _middle;
    private bool _showing;

    /// <summary>The user chose a colour.</summary>
    public event Action<WheelCell>? Chosen;

    public ColorWheel()
    {
        Width = Height = 2 * (Radius + Edge);
        double ring = (Radius - Hole) / Shades;
        for (int hue = 0; hue < Hues.Length; hue++)
            for (int shade = 0; shade < Shades; shade++)
            {
                var (name, color) = Hues[hue];
                double outer = Radius - shade * ring;
                _cells[hue, shade] = Add(shade == 0 ? name : $"{name} {shade + 1}",
                    Theme.Mix(Theme.Parse(color), Colors.White, 0.75 * shade / (Shades - 1)),
                    Slice(360.0 / Hues.Length * hue, 360.0 / Hues.Length * (hue + 1), outer - ring, outer));
            }
        _middle = Add("Grey", Theme.Parse("#D4D4D8"), new EllipseGeometry(new Point(Radius + Edge, Radius + Edge), Hole, Hole));
    }

    public IEnumerable<WheelCell> Cells => Children.OfType<WheelCell>();

    /// <summary>Marks a colour, or the closest one if it is not on the wheel. This does not count as choosing.</summary>
    public WheelCell Show(Color color)
    {
        var cell = Cells.MinBy(c => Difference(c.Color, color))!;
        _showing = true;
        cell.IsChecked = true;
        _showing = false;
        return cell;

        static int Difference(Color a, Color b) => Square(a.R - b.R) + Square(a.G - b.G) + Square(a.B - b.B);
        static int Square(int x) => x * x;
    }

    private WheelCell Add(string name, Color color, Geometry shape)
    {
        shape.Freeze();
        var cell = new WheelCell { Shape = shape, ColorName = name, Color = color, ToolTip = name, GroupName = "ColorWheel", IsTabStop = false };
        AutomationProperties.SetName(cell, name);
        cell.Checked += (_, _) =>
        {
            foreach (var other in Cells) other.IsTabStop = other == cell; // Tab goes to the chosen one, not through all
            if (!_showing) Chosen?.Invoke(cell);
        };
        Children.Add(cell);
        return cell;
    }

    /// <summary>Left and right go around the wheel, up and down to a fuller or paler shade.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.OriginalSource is not WheelCell from || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
        e.Handled = true;
        WheelCell to = _middle;
        if (from == _middle) to = _cells[0, Shades - 1];
        else
        {
            int index = Children.IndexOf(from), hue = index / Shades, shade = index % Shades;
            if (e.Key == Key.Left) hue = (hue + Hues.Length - 1) % Hues.Length;
            if (e.Key == Key.Right) hue = (hue + 1) % Hues.Length;
            if (e.Key == Key.Up) shade = Math.Max(0, shade - 1);
            if (e.Key == Key.Down) shade++;
            if (shade < Shades) to = _cells[hue, shade];
        }
        to.IsChecked = true;
        to.Focus();
    }

    private static Geometry Slice(double fromAngle, double toAngle, double inner, double outer)
    {
        var shape = new StreamGeometry();
        using var draw = shape.Open();
        draw.BeginFigure(At(fromAngle, inner), isFilled: true, isClosed: true);
        draw.LineTo(At(fromAngle, outer), isStroked: true, isSmoothJoin: false);
        draw.ArcTo(At(toAngle, outer), new Size(outer, outer), 0, false, SweepDirection.Clockwise, true, false);
        draw.LineTo(At(toAngle, inner), isStroked: true, isSmoothJoin: false);
        draw.ArcTo(At(fromAngle, inner), new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, true, false);
        return shape;

        static Point At(double angle, double radius) => new( // 0 degrees is at the top
            Radius + Edge + radius * Math.Sin(angle * Math.PI / 180), Radius + Edge - radius * Math.Cos(angle * Math.PI / 180));
    }
}
