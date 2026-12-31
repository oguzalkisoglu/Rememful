using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Rememful;

/// <summary>Arrows, boxes and blurred areas on an image before it is pasted. A window of its own, as the list is too narrow for that.</summary>
internal sealed class ImageEditor : Window
{
    private static MarkTool _lastTool = MarkTool.Arrow;
    private static int _lastColour;
    private readonly StackPanel _colours = new() { Orientation = Orientation.Horizontal, Margin = new(8, 0, 0, 0) };
    private readonly ImageMarks _image;
    private readonly MarkLayer _layer;
    private readonly List<Mark> _marks = [];
    private readonly Button _undo, _paste;
    private readonly TextBlock _hint;
    private readonly Func<BitmapSource?, Task<string?>> _use;
    private bool _busy;

    public ClipItem Item { get; }
    public IReadOnlyList<Mark> Marks => _marks;
    /// <summary>Esc or Cancel, not the button of the window.</summary>
    public event Action? Cancelled;

    /// <param name="use">Gets the finished image, or null if nothing was drawn. Returns what went wrong, or null.</param>
    public ImageEditor(ClipItem item, BitmapSource picture, bool pastes, FontFamily font, Func<BitmapSource?, Task<string?>> use)
    {
        (Item, _use) = (item, use);
        _image = new ImageMarks(picture);
        Title = "Edit image";
        FontFamily = font;
        (MinWidth, MinHeight) = (560, 320);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Rememful;component/app.ico"));

        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(Tool(MarkTool.Arrow, "M1,13 L12,2 M5,2 L12,2 L12,9", "Drag to what you want to point at"));
        tools.Children.Add(Tool(MarkTool.Box, "M1,2.5 H13 V11.5 H1 Z", "Drag a frame around something"));
        tools.Children.Add(Tool(MarkTool.Blur, "M1,1 H5 V5 H1 Z M9,1 H13 V5 H9 Z M5,5 H9 V9 H5 Z M1,9 H5 V13 H1 Z M9,9 H13 V13 H9 Z", "Drag over what nobody should see. It cannot be recovered from the pasted image"));
        for (int i = 0; i < ImageMarks.Colours.Count; i++) _colours.Children.Add(ColourDot(i));
        tools.Children.Add(_colours);
        ShowColours();
        _undo = new Button { Content = "Undo", FontSize = 13, Margin = new(10, 0, 0, 0), Focusable = false, IsEnabled = false, ToolTip = "Ctrl+Z" };
        _undo.Click += (_, _) => Undo();
        tools.Children.Add(_undo);

        _paste = new Button { Content = pastes ? "Paste" : "Copy", FontSize = 13, MinWidth = 90, Focusable = false, ToolTip = "Enter" };
        _paste.SetResourceReference(StyleProperty, "AccentButtonStyle");
        _paste.Click += async (_, _) => await FinishAsync();
        var cancel = new Button { Content = "Cancel", FontSize = 13, MinWidth = 80, Margin = new(12, 0, 8, 0), Focusable = false, ToolTip = "Esc" };
        cancel.Click += (_, _) => Cancel();
        DockPanel.SetDock(_paste, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        _hint = new TextBlock { Text = "The original stays in the list.", FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var bottom = new DockPanel { Children = { _paste, cancel, _hint } };

        // One unit is one pixel of the image, whatever its size on the screen. So a mark is always where the mouse was.
        var picturePart = new Image { Source = picture, Stretch = Stretch.Fill, Width = _image.Width, Height = _image.Height };
        RenderOptions.SetBitmapScalingMode(picturePart, BitmapScalingMode.HighQuality);
        _layer = new MarkLayer(_image) { Width = _image.Width, Height = _image.Height, Cursor = Cursors.Cross, ClipToBounds = true };
        var view = new Viewbox { Stretch = Stretch.Uniform, Margin = new(0, 12, 0, 12), Child = new Grid { Children = { picturePart, _layer } } };
        AutomationProperties.SetName(view, "Image to draw on");

        var body = new DockPanel { Margin = new(16, 12, 16, 14) };
        DockPanel.SetDock(tools, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        foreach (UIElement part in new UIElement[] { tools, bottom, view }) body.Children.Add(part);
        var background = new Border { Child = body };
        background.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        Content = background;

        _layer.MouseLeftButtonDown += (_, e) => { if (!_busy && _layer.CaptureMouse()) Begin(e.GetPosition(_layer)); };
        _layer.MouseMove += (_, e) => { if (_layer.IsMouseCaptured) DrawTo(e.GetPosition(_layer)); };
        _layer.MouseLeftButtonUp += (_, _) => { End(); _layer.ReleaseMouseCapture(); };
        _layer.LostMouseCapture += (_, _) => { _layer.Current = null; Update(); };
    }

    private RadioButton Tool(MarkTool tool, string shape, string tip)
    {
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(shape), StrokeThickness = 1.6, Width = 14, Height = 14, Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var label = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = tool.ToString(), VerticalAlignment = VerticalAlignment.Center } } };
        var button = new RadioButton
        {
            Content = label,
            FontSize = 13, Margin = new(0, 0, 6, 0), Padding = new(12, 5, 14, 6), MinWidth = 0, ToolTip = tip, IsChecked = tool == _lastTool, GroupName = "Tools",
        };
        icon.SetBinding(tool == MarkTool.Blur ? Shape.FillProperty : Shape.StrokeProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        button.SetResourceReference(StyleProperty, typeof(ToggleButton));
        AutomationProperties.SetName(button, tool.ToString());
        button.Checked += (_, _) => { _lastTool = tool; Colour(); ShowColours(); };
        button.Unchecked += (_, _) => Colour();
        Colour();
        return button;

        // The built-in style keeps the normal colour of the text, which cannot be read on every accent colour.
        void Colour() => label.SetResourceReference(TextElement.ForegroundProperty,
            button.IsChecked == true ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
    }

    private static readonly ControlTemplate DotTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="RadioButton">
            <Grid Width="28" Height="28" Background="Transparent">
                <Ellipse x:Name="Ring" Width="25" Height="25" StrokeThickness="2" Stroke="{DynamicResource TextFillColorPrimaryBrush}" Opacity="0" />
                <Ellipse Width="17" Height="17" Fill="{TemplateBinding Background}" />
            </Grid>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Ring" Property="Opacity" Value="0.35" /></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Ring" Property="Opacity" Value="0.35" /></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="Ring" Property="Opacity" Value="1" /></Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static RadioButton ColourDot(int index)
    {
        var (name, fill, _) = ImageMarks.Colours[index];
        var dot = new RadioButton
        {
            Template = DotTemplate, Background = fill, ToolTip = $"{name} ({index + 1})", IsChecked = index == _lastColour, GroupName = "Colours",
            MinWidth = 0, Padding = new(0), VerticalAlignment = VerticalAlignment.Center, FocusVisualStyle = null,
        };
        AutomationProperties.SetName(dot, name);
        dot.Checked += (_, _) => _lastColour = index;
        return dot;
    }

    /// <summary>A blurred area has no colour to choose. They keep their place, so nothing moves.</summary>
    private void ShowColours() => _colours.Visibility = _lastTool == MarkTool.Blur ? Visibility.Hidden : Visibility.Visible;

    /// <summary>In the middle of the monitor that the other window is on, as large as the image needs and the screen allows.</summary>
    public void ShowNear(nint other)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        var area = Native.WorkAreaOf(other);
        Native.Place(handle, new Rect(area.TopLeft, new Size(100, 100))); // first on that monitor, to know its scale
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // Beside the image there are the title, two bars and the margins.
        double width = Math.Clamp(_image.Width + 50 * dpi, Math.Min(MinWidth * dpi, area.Width), area.Width * 0.9);
        double height = Math.Clamp(_image.Height + 170 * dpi, Math.Min(420 * dpi, area.Height), area.Height * 0.9);
        var place = new Rect(Math.Round(area.X + (area.Width - width) / 2), Math.Round(area.Y + (area.Height - height) / 2), Math.Round(width), Math.Round(height));
        Native.Place(handle, place);
        Show();
        Activate();
    }

    // ---- Drawing

    internal static MarkTool Chosen { get => _lastTool; set => _lastTool = value; }
    internal static int ChosenColour { get => _lastColour; set => _lastColour = value; }

    private Point Inside(Point p) => new(Math.Clamp(p.X, 0, _image.Width), Math.Clamp(p.Y, 0, _image.Height));

    internal void Begin(Point p) => _layer.Current = new Mark(_lastTool, Inside(p), Inside(p), _lastTool == MarkTool.Blur ? 0 : _lastColour);

    internal void DrawTo(Point p)
    {
        if (_layer.Current is not { } mark) return;
        _layer.Current = mark with { To = Inside(p) };
        _layer.InvalidateVisual();
    }

    internal void End()
    {
        if (_layer.Current is not { } mark) return;
        _layer.Current = null;
        // A click without dragging leaves nothing. As seen on the screen, not in the image.
        double shown = _layer.TransformToAncestor(this).TransformBounds(new Rect(0, 0, 1, 1)).Width;
        if ((mark.To - mark.From).Length * shown >= 5) _marks.Add(mark);
        Update();
    }

    internal void Undo()
    {
        if (_busy || _marks.Count == 0) return;
        _marks.RemoveAt(_marks.Count - 1);
        Update();
    }

    private void Update()
    {
        _undo.IsEnabled = _marks.Count > 0;
        _layer.Marks = _marks;
        _layer.InvalidateVisual();
    }

    // ---- Leaving

    internal async Task FinishAsync()
    {
        if (_busy || _layer.Current != null) return;
        _busy = true;
        _paste.IsEnabled = false;
        string? problem = await _use(_marks.Count == 0 ? null : _image.Render(_marks));
        if (problem == null) { Close(); return; }
        (_busy, _paste.IsEnabled, _hint.Text) = (false, true, problem);
    }

    internal void Cancel()
    {
        if (_busy) return;
        Close();
        Cancelled?.Invoke();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Enter when !e.IsRepeat: _ = FinishAsync(); break;
            case Key.Escape when _layer.IsMouseCaptured: _layer.ReleaseMouseCapture(); break; // only takes back what is being drawn
            case Key.Escape when !e.IsRepeat: Cancel(); break;
            case Key.Z when Keyboard.Modifiers == ModifierKeys.Control: Undo(); break;
            case >= Key.D1 and <= Key.D6 when Keyboard.Modifiers == ModifierKeys.None: ChooseColour(e.Key - Key.D1); break;
            case >= Key.NumPad1 and <= Key.NumPad6 when Keyboard.Modifiers == ModifierKeys.None: ChooseColour(e.Key - Key.NumPad1); break;
            default: e.Handled = false; break;
        }
    }

    private void ChooseColour(int index)
    {
        if (_colours.IsVisible) ((RadioButton)_colours.Children[index]).IsChecked = true;
    }

    private sealed class MarkLayer(ImageMarks image) : FrameworkElement
    {
        public IReadOnlyList<Mark> Marks { get; set; } = [];
        public Mark? Current { get; set; }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, image.Width, image.Height)); // or the mouse would fall through
            image.Draw(d, Current == null ? Marks : Marks.Append(Current));
        }
    }
}
