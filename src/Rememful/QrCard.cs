using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using QRCoder;

namespace Rememful;

/// <summary>Shows a link as a QR code in front of the list, for the camera of a phone. It is made on this PC.</summary>
internal sealed class QrCard
{
    /// <summary>Longer links would need a code too fine for a camera.</summary>
    public const int MaxLength = 500;

    private readonly Popup _popup;
    private readonly Image _code = new() { Stretch = Stretch.Fill };
    private readonly TextBlock _address = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _hint = new() { Text = "Scan it with the camera of your phone", TextAlignment = TextAlignment.Center };

    public QrCard(FrameworkElement owner)
    {
        RenderOptions.SetBitmapScalingMode(_code, BitmapScalingMode.NearestNeighbor);
        // Black on white in dark mode too: many cameras cannot read it the other way round.
        _address.Foreground = Brushes.Black;
        _hint.Foreground = new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x5A));
        var card = new Border
        {
            Margin = new(20), Padding = new(8, 8, 8, 14), CornerRadius = new(10), Background = Brushes.White, Cursor = System.Windows.Input.Cursors.Hand,
            Child = new StackPanel { Children = { _code, _hint, _address } },
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = 0.45 },
        };
        card.MouseLeftButtonUp += (_, _) => Close();
        _popup = new Popup
        {
            Child = card, PlacementTarget = owner, Placement = PlacementMode.Center, StaysOpen = false, // a click anywhere closes it
            AllowsTransparency = true, Focusable = false, PopupAnimation = PopupAnimation.Fade,
        };
    }

    public bool IsOpen => _popup.IsOpen;
    internal FrameworkElement Card => (FrameworkElement)_popup.Child;
    internal BitmapSource? Code => (BitmapSource?)_code.Source;

    public void Show(string address, FontFamily font, double zoom)
    {
        var picture = Draw(address);
        // Every square gets the same whole number of units, or some would look wider than others.
        double size = picture.PixelWidth * Math.Max(2, Math.Round(260 * zoom / picture.PixelWidth));
        (_code.Source, _code.Width, _code.Height) = (picture, size, size);
        (_address.Text, _address.MaxWidth) = (address, size - 24);
        foreach (var text in new[] { _hint, _address }) (text.FontFamily, text.FontSize) = (font, 12 * zoom);
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>One pixel for each square, with the white edge that cameras need.</summary>
    internal static BitmapSource Draw(string text)
    {
        using var code = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var rows = code.ModuleMatrix;
        int size = rows.Count;
        var pixels = new byte[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) pixels[y * size + x] = rows[y][x] ? (byte)0 : (byte)255;
        var picture = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
        picture.Freeze();
        return picture;
    }
}
