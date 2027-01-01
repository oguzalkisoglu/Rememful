using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Rememful;

/// <summary>The searchable list; PopupWindow.Actions.cs has the menu, undo and text recognition. The search box keeps the focus; arrow keys move the selection.</summary>
public partial class PopupWindow : Window
{
    private readonly HistoryStore _store;
    private readonly Settings _settings;
    private nint _pasteTarget;
    private readonly HoverPreview _preview;
    internal DetailsTip Details { get; }
    private readonly SharpThumbnails _thumbnails;
    private readonly Glider _rowGlow, _filterGlow;
    private bool _newRows;
    /// <summary>Also for the details of an item, except on the image itself.</summary>
    internal static readonly TimeSpan ImageHoverTime = TimeSpan.FromSeconds(0.4);
    // The mouse rests on text all the time while choosing, so that takes longer.
    private static readonly TimeSpan TextHoverTime = TimeSpan.FromSeconds(0.8);
    private readonly DispatcherTimer _hoverTimer = new();
    private FrameworkElement? _hovered;
    private Point _cursorWhenOpened = new(double.NaN, double.NaN);
    internal Point LastCursor { get; set; }

    /// <summary>One item or several together, plain text only, and the window to paste into (0 = only copy).</summary>
    public event Action<IReadOnlyList<ClipItem>, bool, nint>? PasteRequested;
    public event Action? PauseToggled;
    /// <summary>The user dragged the window to another size; it is already in the settings object.</summary>
    public event Action? SizeChosen;

    internal PopupWindow(HistoryStore store, Settings settings, HoldToChoose? hold = null)
    {
        Hold = hold ?? new(Native.IsAnyDown, Native.IsDown, take => new KeyCatcher(take));
        InitializeComponent();
        _store = store;
        _thumbnails = new SharpThumbnails(store);
        _settings = settings;
        _store.Changed += () =>
        {
            bool fewer = _store.Items.Count < _count;
            _count = _store.Items.Count;
            if (IsVisible) { Refresh(); FitHeight(steady: !fewer); }
        };
        _count = _store.Items.Count;
        _store.ImageTextRead += item =>
        {
            // Only matters to a search that this image now belongs to.
            string query = SearchBox.Text.Trim();
            if (IsVisible && query.Length > 0 && item.FindInImage(query).Count > 0) Refresh();
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            Native.RoundCorners(handle);
            ApplyLook(); // glass needs the window to exist
            HwndSource.FromHwnd(handle).AddHook(OnMessage);
        };
        // Settings stay open, so a program name can be looked up elsewhere while filling them in.
        Deactivated += (_, _) => { if (!SettingsOpen && !TourOpen && !EditorOpen && !_dragging) Hide(); };
        Drag = DragWithMouse;
        _preview = new HoverPreview(this);
        Details = new DetailsTip(List);
        Qr = new QrCard(Root);
        Edge = new EdgeScroll(this, ListArea, () => Find<ScrollViewer>(List), SelectAtEdge);
        (_rowGlow, _filterGlow) = (new Glider(RowGlow), new Glider(FilterGlow));
        KindColours.Current = KindColours.Of(settings.KindColours);
        ApplyLook();
        Theme.Applied += () =>
        {
            ApplyLook();
            if (IsVisible) Refresh(); // the icon colours differ in dark and light mode
        };
        _hoverTimer.Tick += async (_, _) => await EnlargeHoveredAsync();
        IsVisibleChanged += (_, _) =>
        {
            StopHover(animate: false);
            Qr.Close();
            if (!IsVisible) Hold.Cancel();
        };
        Hold.LetGo += PasteHeld;
        Hold.CloseWanted += Hide;
        Hold.ScreenWanted += () => _ = ReadScreenAsync();
        Hold.CategoryWanted += step =>
        {
            if (!CanChoose) { Hold.Cancel(); return; }
            StopHover();
            MoveFilter(step);
        };
        Hold.RunOn += () => { if (CanChoose) MoveDown(); else Hold.Cancel(); };
        PreviewMouseWheel += (_, _) => { StopScrolling(); StopHover(); };
        PreviewMouseDown += (_, _) => { StopScrolling(); Hold.Cancel(); };
        PreviewMouseUp += (_, e) =>
        {
            // The back button of the mouse. An open list of choices has captured the mouse and only closes.
            if (e.ChangedButton != MouseButton.XButton1 || !SettingsOpen || SettingsPage.IsRecordingHotkey || Mouse.Captured != null) return;
            SettingsPage.Save();
            e.Handled = true;
        };
        SettingsPage.Done += () => ShowSettings(false);
        SettingsPage.LookChanged += ChangeLook;
        SettingsPage.TourWanted += () => ShowTour(true);
        Tour.Attach(settings, SettingsPage, List);
        Tour.LookChanged += ChangeLook;
        Tour.Done += () => ShowTour(false);
        SettingsPage.GlassChanged += ChangeGlass;
        SettingsPage.BackgroundChanged += ChangeBackground;
        SettingsPage.KindColoursChanged += ChangeKindColours;
        SettingsPage.TextChanged += ChangeText;
        ApplyText();
        _saveGlass.Tick += (_, _) => { _saveGlass.Stop(); LookChosen?.Invoke(); };
    }

    /// <summary>The user chose another look; it is already in the settings object.</summary>
    public event Action? LookChosen;

    internal void ChangeLook(AppLook look)
    {
        _settings.Look = look;
        ApplyLook();
        _thumbnails.Clear(); // the room for images differs
        Refresh();
        FitHeight();
        LookChosen?.Invoke();
    }

    internal void ChangeKindColours(string name)
    {
        _settings.KindColours = name;
        KindColours.Current = KindColours.Of(name);
        Refresh();
        LookChosen?.Invoke();
    }

    internal void ChangeText(string font, int textSize, int scale)
    {
        (_settings.Font, _settings.TextSize, _settings.Scale) = (font, textSize, scale);
        ApplyText();
        _thumbnails.Clear(); // images are drawn at another size
        Refresh();
        FitHeight();
        LookChosen?.Invoke();
    }

    private double Zoom => _settings.Scale / 100.0;

    private double FullHeight => Math.Max(260, _settings.WindowHeight);
    private double _fittedHeight;
    private int _count;
    private bool _fitting;

    /// <summary>
    /// The height the user chose is the most the window takes. With few items it ends right below the last one.
    /// While searching, <paramref name="steady"/> keeps it from shrinking, or it would jump with every letter.
    /// </summary>
    internal void FitHeight(bool steady = false)
    {
        if (WindowState != WindowState.Normal) return;
        double height = FullHeight;
        if (TourOpen) LayOut(height = TourPage.WindowHeight * Zoom);
        else if (EditorOpen) LayOut(height = EditorHeight());
        else if (!SettingsOpen)
        {
            double least = steady && SearchBox.Text.Length > 0 ? Math.Min(Height, height) : MinHeight;
            if (least == height && Height == height) return;
            // Laid out at full height first; nothing of that is drawn.
            LayOut(height);
            // From the last row itself: with headings, the list does not say how high its content is.
            double? content = List.Items.Count == 0 ? 120 : null; // room for the note that there is nothing
            if (List.ItemContainerGenerator.ContainerFromIndex(List.Items.Count - 1) is ListBoxItem last && ListArea.IsAncestorOf(last))
            {
                content = 8 + last.TranslatePoint(new Point(0, last.ActualHeight), ListArea).Y + (Find<ScrollViewer>(List)?.VerticalOffset ?? 0);
                content = Math.Max(64, content.Value); // a message has to fit in front of a single item
            }
            if (content != null) height = Math.Clamp(height - (ListArea.ActualHeight - content.Value) * Zoom, least, height);
            LayOut(height);
        }
        _fittedHeight = height;
        Root.InvalidateMeasure();
        if (Height == height) { UpdateLayout(); return; }
        Height = height;
        if (!IsVisible) return;
        UpdateLayout();
        Native.KeepOnScreen(new WindowInteropHelper(this).Handle);
        PlaceHighlightsSoon(animate: false);
    }

    /// <summary>After a bar or a note came or went. Once for several such changes, and after those to the list.</summary>
    private void FitHeightSoon()
    {
        if (_fitting || !IsVisible) return;
        _fitting = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            _fitting = false;
            if (IsVisible) FitHeight(steady: true);
        });
    }

    private void LayOut(double height)
    {
        var size = new Size(Width, height);
        Root.InvalidateMeasure();
        Root.Measure(size);
        Root.Arrange(new Rect(size));
    }

    private static double LineHeightOf(double textSize) => Math.Round(textSize * 1.35);

    private void ApplyText()
    {
        if (_settings.Font.Length > 0) FontFamily = new FontFamily(_settings.Font);
        else ClearValue(FontFamilyProperty);
        // Fonts differ in height. Here and in the settings that is fixed, or everything would move while the user tries one after the other.
        double size = _settings.TextSize, line = LineHeightOf(size);
        Resources["ItemTextSize"] = size;
        Resources["ItemLineHeight"] = line;
        Resources["ItemTextHeight"] = 2 * line + 1;
        Root.LayoutTransform = new ScaleTransform(Zoom, Zoom);
        MinWidth = 420 * Zoom; // or the filters would be cut off
        Width = Math.Max(MinWidth, _settings.WindowWidth);
        if (!IsVisible) Height = FullHeight;
        _preview.SetText(FontFamily, size * Zoom);
        (Details.Font, Details.Zoom) = (FontFamily, Zoom);
        PlaceHighlightsSoon(animate: false);
    }

    private void ApplyLook()
    {
        bool glass = ApplyGlass();
        Look.Apply(this, _settings.Look, glass);
        Look.ApplyToSearch(SearchBox, _settings.Look, glass);
        var look = Look.Of(_settings.Look);
        ShowBars();
        ListPage.Margin = new(0, -36, 0, 0); // beside the buttons above
        SearchArea.Margin = new(look.SearchInset, 8, 132, 0); // as high as the filters and the icons, and centred on the buttons
        // The search text starts exactly above the text of the items, and the icon above theirs.
        SearchBox.Padding = new(52 - look.SearchInset, 0, 10, 0);
        SearchHint.Margin = new(55 - look.SearchInset, 0, 0, 0);
        SearchGlass.Margin = new(25 - look.SearchInset, 0, 0, 0);
        if (TourOpen) Tour.ShowSample();
        PlaceHighlightsSoon(animate: false);
    }

    private bool HasPicture => _settings.Background.Length > 0 && !SystemParameters.HighContrast;

    internal void ChangeBackground(string name)
    {
        _settings.Background = name;
        ApplyLook();
        LookChosen?.Invoke();
    }

    /// <summary>Returns whether there is more than one plain colour behind the list: a picture, or what is behind the window.</summary>
    private bool ApplyGlass()
    {
        if (new WindowInteropHelper(this).Handle is not (not 0 and var handle) || HwndSource.FromHwnd(handle) is not { } source) return false;
        bool glass = _settings.Opacity < 100 && !SystemParameters.HighContrast && !HasPicture;
        bool wholeFrame = Native.SetGlass(source.Handle, glass, _settings.BlurBehind, Theme.Dark);
        // The glass reaches as far as the window's frame, so the frame has to cover everything.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0, ResizeBorderThickness = new(7), CornerRadius = new(0), UseAeroCaptionButtons = false,
            GlassFrameThickness = new(wholeFrame ? -1 : 0),
        });
        if (!wholeFrame) Native.ShrinkFrame(source.Handle);
        source.CompositionTarget!.BackgroundColor = glass ? Colors.Transparent : Colors.Black;
        ColourBackground(glass);
        ListArea.OpacityMask = glass || HasPicture ? _softEdges : null;
        return glass || HasPicture;
    }

    // On glass there is no colour to fade into, so the list itself fades. (On a solid background that would only make its text less sharp.)
    private readonly LinearGradientBrush _softEdges = new()
    {
        MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0),
        GradientStops = [new(Colors.Black, 0), new(Colors.Black, 0), new(Colors.Black, 1), new(Colors.Black, 1)],
    };

    private void SoftenEdges(double top, double bottom)
    {
        (TopEdge.Opacity, BottomEdge.Opacity) = (top, bottom);
        double height = Math.Max(60, ListArea.ActualHeight);
        _softEdges.EndPoint = new(0, height);
        var stops = _softEdges.GradientStops;
        stops[0].Color = Color.FromScRgb((float)(1 - top), 0, 0, 0);
        stops[1].Offset = 22 / height;
        stops[2].Offset = 1 - 30 / height;
        stops[3].Color = Color.FromScRgb((float)(1 - bottom), 0, 0, 0);
    }

    private void ColourBackground(bool glass)
    {
        const string solid = "SolidBackgroundFillColorBaseBrush";
        if (HasPicture) Background = Backdrop.Brush(_settings.Background, Theme.Dark);
        else if (glass && FindResource(solid) is SolidColorBrush { Color: var c })
        {
            // Light glass is tinted a little with the colour, or it turns to plain grey over something dark.
            if (!Theme.Dark) c = Theme.Mix(c, Palette.Of(_settings.Color).Picked, 0.08);
            Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(_settings.Opacity * 2.55), c.R, c.G, c.B));
        }
        else SetResourceReference(BackgroundProperty, solid);
    }

    // Dragging the slider gives dozens of values a second; only the last one needs to reach the disk.
    private readonly DispatcherTimer _saveGlass = new() { Interval = TimeSpan.FromMilliseconds(400) };

    internal void ChangeGlass(int opacity, bool blur)
    {
        bool sameKind = blur == _settings.BlurBehind && opacity < 100 == _settings.Opacity < 100;
        (_settings.Opacity, _settings.BlurBehind) = (opacity, blur);
        if (sameKind) ColourBackground(opacity < 100 && !SystemParameters.HighContrast);
        else ApplyLook();
        _saveGlass.Stop();
        _saveGlass.Start();
    }

    // ---- The highlight that slides between rows, and the one between filters.

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => PlaceHighlightsSoon(animate: true);

    /// <summary>After the layout, because new rows have no place before that.</summary>
    private void PlaceHighlightsSoon(bool animate)
    {
        if (!animate) _newRows = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            PlaceRowGlow(animate: !_newRows);
            PlaceFilterGlow();
            _newRows = false;
        });
    }

    private void OnListScrolled(object sender, ScrollChangedEventArgs e)
    {
        // The highlight belongs to its row, so it scrolls along without delay.
        if (e.VerticalChange != 0 || e.ViewportWidthChange != 0) PlaceRowGlow(animate: false);
        SoftenEdges(Math.Clamp(e.VerticalOffset / 20, 0, 1),
            Math.Clamp((e.ExtentHeight - e.ViewportHeight - e.VerticalOffset) / 20, 0, 1));
    }

    private void PlaceRowGlow(bool animate)
    {
        Rect? place = null;
        if (List.SelectedItem != null
            && List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) is ListBoxItem { IsVisible: true } row && ListArea.IsAncestorOf(row))
        {
            var start = row.TranslatePoint(new Point(), ListArea);
            double inset = 10 + Look.Of(_settings.Look).HighlightInset; // rows have a margin of 10, and 2 below
            place = new Rect(start.X + inset, start.Y, Math.Max(0, row.ActualWidth - inset - 10), Math.Max(0, row.ActualHeight - 2));
        }
        _rowGlow.MoveTo(place, animate);
    }

    private void PlaceFilterGlow()
    {
        Rect? place = null;
        if (FilterIndex >= 0 && Filters.Children[FilterIndex] is RadioButton { IsVisible: true } tab)
        {
            var start = tab.TranslatePoint(new Point(), Filters);
            place = new Rect(start.X, 0, tab.ActualWidth, tab.ActualHeight);
        }
        _filterGlow.MoveTo(place, animate: _filterGlow.Place != null);
    }

    internal Rect? HighlightedPlace => _rowGlow.Place;

    private void OnHover(object sender, MouseEventArgs e)
    {
        // The window may open right under a resting mouse. That is not a wish to see more.
        if (sender == _hovered || Native.CursorPosition() == _cursorWhenOpened) return;
        StopPreview();
        _hovered = (FrameworkElement)sender;
        if (sender is TextBlock text && !HidesText(text)) return;
        _hoverTimer.Interval = sender is TextBlock ? TextHoverTime : ImageHoverTime;
        _hoverTimer.Start();
    }

    private void OnHoverEnd(object sender, MouseEventArgs e) => StopPreview();

    internal HoverPreview Preview => _preview;

    /// <summary>Everything that opens under a resting mouse.</summary>
    internal void StopHover(bool animate = true)
    {
        Details.Close();
        StopPreview(animate);
    }

    private void StopPreview(bool animate = true)
    {
        _hoverTimer.Stop();
        _hovered = null;
        _preview.Close(animate);
    }

    private async Task EnlargeHoveredAsync()
    {
        _hoverTimer.Stop();
        if (_hovered is not { DataContext: ClipRow row }) return;
        if (_hovered is TextBlock) await _preview.ShowTextAsync(_hovered, row.ShownText!.Trim(), SearchBox.Text.Trim());
        else if (_store.LoadImage(row.Item) is { } png)
        {
            try { await _preview.ShowImageAsync(_hovered, png, row.PlacesInImage); }
            catch (Exception e) when (e is NotSupportedException or FileFormatException) { } // damaged: keep the thumbnail
        }
        Details.BringToFront(); // in case a large image took longer than the details
    }

    /// <summary>Whether the row leaves something out: cut off after two lines, or its line breaks removed.</summary>
    private static bool HidesText(TextBlock shown)
    {
        if (shown.DataContext is not ClipRow { Item.Kind: ClipKind.Text } row) return false;
        if (row.ShownText!.Trim().Contains('\n') || row.StartsLater) return true;
        var full = new TextBlock { Text = row.Preview, FontSize = shown.FontSize, FontFamily = shown.FontFamily, TextWrapping = TextWrapping.Wrap,
            LineHeight = shown.LineHeight, LineStackingStrategy = shown.LineStackingStrategy };
        full.Measure(new Size(shown.ActualWidth, double.PositiveInfinity));
        return full.DesiredSize.Height > shown.ActualHeight + 1;
    }

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // Closing the list with Alt+V hides it before Alt is let go. Windows remembers the half press, and when the
        // list opens again it takes the release for a tap on Alt, which opens a window's menu. There is none, but
        // until the next click or key Windows would keep the mouse to itself, and the highlight would be stuck.
        const int WM_SYSCOMMAND = 0x0112, SC_KEYMENU = 0xF100;
        if (msg == WM_SYSCOMMAND && ((int)wParam & 0xFFF0) == SC_KEYMENU)
        {
            handled = true;
            return 0;
        }
        const int WM_EXITSIZEMOVE = 0x0232; // the user let go of an edge
        if (msg == WM_EXITSIZEMOVE && WindowState == WindowState.Normal
            && (ActualWidth != _settings.WindowWidth || Math.Abs(ActualHeight - _fittedHeight) > 1))
        {
            _settings.WindowWidth = ActualWidth;
            // Making a short list wider or a little higher must not make its height the most the user wants.
            if (ActualHeight < _fittedHeight - 1) _settings.WindowHeight = ActualHeight;
            else if (ActualHeight > _fittedHeight + 1) _settings.WindowHeight = Math.Max(ActualHeight, _settings.WindowHeight);
            SizeChosen?.Invoke();
            _thumbnails.Clear(); // wide images may be shown larger now
            Refresh();
            FitHeight();
        }
        return 0;
    }

    private bool SettingsOpen => SettingsPage.Visibility == Visibility.Visible;

    /// <summary>Switches between the list and the settings. Leaving without Save discards the changes.</summary>
    internal bool TourOpen => Tour.Visibility == Visibility.Visible;

    /// <summary>After the first start, in the middle of the screen.</summary>
    internal void OpenTour()
    {
        Open(pasteTarget: 0);
        ShowTour(true);
        Native.CentreOnCursorMonitor(new WindowInteropHelper(this).Handle); // it is higher than the empty list
    }

    /// <summary>It counts as seen as soon as it is on the screen, so that it never comes back by itself.</summary>
    internal void ShowTour(bool show)
    {
        if (TourOpen == show) return;
        if (show)
        {
            EndEditing();
            ShowSettings(false);
            StopHover();
            StopScrolling();
            Qr.Close();
        }
        Tour.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ListPage.Visibility = Header.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        if (show) Tour.Start();
        if (IsVisible) FitHeight();
        if (!show)
        {
            SearchBox.Focus();
            PlaceHighlightsSoon(animate: false);
        }
        if (!show || _settings.TourSeen == true) return;
        _settings.TourSeen = true;
        LookChosen?.Invoke(); // saves the settings
    }

    public void ShowSettings(bool show)
    {
        if (show)
        {
            ShowTour(false);
            EndEditing();
        }
        if (SettingsButton.IsChecked != show)
        {
            SettingsButton.IsChecked = show; // comes back here through OnGearSwitched
            return;
        }
        if (show) SettingsPage.Load(_settings);
        SettingsButton.ToolTip = show ? "Back to history" : "Settings";
        SettingsPage.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ListPage.Visibility = PauseButton.Visibility = ClearButton.Visibility = ScreenButton.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Logo.Visibility = TitleText.Visibility = SettingsPage.Visibility; // the list needs no title
        if (show) SettingsPage.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        else SearchBox.Focus();
        if (IsVisible) FitHeight();
    }

    public void Open(nint pasteTarget)
    {
        if (IsVisible)
        {
            if (pasteTarget != 0) _pasteTarget = pasteTarget;
            Activate();
            return;
        }
        _pasteTarget = pasteTarget;
        WindowState = WindowState.Normal; // Win+Up may have maximised it
        (Width, Height) = (Math.Max(MinWidth, _settings.WindowWidth), FullHeight);
        Native.CentreOnCursorMonitor(new WindowInteropHelper(this).EnsureHandle());
        Prepare();
        FitHeight();
        Native.CentreOnCursorMonitor(new WindowInteropHelper(this).Handle); // again, for the new height
        LastCursor = _cursorWhenOpened = Native.CursorPosition();
        AnimateIn();
        Show();
        Activate();
        SearchBox.Focus();
    }

    internal void Prepare()
    {
        ShowTour(false);
        EndEditing();
        ShowSettings(false);
        EndUndo();
        EndNaming();
        EndClearing();
        ClearPicks();
        SearchBox.Clear();
        List.SelectedIndex = -1;
        ((RadioButton)Filters.Children[0]).IsChecked = true;
        PickPaste.Content = EnterLabel.Text = _pasteTarget != 0 ? "Paste" : "Copy";
        ShowPauseState();
        Refresh();
    }

    private void ShowPauseState()
    {
        PausedNote.Visibility = _settings.Paused ? Visibility.Visible : Visibility.Collapsed;
        FitHeightSoon();
        PauseButton.Content = _settings.Paused ? "\uE768" : "\uE769";
        string label = _settings.Paused ? "Resume recording" : "Pause recording";
        PauseButton.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(PauseButton, label);
    }

    private void AnimateIn()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var time = TimeSpan.FromMilliseconds(140);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, time) { EasingFunction = ease });
    }

    private int FilterIndex => Filters.Children.OfType<RadioButton>().ToList().FindIndex(r => r.IsChecked == true);

    private bool PassesFilter(ClipItem item) => FilterIndex switch
    {
        1 => item.Kind == ClipKind.Text, // links too
        2 => item.Link != null,
        3 => item.Kind == ClipKind.Image,
        4 => item.Kind == ClipKind.Files, // folders too
        5 => item.IsFolder,
        6 => item.Pinned,
        _ => true,
    };

    /// <summary>The width without the margins and the icon. An image item is as high as four items with one line of text (4 × 40, less 12 around the image).</summary>
    private Size RoomForImages => new((ActualWidth > 0 ? ActualWidth : Width) / Zoom - 80, 148);

    private void Refresh()
    {
        var selected = (List.SelectedItem as ClipRow)?.Item;
        int index = List.SelectedIndex;
        bool stress = Look.Of(_settings.Look).StressesNames;
        var rows = _store.Search(SearchBox.Text, _settings.HideSecrets).Where(PassesFilter).Select(item => new ClipRow(item, SearchBox.Text.Trim(), _thumbnails, VisualTreeHelper.GetDpi(this).DpiScaleX * Zoom, RoomForImages, stress, _settings.HideSecrets)).ToList();
        _picked.RemoveAll(i => !_store.Items.Contains(i));
        ShowPicks(rows);
        bool byDay = Look.Of(_settings.Look).ByDay;
        if (byDay)
        {
            // Restoring a deleted item can leave the times out of order, and a group must be in one piece.
            var order = rows.Select(r => r.Day).Distinct().ToList();
            rows = [.. rows.OrderBy(r => order.IndexOf(r.Day))];
        }
        StopScrolling();
        StopHover(animate: false); // the thumbnail it belongs to is about to be replaced
        _newRows = true;
        List.ItemsSource = rows;
        // The list keeps its grouping when it gets new rows. A second one would nest the headings.
        if (!byDay) List.Items.GroupDescriptions.Clear();
        else if (List.Items.GroupDescriptions.Count == 0) List.Items.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ClipRow.Day)));
        int same = rows.FindIndex(r => r.Item == selected);
        Select(same >= 0 ? same : index);
        SearchHint.Text = $"Search {_store.Items.Count} items";
        EmptyNote.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = _store.Items.Count == 0 ? "Copy something and it will show up here"
            : SearchBox.Text.Trim().Length > 0 ? "No matches" : "Nothing here yet";
    }

    private void Select(int index)
    {
        StopScrolling();
        if (List.Items.Count == 0) return;
        List.SelectedIndex = Math.Clamp(index, 0, List.Items.Count - 1);
        List.ScrollIntoView(List.SelectedItem);
        // Not only to the first row, but also to the heading above it.
        if (List.SelectedIndex == 0 && VisualTreeHelper.GetChildrenCount(List) > 0) Find<ScrollViewer>(List)?.ScrollToTop();
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        }
        return null;
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EndNaming();
        List.SelectedIndex = -1; // a new search starts at the first match
        Refresh();
        if (IsVisible) FitHeight(steady: true);
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        EndNaming();
        List.SelectedIndex = -1;
        Refresh();
        if (IsVisible) FitHeight(steady: true);
        PlaceHighlightsSoon(animate: false); // from one empty filter to another, nothing else would
    }

    private void MoveFilter(int step)
    {
        int count = Filters.Children.Count;
        ((RadioButton)Filters.Children[(FilterIndex + step + count) % count]).IsChecked = true;
    }

    private void OnPauseClick(object sender, RoutedEventArgs e)
    {
        PauseToggled?.Invoke();
        ShowPauseState();
    }

    private void OnGearSwitched(object sender, RoutedEventArgs e) => ShowSettings(SettingsButton.IsChecked == true);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        StopHover();
        if (Hold.IsChoosing && HandleWhileHeld(e.Key == Key.System ? e.SystemKey : e.Key))
        {
            e.Handled = true;
            return;
        }
        if (Qr.IsOpen)
        {
            Qr.Close();
            e.Handled = e.Key is Key.Escape or Key.Enter;
            if (e.Handled) return;
        }
        if (EditorOpen)
        {
            bool paste = e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control;
            e.Handled = paste || (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None);
            if (paste && !e.IsRepeat) PasteEdited();
            else if (e.Handled && !paste) EndEditing();
            return;
        }
        if (TourOpen)
        {
            if (Tour.Recorder?.IsRecording == true || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
            ShowTour(false);
            e.Handled = true;
            return;
        }
        if (SettingsOpen)
        {
            if (Keyboard.FocusedElement is ComboBoxItem) return; // an open list of choices gets its own keys
            if (SettingsPage.IsRecordingHotkey || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
            ShowSettings(false);
            e.Handled = true;
            return;
        }
        if (_clearing)
        {
            // Typing goes on with the search instead.
            if (e.Key is Key.Enter or Key.Escape) e.Handled = true;
            if (e.Key == Key.Enter && !e.IsRepeat) ClearAll();
            else if (e.Key is not (Key.Enter or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.System)) EndClearing();
            if (e.Handled) return;
        }
        if (_naming != null)
        {
            e.Handled = e.Key is Key.Enter or Key.Escape or Key.Tab;
            if (e.Key == Key.Enter && !e.IsRepeat) SaveName();
            else if (e.Key == Key.Escape) EndNaming();
            return;
        }
        var item = (List.SelectedItem as ClipRow)?.Item;
        bool cursorAtEnd = SearchBox.SelectionLength == 0 && SearchBox.CaretIndex == SearchBox.Text.Length;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape when _picked.Count > 0: ClearPicks(); break;
            case Key.Escape: Hide(); break;
            case Key.Down: Select(List.SelectedIndex + 1); break;
            case Key.Up: Select(List.SelectedIndex - 1); break;
            case Key.PageDown: Select(List.SelectedIndex + 6); break;
            case Key.PageUp: Select(List.SelectedIndex - 6); break;
            case Key.Enter when _picked.Count > 0 && !e.IsRepeat: PastePicked(); break;
            case Key.Space when item != null && Keyboard.Modifiers == ModifierKeys.Control: TogglePick(item); break;
            case Key.N when item != null && Keyboard.Modifiers == ModifierKeys.Control: StartNaming(item); break;
            case Key.Enter when item != null && !e.IsRepeat:
                PasteRequested?.Invoke([item], Keyboard.Modifiers == ModifierKeys.Shift, _pasteTarget);
                break;
            case Key.Tab when (Keyboard.Modifiers & ~(ModifierKeys.Shift | ModifierKeys.Control)) == 0: // with Ctrl as in browsers
                MoveFilter(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                break;
            case Key.System when e.SystemKey == Key.S && Keyboard.Modifiers == ModifierKeys.Alt: if (!e.IsRepeat) _ = ReadScreenAsync(); break;
            case Key.K when item != null && Keyboard.Modifiers == ModifierKeys.Control: _ = KeepOnScreenAsync(item); break;
            case Key.O when item != null && Keyboard.Modifiers == ModifierKeys.Control: OpenItem(item); break;
            case Key.E when item != null && CanEdit(item) && Keyboard.Modifiers == ModifierKeys.Control: StartEditing(item); break;
            case Key.H when item?.Kind == ClipKind.Text && Keyboard.Modifiers == ModifierKeys.Control: ToggleHidden(item); break;
            case Key.P when item != null && Keyboard.Modifiers == ModifierKeys.Control: _store.TogglePin(item); break;
            // In the middle of the search text, Delete edits the text as usual.
            case Key.Delete when item != null && cursorAtEnd && !e.IsRepeat: Delete(item); break;
            case Key.Z when _removed.Count > 0 && Keyboard.Modifiers == ModifierKeys.Control: Undo(); break;
            case Key.F2 when !e.IsRepeat:
                ChangeLook(Look.Next(_settings.Look));
                ShowToast($"Look: {Look.Of(_settings.Look).Name}");
                break;
            case Key.OemPlus or Key.Add when Keyboard.Modifiers.HasFlag(ModifierKeys.Control): Resize(Settings.NextScale(_settings.Scale, 1)); break;
            case Key.OemMinus or Key.Subtract when Keyboard.Modifiers == ModifierKeys.Control: Resize(Settings.NextScale(_settings.Scale, -1)); break;
            case Key.D0 or Key.NumPad0 when Keyboard.Modifiers == ModifierKeys.Control: Resize(100); break;
            case Key.Apps when item != null: OpenMenu(item, atMouse: false); break;
            default: e.Handled = false; break;
        }
    }

    // ---- Holding Alt and pressing the other key again, see HoldToChoose

    internal HoldToChoose Hold { get; }

    /// <summary>Also in an empty category: the next one may have items.</summary>
    internal bool CanChoose => IsVisible && !SettingsOpen && !TourOpen && !EditorOpen && !Qr.IsOpen
        && !_clearing && _naming == null && _picked.Count == 0;

    /// <summary>Returns false if the keys should close the list as usual.</summary>
    internal bool MoveDownWhileHeld(int time)
    {
        if (!CanChoose || !Hold.PressAgain(time)) return false;
        MoveDown();
        return true;
    }

    private void MoveDown()
    {
        StopHover();
        if (List.SelectedIndex < List.Items.Count - 1) Select(List.SelectedIndex + 1);
    }

    private void PasteHeld()
    {
        if (CanChoose && List.SelectedItem is ClipRow row) PasteRequested?.Invoke([row.Item], false, _pasteTarget);
    }

    /// <summary>The arrows work meanwhile too. Any other key means that the user wants something else.</summary>
    private bool HandleWhileHeld(Key key)
    {
        if (key is Key.Up or Key.Down)
        {
            Select(List.SelectedIndex + (key == Key.Down ? 1 : -1));
            return true;
        }
        bool isHeld = key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
        if (!isHeld && key != _settings.HotkeyKey) Hold.Cancel();
        return false;
    }

    private void Resize(int scale)
    {
        ChangeText(_settings.Font, _settings.TextSize, scale);
        ShowToast($"Size: {scale} %");
    }

    /// <summary>
    /// The highlight follows the mouse. WPF also reports a move when the list opens or scrolls under a
    /// resting mouse; that must not take the highlight away from the keyboard.
    /// </summary>
    private void OnItemMouseMove(object sender, MouseEventArgs e)
    {
        if (DragIfFarEnough(e)) return;
        var cursor = Native.CursorPosition();
        if (cursor == LastCursor) return;
        double down = _justEntered ? 0 : cursor.Y - LastCursor.Y; // the last position was before it left
        _justEntered = false;
        LastCursor = cursor;
        var item = (ListBoxItem)sender;
        item.IsSelected = true;
        if (down != 0) _lastDown = down;
        if (down != 0) Reveal(item, upwards: down < 0);
        Underline(LinkTextAt(item, e.GetPosition));
        bool onButton = e.OriginalSource is DependencyObject source && IsInsideButton(source); // those explain themselves
        Details.MouseMoved(onButton ? null : item.DataContext as ClipRow, cursor,
            onImage: e.OriginalSource is Border { Background: ImageBrush }); // not beside it, where nothing is enlarged
    }

    private readonly SmoothScroll _scroll = new();
    internal EdgeScroll Edge { get; }
    private double _lastDown;

    private void StopScrolling()
    {
        _scroll.Stop();
        Edge.Stop();
    }

    private bool _justEntered;
    private void OnListEntered(object sender, MouseEventArgs e) => _justEntered = true;

    private void OnListLeft(object sender, MouseEventArgs e) => ListLeft();

    /// <summary>The mouse went on beyond the list, so the list goes on too, see <see cref="EdgeScroll"/>.</summary>
    internal void ListLeft()
    {
        var cursor = Edge.Cursor();
        if (_dragging || !IsActive && !Edge.IsTested || SettingsOpen || TourOpen || EditorOpen || Edge.SideOf(cursor) is not { } side) return;
        double down = cursor.Y - LastCursor.Y;
        if (Math.Abs(down) < 1) down = _lastDown;
        // Out at the top or the bottom, or at a side shortly after the list moved.
        bool justMoved = _scroll.LastUsed is { IsRunning: true } used && used.Elapsed < TimeSpan.FromSeconds(1);
        if (down != 0 && (side == Math.Sign(down) || side == 0 && justMoved))
        {
            StopHover();
            _scroll.Stop();
            Edge.Start(Math.Sign(down));
        }
    }

    /// <summary>The highlight stays in view: on the row next to the edge the list moves towards.</summary>
    private void SelectAtEdge(int direction)
    {
        double y = direction < 0 ? 30 : ListArea.ActualHeight - 38;
        for (var hit = List.InputHitTest(ListArea.TranslatePoint(new Point(40, y), List)) as DependencyObject; hit != null;
             hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit))
            if (hit is ListBoxItem row) { row.IsSelected = true; return; }
    }

    /// <summary>
    /// A row that is cut off at the edge the mouse moves towards glides into view. It stops a little before the edge,
    /// so that the next row can be reached the same way.
    /// </summary>
    internal void Reveal(ListBoxItem row, bool upwards)
    {
        const double topRoom = 22, bottomRoom = 30; // where the list fades out
        if (Find<ScrollViewer>(List) is not { ScrollableHeight: > 0 } scroller || !ListArea.IsAncestorOf(row)) return;
        double top = row.TranslatePoint(new Point(), ListArea).Y, bottom = top + row.ActualHeight;
        int index = List.ItemContainerGenerator.IndexFromContainer(row);
        if (upwards && top < topRoom)
            _scroll.To(scroller, index == 0 ? 0 : scroller.VerticalOffset + top - topRoom); // at the first row, its heading too
        else if (!upwards && bottom > ListArea.ActualHeight - bottomRoom)
            _scroll.To(scroller, index == List.Items.Count - 1 ? scroller.ScrollableHeight : scroller.VerticalOffset + bottom - ListArea.ActualHeight + bottomRoom);
    }

    private void OnItemMouseLeave(object sender, MouseEventArgs e)
    {
        Details.Close();
        Underline(null);
    }

    /// <summary>The text of an item that is a link, if the point (relative to that text) is on its letters and not beside them.</summary>
    internal static TextBlock? LinkTextAt(ListBoxItem item, Func<IInputElement, Point> position)
    {
        if (item.DataContext is not ClipRow { Link: not null } || FindText(item) is not { } text) return null;
        return text.InputHitTest(position(text)) is Run ? text : null;
    }

    private static TextBlock? FindText(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock text && Highlight.GetContent(text) != null) return text;
            if (FindText(child) is { } deeper) return deeper;
        }
        return null;
    }

    // A link is underlined while the mouse is on its letters: a click opens it there.
    private TextBlock? _underlined;

    internal void Underline(TextBlock? text)
    {
        if (text == _underlined) return;
        foreach (var run in _underlined?.Inlines.ToList() ?? []) run.TextDecorations = null;
        foreach (var run in text?.Inlines.ToList() ?? []) run.TextDecorations = TextDecorations.Underline;
        _underlined = text;
    }

    internal void ClickItem(ClipRow row, bool onLinkText)
    {
        if (onLinkText && row.Link is { } link && Keyboard.Modifiers == ModifierKeys.None) OpenLink(link);
        else PasteRequested?.Invoke([row.Item], Keyboard.Modifiers == ModifierKeys.Shift, _pasteTarget);
    }

    private void OnItemClick(object sender, MouseButtonEventArgs e)
    {
        bool pressed = _pressed != null;
        _pressed = null;
        if (!pressed || e.OriginalSource is DependencyObject source && IsInsideButton(source)) return;
        var item = (ListBoxItem)sender;
        if (item.DataContext is not ClipRow row) return;
        if (Keyboard.Modifiers == ModifierKeys.Control) TogglePick(row.Item);
        else ClickItem(row, LinkTextAt(item, e.GetPosition) != null);
    }

    private static bool IsInsideButton(DependencyObject? element)
    {
        while (element is not null and not ListBoxItem)
        {
            if (element is Button) return true;
            // Over text the source is a piece of the text, which is not a visual.
            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }
        return false;
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is ClipRow row) _store.TogglePin(row.Item);
    }

    private void OnKeepClick(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is ClipRow row) _ = KeepOnScreenAsync(row.Item);
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is ClipRow row) OpenItem(row.Item);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is ClipRow row) Delete(row.Item);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 hides the window. (App.Shutdown ignores this cancel.)
        e.Cancel = true;
        Hide();
        base.OnClosing(e);
    }
}

/// <summary>How one item is shown in the list.</summary>
public sealed class ClipRow(ClipItem item, string query = "", SharpThumbnails? thumbnails = null, double dpi = 1,
    Size? roomForImage = null, bool stressName = false, bool hideSecrets = true) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private readonly Size _room = roomForImage ?? new(400, 148);

    public ClipItem Item => item;

    /// <summary>The text without what is covered, see <see cref="Secrets"/>.</summary>
    public string? ShownText { get; } = item.ShownText(hideSecrets);
    private readonly string? _coveredKind = item.CoveredKind(hideSecrets);
    /// <summary>The address of a link that can be seen.</summary>
    public Uri? Link => _coveredKind == null ? item.Link : null;

    private readonly ContentKind _kind = item.CoveredKind(hideSecrets) != null ? ContentKind.Hidden : ContentKind.Of(item);
    public string Glyph => _kind.Glyph;
    public string KindLabel => _coveredKind ?? ContentKind.Describe(item);
    public string SpokenName => (PickNumber > 0 ? $"Picked {PickNumber}, " : "") + (item.Name == null ? "" : item.Name + ", ") + $"{KindLabel}: {Preview}";

    private int _pickNumber;
    /// <summary>Its turn when several items are pasted together, or 0.</summary>
    public int PickNumber
    {
        get => _pickNumber;
        set
        {
            if (value == _pickNumber) return;
            _pickNumber = value;
            foreach (var name in new[] { nameof(PickNumber), nameof(PickVisibility), nameof(SpokenName) }) PropertyChanged?.Invoke(this, new(name));
        }
    }
    public Visibility PickVisibility => PickNumber > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility NameVisibility => item.Name != null && item.Kind != ClipKind.Image ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>An image has no line of text for the name, so it lies on the picture.</summary>
    public Visibility NameOnImageVisibility => item.Name != null && item.Kind == ClipKind.Image ? Visibility.Visible : Visibility.Collapsed;
    public Brush KindBrush => SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(KindColours.Current.Icon(_kind, Theme.Dark));
    /// <summary>A light tint of the same colour, behind the icon.</summary>
    public Brush KindBackground => SystemParameters.HighContrast ? Brushes.Transparent
        : new SolidColorBrush(KindColours.Current.Icon(_kind, Theme.Dark)) { Opacity = 0.16 };
    /// <summary>The full colour, behind the icon of the highlighted item, and the icon on it.</summary>
    public Brush KindArea => SystemParameters.HighContrast ? SystemColors.HighlightBrush : new SolidColorBrush(KindColours.Current.Area(_kind));
    public Brush KindInk => SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : new SolidColorBrush(Palette.TextOn(KindColours.Current.Area(_kind)));
    /// <summary>The heading above it when the list is grouped by day.</summary>
    public string Day { get; } = item.NameRank(query) < 2 ? "By name" : Look.DayOf(item.LastUsedUtc.ToLocalTime(), DateTime.Now);
    public bool CanKeep => PopupWindow.CanKeep(item, hideSecrets);
    public string OpenLabel => PopupWindow.OpenLabel(item);
    public string PinGlyph => item.Pinned ? "\uE841" : "\uE718";
    public string PinLabel => item.Pinned ? "Unpin" : "Pin";

    public MarkedText MarkedPreview => new(Preview, query, stressName ? NameIn(Preview) : null);

    /// <summary>Where the website of a link or the name of a file is, without its extension; null for anything else.</summary>
    private (int, int)? NameIn(string shown)
    {
        if (item is { Kind: ClipKind.Files, Files.Count: 1 })
        {
            int length = item.IsFolder ? shown.Length : Path.GetFileNameWithoutExtension(shown).Length;
            return length == 0 ? null : (0, length); // ".gitignore" is all extension
        }
        if (Link is not { Host.Length: > 0 } link || StartsLater) return null;
        // What stands before an @ can pretend to be the website.
        int from = link.UserInfo.Length > 0 ? shown.IndexOf('@') + 1 : 0;
        int start = shown.IndexOf(link.Host, from, StringComparison.OrdinalIgnoreCase);
        return start < 0 ? null : (start, link.Host.Length);
    }

    /// <summary>Nearly every link starts with https://, so it says nothing. It stays if the user searches for it.</summary>
    private string WithoutScheme(string text)
    {
        const string scheme = "https://";
        return stressName && Link is { Host.Length: > 0 } && text.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)
            && !(MarkedText.Find(text, query) is { } match && match.Start < scheme.Length) ? text[scheme.Length..] : text;
    }

    /// <summary>The searched words are so far into the text that the row starts shortly before them.</summary>
    public bool StartsLater => _start.Value > 0;
    private readonly Lazy<int> _start = new(() =>
        MarkedText.Find(item.ShownText(hideSecrets) ?? "", query) is { } match && match.Start > (item.Link != null ? 30 : 70) ? match.Start : 0);

    /// <summary>A link takes one line: the rest of a long one is seldom worth reading, and rows of one height are easier to scan.</summary>
    public TextWrapping Wrapping => item.Link != null ? TextWrapping.NoWrap : TextWrapping.Wrap;

    /// <summary>Where the searched words are in the image, to mark them there.</summary>
    public IReadOnlyList<Rect> PlacesInImage => _places ??= item.FindInImage(query);
    private IReadOnlyList<Rect>? _places;
    public double ImageAspect => (double)Math.Max(1, item.Width) / Math.Max(1, item.Height);

    private string? _preview;
    public string Preview => _preview ??= BuildPreview();
    private string BuildPreview() => item.Kind switch
    {
        ClipKind.Image => $"{item.Width} × {item.Height}",
        ClipKind.Files => string.Join(", ", item.Files.Take(20).Select(NameOf)),
        _ => WithoutScheme(OnOneLine(MarkedText.StartingNear(ShownText!, _start.Value, before: item.Link != null ? 12 : 30))),
    };

    private static string OnOneLine(string text) => string.Join(' ', text[..Math.Min(text.Length, 2000)]
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>What the list leaves out; the right-click menu shows it.</summary>
    public string Detail
    {
        get
        {
            var parts = new List<string>();
            if (item.Kind == ClipKind.Image) parts.Add(Preview);
            if (item.SourceApp != null) parts.Add(item.SourceApp);
            parts.Add(Age(DateTime.UtcNow - item.LastUsedUtc));
            if (item.Files.Count == 1) parts.Add(item.Files[0]); // last, because a long path gets cut off
            return KindLabel + "  ·  " + string.Join("  ·  ", parts);
        }
    }

    /// <summary>The same with more room: a name and a value for each line.</summary>
    public IEnumerable<(string Name, string Value)> Details
    {
        get
        {
            if (item.Name != null) yield return ("Name", item.Name);
            yield return ("Kind", KindLabel);
            // Folders can have a dot in their name too, but that is no extension.
            var extensions = item.IsFolder ? [] : item.Files.Select(f => Path.GetExtension(f).ToLowerInvariant()).Where(e => e.Length > 1).Distinct().ToList();
            if (extensions.Count > 0)
                yield return (extensions.Count == 1 ? "Extension" : "Extensions", string.Join(", ", extensions.Take(6)) + (extensions.Count > 6 ? "…" : ""));
            if (item.Kind == ClipKind.Image) yield return ("Size", $"{Preview} pixels");
            if (item.Text is { } text && _coveredKind == null)
            {
                int lines = text.Trim().Count(c => c == '\n') + 1;
                yield return ("Length", $"{text.Length:N0} character{(text.Length == 1 ? "" : "s")}{(lines > 1 ? $", {lines:N0} lines" : "")}");
            }
            if (item.IsCovered(hideSecrets)) yield return ("Hidden", "pasted in full; right-click to show it");
            if (Link != null) yield return ("Click", "the text to open it, beside the text to copy it");
            if (item.SourceApp != null) yield return ("From", item.SourceApp);
            var used = item.LastUsedUtc.ToLocalTime();
            var age = DateTime.UtcNow - item.LastUsedUtc;
            int days = (int)age.TotalDays; // full days, as for deleting unused items
            yield return ("Last used", days == 0 ? $"{Age(age)} ({used:t})" : $"{days:N0} day{(days == 1 ? "" : "s")} ago ({used:g})");
            if (item.Files.Count == 0) yield break;
            const int most = 4;
            string more = item.Files.Count > most ? $"\nand {item.Files.Count - most} more" : "";
            yield return (item.Files.Count == 1 ? "Place" : "Places", string.Join('\n', item.Files.Take(most)) + more);
        }
    }

    /// <summary>The stored one is small and looks soft; asking for it also fetches a sharp one.</summary>
    public BitmapSource? Thumbnail
    {
        get
        {
            if (item.Thumbnail == null) return null;
            if (thumbnails?.Find(item) is { } sharp) return sharp;
            _ = thumbnails?.LoadAsync(item, (int)Math.Ceiling(ThumbnailWidth * dpi),
                () => PropertyChanged?.Invoke(this, new(nameof(Thumbnail))));
            return ClipboardFormats.DecodePng(new MemoryStream(item.Thumbnail));
        }
    }
    /// <summary>A picture needs no title; its size is in the line below.</summary>
    public Visibility TitleVisibility => item.Kind == ClipKind.Image ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ThumbnailVisibility => item.Thumbnail == null ? Visibility.Collapsed : Visibility.Visible;

    private double ThumbnailScale =>
        Math.Min(1, Math.Min(_room.Width / Math.Max(1, item.Width), _room.Height / Math.Max(1, item.Height)));
    public double ThumbnailWidth => Math.Max(16, item.Width * ThumbnailScale);
    public double ThumbnailHeight => Math.Max(16, item.Height * ThumbnailScale);

    /// <summary>The colour itself when the text is a hex colour.</summary>
    public Brush? Swatch => _coveredKind == null && item.HexColour is { } hex ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) : null;
    public Visibility SwatchVisibility => Swatch == null ? Visibility.Collapsed : Visibility.Visible;

    private static string NameOf(string path) =>
        Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path; // "C:\" has no name

    private string Age(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => $"{(int)age.TotalMinutes} min ago",
        { TotalDays: < 1 } => $"{(int)age.TotalHours} h ago",
        _ => item.LastUsedUtc.ToLocalTime().ToString("d"),
    };
}
