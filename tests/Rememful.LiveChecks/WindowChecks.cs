using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rememful.LiveChecks;

/// <summary>Shows the list window inside this process, to reach the hover preview, the menu and undo.</summary>
internal sealed class WindowChecks(string dir, bool onScreen)
{
    private readonly HistoryStore _store = new(Path.Combine(dir, "window"), persist: false, maxItems: 300);
    private PopupWindow _list = null!;
    private ClipItem _image = null!, _link = null!, _long = null!;

    public async Task RunAsync()
    {
        Console.WriteLine("The list window:");
        // A plain white background of our own, so screen pixels can be judged.
        var background = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = Brushes.White,
            Left = SystemParameters.WorkArea.Left, Top = SystemParameters.WorkArea.Top,
            Width = SystemParameters.WorkArea.Width, Height = SystemParameters.WorkArea.Height,
            Topmost = true, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
        };
        if (onScreen) background.Show();

        var (image, png) = new Capture(null, PictureOfText()).Encode();
        _store.Add(ClipItem.FromText("short"));
        _link = _store.Add(ClipItem.FromText("https://example.com/"));
        _long = _store.Add(ClipItem.FromText("first line\nsecond line\n" + string.Concat(Enumerable.Repeat("long text ", 80))));
        _image = _store.Add(image, png);
        _list = new PopupWindow(_store, new Settings(), new HoldToChoose(keys => keys == ModifierKeys.Shift ? _shift : _held, _ => _keyHeld))
        {
            ShowActivated = false, WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        if (!onScreen)
        {
            Screen.StopIfFocused();
            Screen.MakeInvisible(_list);
            Screen.MakeInvisible(Preview.Window);
            _list.Qr.Card.Opacity = 0;
            _list.Details.Card.Opacity = 0; // its window only exists while it is open
        }
        _list.Prepare();
        _list.Show();
        await Task.Delay(500);

        CheckAccentLine();
        HighlightFollowsMouse();
        MouseOverText();
        await DetailsAsync();
        await LooksAsync();
        LinksAndFoldersHaveTheirOwnFilters();
        await TheColourStaysBehindTheFilterAsync();
        FiltersFit();
        ShowsLastUpdate();
        await FitsItsItemsAsync();
        await RevealsAsync();
        await FontsAsync();
        await SizesAsync();
        await GlassAsync();
        await BackgroundsAsync();
        await KindColoursAsync();
        await PastesWhenLetGoAsync();
        BackButtonOfTheMouseSaves();
        ChoosesWhenUnusedItemsGo();
        await PreviewAsync();
        await PreviewAlwaysClosesAsync();
        ColourWheel();
        await TourAsync();
        await EditsAsync();
        await HidesSecretsAsync();
        await MenuAndUndoAsync();
        await OpensAsync();
        await KeepsOnScreenAsync();
        await DrawsOnImagesAsync();
        await ReadsTheScreenAsync();
        await LongLinksAsync();
        OpensInTheCentre();
        DragsOut();
        CleansLinks();
        PicksSeveral();
        NamesItems();
        await TextFromImageAsync();
        await ShrinksAsync();
        ClearsAll(); // last, as little is left after it
        await FitsWhatIsLeftAsync();
        _list.Hide();
        background.Close();
    }

    // ---- Finding rows and moving a simulated mouse. The real pointer is left alone.

    private static IEnumerable<DependencyObject> Inside(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var deeper in Inside(child)) yield return deeper;
        }
    }

    private FrameworkElement Thumbnail =>
        Inside(_list).OfType<Border>().First(b => b is { Background: ImageBrush, IsVisible: true, DataContext: ClipRow });

    private FrameworkElement TextOf(string start) => Inside(_list).OfType<TextBlock>()
        .First(t => t.DataContext is ClipRow { Item.Kind: ClipKind.Text } row
            && Highlight.GetContent(t)?.Text == row.Preview && row.Preview.StartsWith(start));

    private static void Raise(UIElement element, RoutedEvent mouseEvent) => element.RaiseEvent(
        new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = mouseEvent });
    private static void Enter(UIElement element) => Raise(element, Mouse.MouseEnterEvent);
    private static void Leave(UIElement element) => Raise(element, Mouse.MouseLeaveEvent);

    private HoverPreview Preview => _list.Preview;

    private async Task OpenImageAsync()
    {
        Enter(Thumbnail);
        await Check.Until(() => Preview.IsOpen, 3000);
        await Task.Delay(800);
    }

    // ---- Checks

    /// <summary>.NET 10 renamed the brush for this line, and it quietly turned Windows blue.</summary>
    private void CheckAccentLine()
    {
        var box = (TextBox)_list.FindName("SearchBox");
        box.Focus();
        box.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)_list.ActualWidth, (int)_list.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(_list);
        var area = (Grid)_list.FindName("SearchArea");
        var line = area.TranslatePoint(new Point(area.ActualWidth / 2, area.ActualHeight + 5), _list);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect((int)line.X, (int)line.Y, 1, 1), pixel, 4, 0);
        var accent = Palette.Of(Palette.Default).Accent(dark: true);
        int difference = Math.Abs(pixel[2] - accent.R) + Math.Abs(pixel[1] - accent.G) + Math.Abs(pixel[0] - accent.B);
        Check.That(difference < 60, $"the line under the search box has the theme's colour ({accent}, got #{pixel[2]:X2}{pixel[1]:X2}{pixel[0]:X2})");
    }

    private async Task PreviewAsync()
    {
        Enter(Thumbnail);
        await Task.Delay(200);
        Leave(Thumbnail);
        Check.That(!await Check.Until(() => Preview.IsOpen, 700), "passing over an image does not enlarge it");

        await OpenImageAsync();
        double zoom = Preview.Card.ActualWidth / Thumbnail.ActualWidth;
        Check.That(zoom is > 2 and <= 6.76, $"resting on an image enlarges it ({zoom:0.0} times)");
        if (onScreen) Check.Same(Screen.HandleOf(_list), Screen.WindowAt(Thumbnail.PointToScreen(new Point(20, 20))),
            "the mouse reaches the list through the image");

        Point corner = Preview.Window.PointToScreen(new Point(4, 4));
        void IsSeeThrough(string what) { if (onScreen) Check.That(IsWhite(corner), what); }
        if (!onScreen) Check.That(!Screen.IsShown(_list) && !Screen.IsShown(Preview.Window), "these checks are invisible");
        IsSeeThrough("the area around the image is see-through");
        Theme.Apply(Application.Current, AppTheme.Dark, Palette.Default);
        await Task.Delay(300);
        IsSeeThrough("it stays see-through after a theme change");
        const int WM_SETTINGCHANGE = 0x1A, WM_THEMECHANGED = 0x31A;
        Screen.Send(Screen.HandleOf(Preview.Window), WM_SETTINGCHANGE);
        Screen.Send(Screen.HandleOf(Preview.Window), WM_THEMECHANGED);
        await Task.Delay(300);
        IsSeeThrough("it stays see-through when Windows changes its theme");
        Leave(Thumbnail);
        await Task.Delay(700);

        Enter(TextOf("short"));
        Check.That(!await Check.Until(() => Preview.IsOpen, 1200), "a text that is fully visible gets no preview");
        Leave(TextOf("short"));
        Enter(TextOf("first line"));
        Check.That(await Check.Until(() => Preview.IsOpen, 2000), "resting on a cut-off text shows all of it");
        await Task.Delay(800);
        double left = Preview.Card.PointToScreen(new Point()).X, listLeft = _list.PointToScreen(new Point()).X;
        Check.That(left >= listLeft + _list.ActualWidth || left + Preview.Card.ActualWidth <= listLeft, "beside the list, not over it");
        Leave(TextOf("first line"));
        await Task.Delay(700);
        await SearchedWordIsMarkedAsync();
    }

    private void HighlightFollowsMouse()
    {
        var list = (ListBox)_list.FindName("List");
        void Move(int index)
        {
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index);
            Raise(row, Mouse.PreviewMouseMoveEvent);
        }
        list.SelectedIndex = 0;
        _list.LastCursor = new Point(double.NaN, double.NaN); // as if the mouse had just moved
        Move(1);
        Check.Same(1, list.SelectedIndex, "the highlight follows the mouse");
        _list.LastCursor = Native.CursorPosition();
        Move(0);
        Check.Same(1, list.SelectedIndex, "a resting mouse does not take the highlight");
    }

    /// <summary>Over text, WPF names a piece of the text as the source of a mouse event, not the text block.</summary>
    private void MouseOverText()
    {
        var text = (TextBlock)TextOf("https");
        var source = text.InputHitTest(new Point(8, text.ActualHeight / 2));
        Check.That(source is System.Windows.Documents.Run, $"the mouse finds the text itself ({source?.GetType().Name})");
        _list.LastCursor = new Point(double.NaN, double.NaN);
        source!.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.PreviewMouseMoveEvent });
        var list = (ListBox)_list.FindName("List");
        Check.Same(_link, ((ClipRow)list.SelectedItem).Item, "moving over the text of an item selects it");

        var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem);
        double middle = text.ActualHeight / 2;
        var on = PopupWindow.LinkTextAt(row, _ => new Point(8, middle));
        Check.That(on == text && PopupWindow.LinkTextAt(row, _ => new Point(text.ActualWidth - 40, middle)) == null
            && PopupWindow.LinkTextAt(row, _ => new Point(-20, middle)) == null, "only the letters of a link count as the link");
        _list.Underline(on);
        Check.That(text.Inlines.All(i => i.TextDecorations.Count > 0), "a link is underlined under the mouse");
        _list.Underline(null);
        Check.That(text.Inlines.All(i => i.TextDecorations is not { Count: > 0 }), "and not after that");

        var (opened, copied) = (new List<Uri>(), new List<ClipItem>());
        void Copy(IReadOnlyList<ClipItem> items, bool plain, nint target) => copied.AddRange(items);
        var browse = _list.Browse;
        _list.Browse = opened.Add;
        _list.PasteRequested += Copy;
        _list.ClickItem((ClipRow)row.DataContext, onLinkText: false);
        Check.Same((0, 1), (opened.Count, copied.Count), "a click beside a link copies it");
        _list.ClickItem((ClipRow)row.DataContext, onLinkText: true);
        Check.Same((1, 1), (opened.Count, copied.Count), "a click on a link opens it");
        (_list.Browse, _list.LastCursor) = (browse, Native.CursorPosition());
        _list.PasteRequested -= Copy;
        _list.Show();
        _list.UpdateLayout();
        _list.StopHover();
    }

    private async Task DetailsAsync()
    {
        var list = (ListBox)_list.FindName("List");
        void Move(int index)
        {
            _list.LastCursor = _list.Details.OpenedAt = new Point(double.NaN, double.NaN); // as if the mouse had just moved
            Raise((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index), Mouse.PreviewMouseMoveEvent);
        }
        _list.StopHover();
        Move(1);
        await Task.Delay(250);
        Move(1);
        await Task.Delay(250);
        Check.That(!_list.Details.IsOpen, "a moving mouse gets no details");
        Check.That(await Check.Until(() => _list.Details.IsOpen, 1500), "resting on an item shows its details");
        Move(1);
        Check.That(!_list.Details.IsOpen, "the details go away when the mouse moves");
        Check.That(await Check.Until(() => _list.Details.IsOpen, 2000), "and come back when it rests again");
        Raise((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1), Mouse.MouseLeaveEvent);
        Check.That(!_list.Details.IsOpen, "leaving the item closes the details");
        int image = list.Items.Cast<ClipRow>().ToList().FindIndex(r => r.Item == _image);
        Move(image);
        Check.That(await Check.Until(() => _list.Details.IsOpen, 750), "beside an image the details come as fast as for other items");
        _list.LastCursor = _list.Details.OpenedAt = new Point(double.NaN, double.NaN);
        Raise(Thumbnail, Mouse.PreviewMouseMoveEvent);
        Enter(Thumbnail);
        Check.That(await Check.Until(() => Preview.IsOpen, 2000) && !_list.Details.IsOpen, "an image is enlarged first, without its details");
        Check.That(await Check.Until(() => _list.Details.IsOpen, 2000) && Preview.IsOpen, "its details follow");
        await Task.Delay(500);
        var details = (System.Windows.Interop.HwndSource)PresentationSource.FromVisual(_list.Details.Card);
        Check.That(Screen.IsInFront(details.Handle, Screen.HandleOf(Preview.Window)), "the details lie in front of the enlarged image");
        Leave(Thumbnail);
        await Task.Delay(500);
        Move(1);
        _list.Hide();
        await Task.Delay(1500);
        Check.That(!_list.Details.IsOpen, "a closed list shows no details");
        _list.Show();
        await Task.Delay(200);
    }

    private async Task GlassAsync()
    {
        // An empty spot near the top, once Windows has put the window and what is behind it together.
        async Task<(int Backdrop, int Brightness)> Try(int opacity, bool blur)
        {
            _list.ChangeGlass(opacity, blur);
            await Task.Delay(300);
            return Screen.Surface(_list, 8, 8);
        }
        int own = Theme.Parse("#202023").R;
        if (Process.GetProcessesByName("LogonUI").Length > 0)
        {
            Console.WriteLine("  skip  glass: Windows draws no windows while the screen is locked");
            return;
        }
        var (solid, frosted, thin) = (await Try(100, true), await Try(80, true), await Try(40, true));
        Check.That(solid == (1, own), $"at 100 % nothing shines through ({solid})");
        Check.That(frosted.Backdrop == 3 && frosted.Brightness > own + 5 && thin.Brightness > frosted.Brightness + 5,
            $"less opacity lets more of the frosted glass through ({frosted.Brightness}, {thin.Brightness})");
        // Nothing is behind this window in the picture, and nothing is black.
        var clear = await Try(40, false);
        Check.That(clear.Backdrop == 1 && clear.Brightness < own - 10, $"without blur the glass is clear ({clear})");
        Check.Same(solid, await Try(100, false), "back to solid");

        _list.ShowSettings(true);
        _list.UpdateLayout();
        ((Slider)_list.SettingsPage.FindName("OpacitySlider")).Value = 0;
        Check.Same(Settings.MinOpacity, ((SolidColorBrush)_list.Background).Color.A * 100 / 255 + 1, "the slider cannot make the window invisible");
        _list.ShowSettings(false);
        _list.ChangeGlass(100, true);
    }

    private void ChoosesWhenUnusedItemsGo()
    {
        var page = _list.SettingsPage;
        var (settings, saved) = (new Settings(), 0);
        void Count() => saved++;
        page.Saved += Count;
        page.Load(settings);
        var box = (ComboBox)page.FindName("UnusedBox");
        Check.Same("Never", ((ComboBoxItem)box.SelectedItem).Content, "who has no choice saved keeps everything");
        box.SelectedIndex = 3;
        Check.Same(0, settings.UnusedDays, "nothing is deleted before Save");
        page.Save();
        Check.That(saved == 1 && settings.UnusedDays == 30, "30 days are saved");
        settings.UnusedDays = 45; // typed into the file by hand
        page.Load(settings);
        page.Save();
        Check.Same(45, settings.UnusedDays, "another number in the file survives Save");
        page.Saved -= Count;
    }

    private async Task BackgroundsAsync()
    {
        var settings = _list.SettingsPage;
        int chosen = 0;
        void Count() => chosen++;
        _list.LookChosen += Count;
        _list.ShowSettings(true);
        _list.UpdateLayout();
        var box = (ComboBox)settings.FindName("BackdropBox");
        var opacity = (UIElement)settings.FindName("GlassLines");
        Check.That(box.Items.Count == Backdrop.Names.Length + 1 && box.SelectedIndex == 0 && chosen == 0, "the settings offer every background, see-through at first");
        foreach (var name in Backdrop.Names)
        {
            box.SelectedIndex++;
            Check.That(_list.Background is ImageBrush { ImageSource: var picture } && picture == Backdrop.Picture(name, Theme.Dark),
                $"{name} is behind the list at once");
        }
        Check.That(chosen == Backdrop.Names.Length && !opacity.IsEnabled, "each choice is saved, and the opacity rests");
        if (Process.GetProcessesByName("LogonUI").Length == 0)
        {
            _list.ChangeGlass(30, true);
            await Task.Delay(300);
            Check.Same(1, Screen.Surface(_list, 8, 8).Backdrop, "nothing shines through a picture");
        }
        var next = new PopupWindow(_store, new Settings { Background = "Daydream" });
        new System.Windows.Interop.WindowInteropHelper(next).EnsureHandle();
        Check.That(next.Background is ImageBrush, "the background is still there after a restart");
        next.Close();
        settings.ChangeTheme(AppTheme.Dark, Palette.Default); // nobody listens here, so only the samples are made again
        Check.That(box.SelectedIndex == Backdrop.Names.Length && chosen == Backdrop.Names.Length, "new samples after a change of the theme keep the choice");
        box.SelectedIndex = 0;
        Check.That(_list.Background is SolidColorBrush && opacity.IsEnabled, "see-through brings the glass back");
        _list.ChangeGlass(100, true);
        _list.ShowSettings(false);
        _list.LookChosen -= Count;
    }

    private volatile bool _held, _keyHeld, _shift;

    /// <summary>Without real keys: the list is told that they were pressed, and whether they are still held.</summary>
    private async Task PastesWhenLetGoAsync()
    {
        var list = (ListBox)_list.FindName("List");
        var pasted = new List<ClipItem>();
        void Paste(IReadOnlyList<ClipItem> items, bool plain, nint target) => pasted.AddRange(items);
        _list.PasteRequested += Paste;
        ClipItem At(int index) => ((ClipRow)list.Items[index]).Item;
        void Press() { _held = true; _list.Hold.Begin(ModifierKeys.Alt, System.Windows.Input.Key.A); _list.Prepare(); }
        bool Again() => _list.MoveDownWhileHeld(Environment.TickCount);
        async Task LetGo() { _held = false; await Task.Delay(200); }
        void Key(Key key) => _list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(_list)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        Press();
        await LetGo();
        Check.That(pasted.Count == 0 && !Again(), "a single press only opens the list, and the next one closes it");

        Press();
        Check.That(Again() && list.SelectedIndex == 1 && Again() && list.SelectedIndex == 2, "each further press while holding moves one item down");
        await Task.Delay(200);
        Check.That(pasted.Count == 0, "nothing is pasted while the keys are held");
        await LetGo();
        Check.That(pasted.Count == 1 && pasted[0] == At(2), "letting go pastes the chosen item, once");

        pasted.Clear();
        Press();
        for (int i = 0; i < list.Items.Count + 3; i++) Again();
        Check.Same(list.Items.Count - 1, list.SelectedIndex, "it stops at the last item");
        Key(System.Windows.Input.Key.Up);
        await LetGo();
        Check.That(pasted.Count == 1 && pasted[0] == At(list.Items.Count - 2), "the arrows work while holding too");

        pasted.Clear();
        Press();
        Again();
        Key(System.Windows.Input.Key.F9);
        await LetGo();
        Check.That(pasted.Count == 0, "after another key, letting go does not paste");

        Press();
        int second = Environment.TickCount;
        _held = false;
        Thread.Sleep(100); // the list is still busy opening
        bool moved = _list.MoveDownWhileHeld(second);
        await Task.Delay(200);
        Check.That(moved && pasted.Count == 1, "pressing twice and letting go works even before the list is ready");

        pasted.Clear();
        Press();
        _held = false;
        Thread.Sleep(100);
        Check.That(!Again(), "letting go in between counts, so a quick second press closes the list");
        await Task.Delay(200);

        Press();
        _list.ShowSettings(true);
        Check.That(!Again(), "it does not work in the settings");
        await LetGo();
        _list.ShowSettings(false);
        Check.Same(0, pasted.Count, "and pastes nothing from there");

        _keyHeld = true;
        Press();
        await Task.Delay(450);
        Check.Same(0, list.SelectedIndex, "opening the list slowly does not move");
        bool ran = await Check.Until(() => list.SelectedIndex >= 2, 3000);
        _keyHeld = false;
        await Task.Delay(100);
        int stopped = list.SelectedIndex;
        await Task.Delay(400);
        Check.That(ran && list.SelectedIndex == stopped && pasted.Count == 0, $"keeping both keys down runs down the list, and it stops with the letter ({stopped})");
        await LetGo();
        Check.That(pasted.Count == 1 && pasted[0] == At(stopped), "letting go of the other key then pastes");

        // Tab and Esc, as the key catcher passes them on.
        var filters = ((Panel)_list.FindName("Filters")).Children.OfType<RadioButton>().ToList();
        int Filter() => filters.FindIndex(f => f.IsChecked == true);
        async Task<bool> Take(Key key) { bool taken = _list.Hold.TakeKey(key); await Task.Delay(60); return taken; }
        const Key tab = System.Windows.Input.Key.Tab;
        pasted.Clear();
        Press();
        Check.That(await Take(tab) && Filter() == 1 && list.SelectedIndex == 0, "Tab while holding goes to the next category, at its first item");
        Check.That(Again() && list.SelectedIndex == 1 && list.Items.Cast<ClipRow>().All(r => r.Item.Kind == ClipKind.Text), "the next press moves down inside it");
        var chosen = At(1);
        await LetGo();
        Check.That(pasted.Count == 1 && pasted[0] == chosen, "letting go pastes from that category");

        pasted.Clear();
        Press();
        var seen = new List<int>();
        bool stayed = true;
        for (int i = 0; i < filters.Count; i++) { await Take(tab); seen.Add(Filter()); stayed &= Again(); }
        Check.That(stayed && seen.SequenceEqual([.. Enumerable.Range(1, filters.Count - 1), 0]), "Tab goes through all categories, also empty ones");
        _shift = true;
        await Take(tab);
        _shift = false;
        Check.Same(filters.Count - 1, Filter(), "with Shift it goes back");
        Check.That(!_list.Hold.TakeKey(System.Windows.Input.Key.B), "other keys are left alone");
        while (Filter() != 0) await Take(tab);
        await Take(System.Windows.Input.Key.Escape);
        await LetGo();
        Check.That(!_list.IsVisible && pasted.Count == 0, "Esc closes the list and pastes nothing");
        Check.That(!_list.Hold.TakeKey(tab), "afterwards Tab belongs to Windows again");
        _list.Prepare();
        _list.Show();
        await Task.Delay(200);
        _list.PasteRequested -= Paste;
    }

    private void BackButtonOfTheMouseSaves()
    {
        var page = _list.SettingsPage;
        int saved = 0;
        void Count() => saved++;
        page.Saved += Count;
        var number = (TextBox)page.FindName("MaxItemsBox");
        bool Open() => page.Visibility == Visibility.Visible;
        void Press(MouseButton button) => page.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = UIElement.PreviewMouseUpEvent });
        _list.ShowSettings(true);
        _list.UpdateLayout();
        var (bar, scroller) = ((FrameworkElement)page.FindName("SaveBar"), Inside(page).OfType<ScrollViewer>().First());
        double bottom = bar.TranslatePoint(new Point(0, bar.ActualHeight), page).Y;
        Check.That(scroller.ScrollableHeight > 0 && scroller.VerticalOffset == 0 && Math.Abs(bottom - page.ActualHeight) < 1, "Save is in sight without scrolling");
        string before = number.Text;
        Press(MouseButton.XButton2);
        Check.That(Open() && saved == 0, "the forward button of the mouse does nothing");
        number.Text = "3";
        Press(MouseButton.XButton1);
        Check.That(Open() && saved == 0, "going back with a wrong number stays in the settings and says why");
        number.Text = before;
        Press(MouseButton.XButton1);
        Check.That(!Open() && saved == 1, "the back button of the mouse saves and shows the list");
        Press(MouseButton.XButton1);
        Check.That(_list.IsVisible && !Open() && saved == 1, "in the list it does nothing");
        page.Saved -= Count;
    }

    private async Task KindColoursAsync()
    {
        var list = (ListBox)_list.FindName("List");
        _list.ChangeLook(AppLook.Polished);
        await Task.Delay(600); // the opacity of the checks before is saved a moment later
        int saved = 0;
        void Count() => saved++;
        _list.LookChosen += Count;
        var box = (ComboBox)_list.SettingsPage.FindName("KindColoursBox");
        _list.ShowSettings(true);
        Check.That(box.Items.Count == KindColours.All.Length && box.SelectedIndex == 0 && saved == 0, "the settings offer every set of category colours");
        foreach (var set in KindColours.All.Skip(1).Append(KindColours.All[0]))
        {
            box.SelectedItem = set;
            _list.ShowSettings(false);
            var tiles = new List<string>();
            foreach (var item in new[] { _link, _image })
            {
                list.SelectedItem = list.Items.Cast<ClipRow>().First(r => r.Item == item);
                await Task.Delay(60);
                _list.UpdateLayout();
                var tile = Inside((ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem)).OfType<Border>().First(b => b.Name == "ChosenTile");
                if (tile.Opacity == 1) tiles.Add(((SolidColorBrush)tile.Background).Color.ToString());
            }
            Check.Same($"{set.Area(ContentKind.Link)} {set.Area(ContentKind.Image)}", string.Join(" ", tiles), $"a chosen link and image have their own colours ({set.Name})");
            _list.ShowSettings(true);
        }
        Check.Same(KindColours.All.Length, saved, "each set is saved at once");
        _list.ShowSettings(false);
        _list.LookChosen -= Count;
        _list.ChangeLook(AppLook.Clean);
    }

    private async Task LooksAsync()
    {
        var list = (ListBox)_list.FindName("List");
        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.ChangeLook(look);
            for (int i = 0; i < 3; i++) _list.Prepare(); // opening it again must not add more headings
            await Task.Delay(150);
            var rows = Inside(list).OfType<ListBoxItem>().ToList();
            var heights = rows.Where(r => ((ClipRow)r.DataContext).Item == _link).Select(r => Math.Round(r.ActualHeight));
            int headings = Inside(list).OfType<GroupItem>().Count();
            Check.Same($"4 rows, one line is 42 high, {(look == AppLook.Timeline ? 1 : 0)} headings",
                $"{rows.Count} rows, one line is {string.Join("/", heights)} high, {headings} headings", $"the look {look}");
            _list.UpdateLayout();
            double Left(string name) => ((FrameworkElement)_list.FindName(name)).TranslatePoint(new Point(), _list).X;
            var title = Inside(rows.First(r => ((ClipRow)r.DataContext).Item == _link)).OfType<TextBlock>().Last(t => t.IsVisible && Highlight.GetContent(t) != null);
            Check.Same(Math.Round(title.TranslatePoint(new Point(), _list).X), Math.Round(Left("SearchHint")), $"the search text is above the text of the items ({look})");
            // Two quick steps, as with a held arrow key: the highlight must end up on the last row.
            list.SelectedIndex = 1;
            await Task.Delay(60);
            list.SelectedIndex = 2;
            await Task.Delay(350);
            var area = (Grid)_list.FindName("ListArea");
            var glow = (Border)_list.FindName("RowGlow");
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(2);
            Check.Same($"{row.TranslatePoint(new Point(), area).Y:0} {row.ActualHeight - 2:0}",
                $"{glow.TranslatePoint(new Point(), area).Y:0} {glow.ActualHeight:0}", $"the highlight of {look} slides to the chosen row");
        }
        _list.ChangeLook(AppLook.Clean);
        await Task.Delay(150);
    }

    /// <summary>Nothing may move while the user tries one font after the other.</summary>
    private async Task FontsAsync()
    {
        var fonts = ((ComboBox)_list.SettingsPage.FindName("FontBox")).Items.Cast<ComboBoxItem>().Select(i => (string)i.Tag).ToList();
        async Task<string> Places(bool settings, string font)
        {
            _list.ShowSettings(settings);
            _list.ChangeText(font, 13, 100);
            await Task.Delay(40);
            _list.UpdateLayout();
            var parts = settings
                ? Inside(_list.SettingsPage).OfType<FrameworkElement>().Where(e => e is ComboBox or Slider or CheckBox or TextBox or ColorWheel)
                : Inside(_list).OfType<FrameworkElement>().Where(e => e is ListBoxItem or TextBox || (e as RadioButton)?.GroupName == "Filter");
            return string.Join(" ", parts.Where(e => e.IsVisible).Select(e => $"{e.TranslatePoint(new Point(), _list).Y:0.0}/{e.ActualHeight:0.0}"));
        }
        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.ChangeLook(look);
            foreach (bool settings in new[] { true, false })
            {
                string usual = await Places(settings, "");
                var moved = new List<string>();
                foreach (var font in fonts) if (await Places(settings, font) != usual) moved.Add(font);
                Check.That(usual.Length > 20 && moved.Count == 0, $"{fonts.Count} fonts move nothing in {(settings ? "the settings" : "the list")} ({look}) {string.Join(", ", moved)}");
            }
        }
        _list.ShowSettings(true);
        _list.ChangeText("Verdana", 13, 100);
        _list.UpdateLayout();
        var others = Inside(_list).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 1 && t.FontFamily.Source != "Verdana").Select(t => t.Text).ToList();
        Check.That(others.Count == 0, $"the whole window gets the font at once {string.Join(" | ", others)}");
        _list.ShowSettings(false);
        _list.ChangeText("", 13, 100);
        _list.ChangeLook(AppLook.Clean);
    }

    private void LinksAndFoldersHaveTheirOwnFilters()
    {
        var filters = ((Panel)_list.FindName("Filters")).Children.OfType<RadioButton>().ToList();
        List<ClipItem> Shown(string name)
        {
            filters.Single(f => (string)f.Content == name).IsChecked = true;
            return ((ListBox)_list.FindName("List")).Items.Cast<ClipRow>().Select(r => r.Item).ToList();
        }
        var (links, texts, images) = (Shown("Links"), Shown("Text"), Shown("Images"));
        Check.That(links.Count == 1 && links[0] == _link, "the Links filter shows only links");
        Check.That(texts.Contains(_link) && texts.Contains(_long), "the Text filter shows links too");
        var before = Shown("All");
        _store.TogglePin(_link);
        var after = Shown("All");
        Check.That(before.IndexOf(_link) > 0 && before.SequenceEqual(after), "a pinned item stays in its place in All");
        Check.That(Shown("Pinned") is [var pinned] && pinned == _link, "the Pinned filter shows it");
        _store.TogglePin(_link);
        Check.That(images.Count == 1 && images[0] == _image, "the Images filter shows only images");
        var folder = _store.Add(ClipItem.FromFiles([Path.GetTempPath()]));
        var file = _store.Add(ClipItem.FromFiles([Environment.ProcessPath!]));
        Check.That(Shown("Folders") is [var only] && only == folder, "the Folders filter shows only folders");
        var files = Shown("Files");
        Check.That(files.Count == 2 && files.Contains(folder) && files.Contains(file), "the Files filter shows folders too");
        _store.Remove(folder);
        _store.Remove(file);
        filters[0].IsChecked = true;
    }

    /// <summary>Also from one empty filter to the next, where neither the selection nor the height changes.</summary>
    private async Task TheColourStaysBehindTheFilterAsync()
    {
        var filters = (Panel)_list.FindName("Filters");
        var glow = (Border)_list.FindName("FilterGlow");
        var search = (TextBox)_list.FindName("SearchBox");
        var wrong = new List<string>();
        foreach (string text in new[] { "", "nothing has this" })
        {
            search.Text = text;
            foreach (var filter in filters.Children.OfType<RadioButton>().Concat(filters.Children.OfType<RadioButton>().Reverse()))
            {
                filter.IsChecked = true;
                await Task.Delay(200); // it slides for 130 ms
                double off = Canvas.GetLeft(glow) - filter.TranslatePoint(new Point(), filters).X;
                if (!glow.IsVisible || Math.Abs(off) > 1 || Math.Abs(glow.Width - filter.ActualWidth) > 1) wrong.Add($"{filter.Content} {off:0}");
            }
        }
        search.Clear();
        ShowFilter("All");
        Check.That(wrong.Count == 0, $"the colour is always behind the chosen filter {string.Join(", ", wrong)}");
    }

    private void ShowsLastUpdate()
    {
        double width = _list.Width;
        _list.Width = _list.MinWidth;
        _list.ShowSettings(true);
        _list.SettingsPage.Load(new Settings { UpdatedOn = new DateOnly(2026, 9, 26) });
        _list.UpdateLayout();
        var text = (TextBlock)_list.SettingsPage.FindName("VersionText");
        Check.Same(($"Rememful {SettingsPage.AppVersion}\nLast updated: 26 September 2026", 30.0), (text.Text, text.ActualHeight),
            "the settings show the version and the day of the last update, on two lines");
        _list.ShowSettings(false);
        _list.Width = width;
    }

    private void FiltersFit()
    {
        double width = _list.Width;
        _list.Width = _list.MinWidth;
        var filters = (FrameworkElement)_list.FindName("Filters");
        var last = ((Panel)filters).Children.OfType<RadioButton>().Last();
        var cut = new List<string>();
        foreach (string font in ((ComboBox)_list.SettingsPage.FindName("FontBox")).Items.Cast<ComboBoxItem>().Select(i => (string)i.Tag))
        {
            _list.ChangeText(font, 13, 100);
            _list.UpdateLayout();
            double end = last.TranslatePoint(new Point(last.ActualWidth, 0), _list).X;
            if (end > _list.ActualWidth - 8) cut.Add($"{font} {end:0}");
        }
        Check.That(cut.Count == 0, $"all filters fit into the narrowest window in every font {string.Join(", ", cut)}");
        _list.ChangeText("", 13, 100);
        _list.Width = width;
    }

    /// <summary>The space below the last item.</summary>
    private double Blank()
    {
        _list.UpdateLayout();
        var list = (ListBox)_list.FindName("List");
        var last = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1);
        var area = (Grid)_list.FindName("ListArea");
        return Math.Round(area.ActualHeight - last.TranslatePoint(new Point(0, last.ActualHeight), area).Y);
    }

    private void ShowFilter(string name) =>
        ((Panel)_list.FindName("Filters")).Children.OfType<RadioButton>().Single(f => (string)f.Content == name).IsChecked = true;

    /// <summary>From a long list that is scrolled down to a few items, in every way the user can do that.</summary>
    private async Task ShrinksAsync()
    {
        var search = (TextBox)_list.FindName("SearchBox");
        var list = (ListBox)_list.FindName("List");
        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.ChangeLook(look);
            _list.Prepare();
            await Task.Delay(50);
            var many = Enumerable.Range(1, 40).Select(i => _store.Add(ClipItem.FromText($"filler {i}"))).ToList();
            double full = _list.Height;
            Check.Same(660.0, full, $"with many items the window has the height the user chose ({look})");
            ShowFilter("Links");
            Check.That(Blank() is >= 8 and <= 24 && _list.Height < full, $"a filter with few items makes it shorter ({_list.Height:0})");
            ShowFilter("All");
            Check.Same(full, _list.Height, "and All makes it high again");
            search.Text = "example.com";
            Check.Same(full, _list.Height, "typing a search does not make it jump");
            search.Text = "";
            list.SelectedIndex = list.Items.Count - 1;
            list.ScrollIntoView(list.SelectedItem);
            _list.UpdateLayout();
            _store.Remove(many[0]);
            foreach (var item in many.Skip(1)) _store.Remove(item);
            await Task.Delay(50);
            Check.That(Blank() == 8 && _list.Height < full, $"deleting while scrolled down shrinks it ({_list.Height:0})");
        }
        _list.ChangeLook(AppLook.Clean);
    }

    private async Task FitsWhatIsLeftAsync()
    {
        await Task.Delay(100);
        double one = _list.Height;
        Check.That(Blank() is >= 8 and <= 24 && one < 200, $"after Clear all the window is as small as what is left ({one:0} high)");
        _store.Add(ClipItem.FromText("second"));
        Check.That(Blank() == 8 && _list.Height > one, "it grows with the next copy");
        _list.AskToClear();
        await Task.Delay(100);
        Check.Same(8.0, Blank(), "the question at the bottom does not cover the items");
        _list.ClearAll();
        await Task.Delay(100);
        Check.Same(one, _list.Height, "and it shrinks again");
        _store.Remove(_store.Items[0]);
        await Task.Delay(100);
        var note = (FrameworkElement)_list.FindName("EmptyNote");
        Check.That(_list.Height < 260 && note.ActualHeight >= note.DesiredSize.Height - 1 && note.DesiredSize.Height > 50, $"with nothing left it is small too, and the note fits ({_list.Height:0} high)");
    }

    /// <summary>As when it opens, but without Open, which would take the keyboard from the user.</summary>
    private async Task FitsItsItemsAsync()
    {
        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.Hide();
            _list.ChangeLook(look);
            _list.Prepare();
            _list.FitHeight();
            _list.Show();
            await Task.Delay(200);
            Check.Same((8.0, _list.Height), (Blank(), _list.ActualHeight), $"no empty space below the last item ({look}, {_list.Height:0} high)");
        }
        _list.ChangeLook(AppLook.Clean);
        double fitted = _list.Height;
        _store.Add(ClipItem.FromText("one more"));
        await Task.Delay(100);
        Check.Same((8.0, fitted + 42), (Blank(), _list.Height), "one more item makes the window one row higher");
        _list.Delete(_store.Items.First(i => i.Text == "one more"));
        _list.UpdateLayout();
        Check.Same(fitted, _list.Height, "and without it the window shrinks again");
        _list.ShowSettings(true);
        Check.That(_list.Height > fitted, $"the settings get the full height ({_list.Height:0})");
        _list.ShowSettings(false);
        Check.Same(fitted, _list.Height, "back in the list it fits again");
    }

    private async Task RevealsAsync()
    {
        await Task.Delay(100); // until the window has settled
        double height = _list.Height;
        _list.Height = 260; // too low for all rows
        _list.UpdateLayout();
        var list = (ListBox)_list.FindName("List");
        var area = (Grid)_list.FindName("ListArea");
        var scroller = Inside(list).OfType<ScrollViewer>().First();
        ListBoxItem Row(int index) => (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index);
        double TopOf(int index) => Row(index).TranslatePoint(new Point(), area).Y;

        scroller.ScrollToEnd();
        await Task.Delay(100);
        int cut = Enumerable.Range(0, list.Items.Count).First(i => Row(i) is { } row && TopOf(i) + row.ActualHeight > 4);
        double before = scroller.VerticalOffset;
        Check.That(TopOf(cut) < 22, $"a row is cut off at the top ({TopOf(cut):0})");
        _list.Reveal(Row(cut), upwards: false);
        await Task.Delay(300);
        Check.Same(before, scroller.VerticalOffset, "moving down leaves it alone");
        _list.Reveal(Row(cut), upwards: true);
        var places = new HashSet<double>();
        for (int i = 0; i < 40; i++) { places.Add(scroller.VerticalOffset); await Task.Delay(10); }
        Check.That(places.Count >= 5, $"moving up on it scrolls smoothly ({places.Count} steps)");
        Check.That(TopOf(cut) >= (cut == 0 ? 0 : 21), $"until all of it is in view ({TopOf(cut):0})");
        await ScrollsBeyondTheEdgeAsync(scroller, area);
        _list.Height = height;
        _list.UpdateLayout();
    }

    private async Task ScrollsBeyondTheEdgeAsync(ScrollViewer scroller, FrameworkElement area)
    {
        var real = _list.Edge.Cursor;
        Point corner = area.PointToScreen(new Point()), end = area.PointToScreen(new Point(area.ActualWidth, area.ActualHeight));
        var mouse = new Point(corner.X + 100, end.Y - 20);
        (_list.Edge.Cursor, _list.Edge.IsTested) = (() => mouse, true);

        scroller.ScrollToTop();
        await Task.Delay(50);
        _list.LastCursor = mouse;
        mouse.Y = end.Y + 60; // below the window
        _list.ListLeft();
        await Task.Delay(80);
        double first = scroller.VerticalOffset;
        mouse.Y -= 5; // an unsteady hand
        await Task.Delay(40);
        Check.That(first > 0 && scroller.VerticalOffset > first, $"the list goes on when the mouse has left the window ({first:0}, {scroller.VerticalOffset:0})");
        mouse.Y -= 30;
        await Task.Delay(800); // it slows down softly
        double stopped = scroller.VerticalOffset;
        await Task.Delay(150);
        Check.That(Math.Abs(stopped - scroller.VerticalOffset) < 0.5 && stopped < scroller.ScrollableHeight, $"it stops when the mouse turns back ({stopped:0} of {scroller.ScrollableHeight:0})");
        mouse.Y += 30;
        await Task.Delay(1200);
        Check.That(scroller.VerticalOffset >= scroller.ScrollableHeight - 0.5 && !_list.Edge.IsRunning, "it goes on when the mouse turns again, until the end");

        foreach (var (name, place) in new[] { ("above the window", corner.Y - 400), ("resting on the filters", corner.Y - 25) })
        {
            scroller.ScrollToEnd();
            await Task.Delay(50);
            mouse.Y = corner.Y + 20;
            _list.LastCursor = mouse;
            mouse.Y = place;
            _list.ListLeft();
            await Task.Delay(1200);
            Check.Same(0.0, scroller.VerticalOffset, $"and upwards all the way to the top ({name})");
        }

        // The window is resized at its outermost pixels; the mouse has left the list there without being outside.
        mouse.Y = end.Y - 20;
        _list.LastCursor = mouse;
        mouse.Y = end.Y - 4;
        _list.ListLeft();
        await Task.Delay(1000);
        Check.That(scroller.VerticalOffset >= scroller.ScrollableHeight - 0.5, "it also goes on from the very edge of the window");

        // Coming back upwards from below: the old position was higher, but that does not mean the mouse moves down.
        scroller.ScrollToVerticalOffset(20);
        await Task.Delay(50);
        var list = (ListBox)_list.FindName("List");
        var row = Inside(list).OfType<ListBoxItem>().First(r => r.TranslatePoint(new Point(0, r.ActualHeight), area).Y > area.ActualHeight - 30);
        _list.LastCursor = Native.CursorPosition() - new Vector(0, 50);
        Raise(list, Mouse.MouseEnterEvent);
        Raise(row, Mouse.PreviewMouseMoveEvent);
        await Task.Delay(300);
        Check.Same(20.0, scroller.VerticalOffset, "coming back into the list does not make it jump");
        _list.StopHover();
        (_list.Edge.Cursor, _list.Edge.IsTested, _list.LastCursor) = (real, false, Native.CursorPosition());
    }

    private async Task SizesAsync()
    {
        double normal = Thumbnail.PointToScreen(new Point(100, 0)).X - Thumbnail.PointToScreen(new Point()).X;
        _list.ChangeText("Verdana", 20, 150);
        await Task.Delay(300);
        double large = Thumbnail.PointToScreen(new Point(100, 0)).X - Thumbnail.PointToScreen(new Point()).X;
        Check.Same(1.5, Math.Round(large / normal, 2), "the size of everything can be changed");
        var text = (TextBlock)TextOf("first line");
        double line = text.FontFamily.LineSpacing * text.FontSize;
        Check.That(text.FontFamily.Source == "Verdana" && text.FontSize == 20 && text.MaxHeight >= 2 * line, "large text in another font still has room for two lines");
        var list = (ListBox)_list.FindName("List");
        var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex);
        var area = (Grid)_list.FindName("ListArea");
        Check.Same((Math.Round(row.TranslatePoint(new Point(), area).Y), Math.Round(row.ActualHeight - 2)),
            (Math.Round(_list.HighlightedPlace!.Value.Y), Math.Round(_list.HighlightedPlace.Value.Height)), "the highlight fits the larger row");
        await OpenImageAsync();
        var card = Preview.Card;
        double left = card.PointToScreen(new Point()).X, right = card.PointToScreen(new Point(card.ActualWidth, 0)).X;
        Check.That(right - left > 1.5 * (Thumbnail.PointToScreen(new Point(Thumbnail.ActualWidth, 0)).X - Thumbnail.PointToScreen(new Point()).X),
            "images still open larger than in the list");
        Leave(Thumbnail);
        await Task.Delay(600);
        _list.ChangeText("", 13, 100);
        await Task.Delay(300);
    }

    private async Task SearchedWordIsMarkedAsync()
    {
        var search = (TextBox)_list.FindName("SearchBox");
        search.Text = "LINE";
        _list.UpdateLayout();
        Enter(TextOf("first line"));
        await Check.Until(() => Preview.IsOpen, 2000);
        var shown = Inside(Preview.Card).OfType<TextBlock>().First();
        Check.That(shown.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.Text == "line" && r.Background != null),
            "the searched word is marked in the full text");
        Leave(TextOf("first line"));
        await Task.Delay(700);
        search.Clear();
        _list.UpdateLayout();
    }

    private static bool IsWhite(Point p) => Screen.Pixel(p) is { R: > 230, G: > 230, B: > 230 };

    /// <summary>A preview once stayed on the screen for good, because a second close cancelled the first.</summary>
    private async Task PreviewAlwaysClosesAsync()
    {
        await Closes("leaving twice", async () => { Leave(Thumbnail); await Task.Delay(100); Leave(Thumbnail); });
        await Closes("the list closing while it shrinks", async () => { Leave(Thumbnail); await Task.Delay(100); _list.Hide(); });
        await Closes("moving on to another row", async () =>
        {
            Leave(Thumbnail);
            await Task.Delay(60);
            Enter(TextOf("first line"));
            await Task.Delay(60);
            Leave(TextOf("first line"));
        });
        await Closes("a new copy arriving while it shrinks", async () =>
        {
            Leave(Thumbnail);
            await Task.Delay(100);
            _store.Remove(_store.Add(ClipItem.FromText("new copy")));
        });

        var random = new Random(1);
        await Closes("150 random moves", async () =>
        {
            for (int i = 0; i < 150; i++)
            {
                if (!_list.IsVisible) _list.Show();
                var row = random.Next(2) == 0 ? Thumbnail : TextOf("first line");
                switch (random.Next(8))
                {
                    case <= 2: Enter(row); break;
                    case <= 4: Leave(row); break;
                    case <= 6: _list.StopHover(animate: random.Next(2) == 0); break;
                    default: _list.Hide(); break;
                }
                await Task.Delay(random.Next(4) == 0 ? random.Next(300, 600) : random.Next(30));
            }
            _list.StopHover();
        });
    }

    private async Task Closes(string how, Func<Task> action)
    {
        if (!_list.IsVisible) { _list.Show(); await Task.Delay(200); }
        await OpenImageAsync();
        await action();
        await Task.Delay(800);
        Check.That(!Preview.Window.IsVisible, "the preview is gone after " + how);
        if (!_list.IsVisible) _list.Show();
    }

    private void ColourWheel()
    {
        _list.ShowSettings(true);
        _list.UpdateLayout();
        var wheel = (ColorWheel)_list.SettingsPage.FindName("Wheel");
        var strip = (FrameworkElement)_list.SettingsPage.FindName("KindStrip");
        Check.That(!wheel.IsVisible && !strip.IsVisible, "the settings open without all the colours");
        ((Button)_list.SettingsPage.FindName("ColourButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        _list.UpdateLayout();
        Check.That(wheel.IsVisible, "a click shows the colours to choose from");
        string chosen = "";
        _list.SettingsPage.ThemeChanged += (_, color) => chosen = color;
        // Through the mouse's own way of finding what it points at: to the right of the top, near the edge.
        var hit = wheel.InputHitTest(new Point(wheel.Width / 2 + 20, 8)) as DependencyObject;
        while (hit is not (null or WheelCell)) hit = VisualTreeHelper.GetParent(hit);
        if (hit is WheelCell cell) cell.IsChecked = true;
        Check.Same("#FF0022", chosen, "a click on the colour wheel changes the theme");

        var page = _list.SettingsPage;
        var ready = ((Panel)page.FindName("ReadyColours")).Children.OfType<RadioButton>().ToList();
        Check.That(ready.All(r => r.IsChecked != true), "a colour of the wheel is none of the ready-made ones");
        ready[0].IsChecked = true;
        Check.Same((Palette.Ready[0].Color, Palette.Ready[0].Name), (chosen, ((TextBlock)page.FindName("ColorName")).Text), "a click on a ready-made colour changes the theme");
        int saved = 0;
        page.HotkeyChanged += () => saved++;
        page.TryHotkey = (_, key) => key != Key.Q; // as if another program used Q
        string Shown() => (string)((Button)page.FindName("HotkeyButton")).Content;
        page.UseHotkey(ModifierKeys.Alt, Key.A);
        Check.Same(("Alt+A", 1), (Shown(), saved), "new keys are used without Save");
        page.UseHotkey(ModifierKeys.Alt, Key.Q);
        page.UseHotkey(ModifierKeys.Control, Key.V);
        Check.Same(("Alt+A", 1), (Shown(), saved), "keys that are taken or needed elsewhere change nothing");
        _list.ShowSettings(false);
        _list.UpdateLayout();
    }

    private async Task TourAsync()
    {
        double before = _list.Height;
        int saved = 0;
        void Count() => saved++;
        _list.LookChosen += Count;
        _list.ShowSettings(true);
        _list.ShowTour(true);
        _list.UpdateLayout();
        var tour = _list.Tour;
        Check.That(tour.IsVisible && !_list.SettingsPage.IsVisible && !Shows("ListPage") && saved == 1, "the tour takes the whole window and is saved as seen");
        Button Named(string name) => (Button)tour.FindName(name);
        void Press(string name) { Named(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); _list.UpdateLayout(); }
        Check.Same("Alt+A", (string)Named("KeysButton").Content, "it shows the keys that are set");
        Check.That(!Named("BackButton").IsVisible && Named("SkipButton").IsVisible, "the first step can be skipped");

        tour.KeysPressed();
        Check.Same(1, tour.Step, "pressing those keys goes on");
        Press("BackButton");
        Check.Same(0, tour.Step, "and Back goes back");
        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.ChangeLook(look);
            tour.GoTo(0);
            double height = _list.ActualHeight;
            for (int step = 0; step < 4; step++)
            {
                _list.UpdateLayout();
                // Text or buttons that do not fit are cut off without any error.
                var cut = Inside(tour).OfType<FrameworkElement>().Where(e => e is Button or TextBlock or RadioButton && e.IsVisible && e.ActualWidth > 0)
                    .Where(e => { var r = e.TransformToAncestor(tour).TransformBounds(new Rect(e.RenderSize)); return r.Left < 0 || r.Top < 0 || r.Right > tour.ActualWidth || r.Bottom > tour.ActualHeight; }).ToList();
                Check.That(cut.Count == 0 && _list.ActualHeight == height, $"everything of step {step + 1} fits ({look})");
                if (step < 3) Press("NextButton");
            }
            var rows = Inside(tour).OfType<ListBoxItem>().ToList();
            Check.That(rows.Count == 3 && rows.All(r => r.ActualHeight == 42), $"the last step shows how {look} looks");
        }
        ((RadioButton)((Panel)tour.FindName("Looks")).Children[1]).IsChecked = true;
        Check.That(_list.FindResource("TileChosen") is 1.0, "another look can be chosen there");
        string colour = "";
        void NoteColour(AppTheme theme, string color) => colour = color;
        _list.SettingsPage.ThemeChanged += NoteColour;
        ((RadioButton)((Panel)tour.FindName("Colours")).Children[4]).IsChecked = true;
        _list.SettingsPage.ThemeChanged -= NoteColour;
        Check.Same(Palette.Ready[4].Color, colour, "and another colour");
        Press("NextButton");
        Check.That(!tour.IsVisible && Shows("ListPage") && Shows("Header"), "Start goes to the list");
        _list.ChangeLook(AppLook.Clean);
        await Task.Delay(100);
        Check.Same(before, _list.Height, "which is as high as before");
        _list.ShowTour(true);
        _list.Prepare();
        Check.That(!_list.TourOpen && Shows("ListPage"), "the next time the list opens as usual");
        _list.LookChosen -= Count;
    }

    private async Task EditsAsync()
    {
        _list.Prepare();
        _list.FitHeight();
        double before = _list.Height;
        int count = _store.Items.Count;
        var pasted = new List<string>();
        void Note(IReadOnlyList<ClipItem> items, bool plain, nint target) => pasted.Add(items.Single().Text!);
        _list.PasteRequested += Note;
        var box = (TextBox)_list.FindName("EditBox");
        var button = (Button)_list.FindName("EditPaste");
        string original = _long.Text!;

        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.ChangeLook(look);
            _list.StartEditing(_long);
            _list.UpdateLayout();
            Check.That(box.IsVisible && !Shows("ListPage") && !Shows("SettingsButton") && box.Text == original, $"editing shows the whole text ({look})");
            Check.That(box.ExtentHeight <= box.ViewportHeight + 1 && button.TranslatePoint(new Point(0, button.ActualHeight), _list).Y <= _list.ActualHeight - 8,
                $"it fits, with the buttons below it ({_list.ActualHeight:0} high)");
            _list.EndEditing();
        }
        _list.ChangeLook(AppLook.Clean);
        _list.StartEditing(_long);
        box.Text = "  ";
        Check.That(!button.IsEnabled, "nothing cannot be pasted");
        box.Text = "changed text";
        double height = _list.Height;
        _store.Add(ClipItem.FromText("copied meanwhile"));
        Check.That(_list.EditorOpen && box.Text == "changed text" && _list.Height == height, $"a new copy does not disturb the editing ({height} and {_list.Height} high, open {_list.EditorOpen}, {box.Text})");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check.Same("changed text", string.Join("|", pasted), "the changed text is pasted");
        Check.That(_store.Items[0].Text == "changed text" && _long.Text == original && _store.Items.Contains(_long), "it is a new item, and the original stays");
        _list.Prepare();
        Check.That(!_list.EditorOpen && Shows("ListPage") && Shows("SettingsButton") && !Shows("EditPage") && !Shows("TitleText"), "the next time the list opens as usual");

        _list.StartEditing(_link);
        _list.PasteEdited();
        Check.That(pasted.Count == 2 && _store.Items.Count == count + 2, "without a change there is no new item");
        _list.ShowSettings(true);
        Check.That(!_list.EditorOpen && _list.SettingsPage.IsVisible && ((TextBlock)_list.FindName("TitleText")).Text == "Settings", "the settings take its place");
        _list.ShowSettings(false);
        _list.PasteRequested -= Note;
        foreach (string text in new[] { "changed text", "copied meanwhile" }) _store.Remove(_store.Items.First(i => i.Text == text));
        _list.FitHeight();
        await Task.Delay(100);
        Check.Same(before, _list.Height, "and the list is as high as before");
    }

    private async Task HidesSecretsAsync()
    {
        const string card = "4111 1111 1111 1111", covered = "•••• •••• •••• 1111"; // the example number of the card company
        var pasted = new List<string>();
        void Note(IReadOnlyList<ClipItem> items, bool plain, nint target) => pasted.Add(items.Single().Text!);
        string Everything() => string.Join("|", Inside(_list).OfType<TextBlock>().Where(t => t.IsVisible)
            .Select(t => Highlight.GetContent(t)?.Text ?? t.Text));
        _list.PasteRequested += Note;
        var item = _store.Add(ClipItem.FromText(card));
        foreach (var look in Enum.GetValues<AppLook>())
        {
            _list.ChangeLook(look);
            _list.UpdateLayout();
            await Task.Delay(50);
            Check.That(Everything().Contains(covered) && !Everything().Contains("4111"), $"a card number is covered in the list ({look})");
        }
        _list.ChangeLook(AppLook.Clean);
        _list.ClickItem(RowOf(item), onLinkText: false);
        Check.Same(card, string.Join("|", pasted), "a click pastes all of it");
        var entry = _list.BuildMenu(item).Items.OfType<MenuItem>().Single(m => (m.Header as string) == "Show content");
        entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check.Same(card, RowOf(item).Preview, "the menu can show it");

        string original = _long.Text!;
        _list.ToggleHidden(_long);
        _list.UpdateLayout();
        Check.That(RowOf(_long).Preview == Secrets.Dots && !Everything().Contains("first line"), "any text can be hidden");
        Enter(TextOf(Secrets.Dots));
        await Task.Delay(1200);
        Check.That(!Preview.IsOpen, "resting the mouse on it shows nothing more");
        Leave(TextOf(Secrets.Dots));
        _list.StartEditing(_long);
        ((TextBox)_list.FindName("EditBox")).Text = "changed secret";
        _list.PasteEdited();
        Check.That(_store.Items[0] is { Text: "changed secret", Hidden: true }, "what is made from a hidden text is hidden too");
        _list.Prepare();
        _list.ToggleHidden(_long);
        Check.That(_long.Text == original && RowOf(_long).Preview.StartsWith("first line"), "and shown again");
        _list.PasteRequested -= Note;
        _store.Remove(_store.Items[0]);
        _store.Remove(item);
        _list.FitHeight();
    }

    private async Task MenuAndUndoAsync()
    {
        string Menu(ClipItem item) => string.Join(", ", _list.BuildMenu(item).Items.OfType<MenuItem>().Where(m => m.IsEnabled).Select(m => m.Header));
        Check.Same("Copy, Edit…, Open, Keep on screen, Copy text from image, Pin, Name…, Delete", Menu(_image), "the menu of an image");
        Check.Same("Copy, Edit…, Open link, Show QR code, Keep on screen, Pin, Name…, Hide content, Pick several, Delete", Menu(_link), "the menu of a link");
        Check.Same("Copy, Copy as, Edit…, Keep on screen, Pin, Name…, Hide content, Pick several, Delete", Menu(_long), "the menu of a text");

        var order = _store.Items.ToList();
        var asked = new List<string>();
        void NoteText(IReadOnlyList<ClipItem> items, bool plain, nint target) => asked.Add(items.Single().Text!);
        _list.PasteRequested += NoteText;
        var forms = _list.BuildMenu(_long).Items.OfType<MenuItem>().Single(m => (m.Header as string) == "Copy as").Items.OfType<MenuItem>().ToList();
        forms.Single(m => (string)m.Header == "On one line").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (TextRecognizer.Language != null) await _list.PasteTextFromImageAsync(_image);
        _list.PasteRequested -= NoteText;
        Check.That(asked[0].StartsWith("first line second line long text"), "a text can be used on one line");
        Check.That(TextRecognizer.Language == null || asked.Count == 2 && asked[1].StartsWith("Invoice number 48213"), "and the text of an image can be pasted");
        Check.That(_store.Items.Count == order.Count && _long.Text!.StartsWith("first line\nsecond"), "the list keeps only the original");

        var before = _store.Items.ToList();
        _list.Delete(_image);
        _list.Delete(_link);
        Check.Same(before.Count - 2, _store.Items.Count, "deleting two items");
        await Task.Delay(300);
        _list.Undo();
        Check.That(before.SequenceEqual(_store.Items) && _store.LoadImage(_image) != null, "undo brings both back, in place");
    }

    /// <summary>The button beside Remove. Nothing is really started: the checks only note what would be.</summary>
    private async Task OpensAsync()
    {
        var (launch, browse) = (_list.Launch, _list.Browse);
        var opened = new List<string>();
        _list.Launch = opened.Add;
        _list.Browse = link => opened.Add(link.AbsoluteUri);
        int pasted = 0;
        void Note(IReadOnlyList<ClipItem> items, bool plain, nint target) => pasted++;
        _list.PasteRequested += Note;
        string note = Path.Combine(dir, "note.txt"), program = Path.Combine(dir, "program.bat");
        File.WriteAllText(note, "x");
        File.WriteAllText(program, "");
        var (file, runs, folder) = (_store.Add(ClipItem.FromFiles([note])), _store.Add(ClipItem.FromFiles([program])), _store.Add(ClipItem.FromFiles([dir])));
        var list = (ListBox)_list.FindName("List");
        async Task Press(ClipItem item)
        {
            if (!_list.IsVisible) _list.Show();
            list.SelectedItem = RowOf(item);
            list.ScrollIntoView(list.SelectedItem);
            await Task.Delay(80);
            _list.UpdateLayout();
            var button = Inside((ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem)).OfType<Button>().First(b => b.Name == "OpenButton");
            Check.That(button.IsVisible && (string)button.ToolTip == PopupWindow.OpenLabel(item), $"the chosen item has a button: {button.ToolTip}");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        await Press(_image);
        Check.That(opened is [var picture] && picture.EndsWith(".png") && File.ReadAllBytes(picture).SequenceEqual(_store.LoadImage(_image)!) && !_list.IsVisible, "it opens the image itself");
        if (opened.Count > 0) File.Delete(opened[0]);
        opened.Clear();
        await Press(_link);
        await Press(file);
        await Press(folder);
        Check.Same($"https://example.com/|{note}|{dir}", string.Join("|", opened), "a link, a file and a folder are opened");
        Check.Same("Show in folder", PopupWindow.OpenLabel(runs), "a program is only shown, never started");
        _list.Show();
        await Press(_long);
        Check.That(_list.EditorOpen && _list.IsVisible && opened.Count == 3 && pasted == 0, "a text opens in the editor, and nothing is pasted by any of it");
        _list.EndEditing();
        foreach (var item in new[] { file, runs, folder }) _store.Remove(item);
        _list.PasteRequested -= Note;
        (_list.Launch, _list.Browse) = (launch, browse);
        await Task.Delay(100);
    }

    private async Task KeepsOnScreenAsync()
    {
        var cards = _list.Cards;
        if (!onScreen) cards.Preparing = Screen.MakeInvisible;
        uint before = Screen.ForegroundProcess();
        _list.Show();
        await _list.KeepOnScreenAsync(_image);
        Check.That(cards.Open.Count == 1 && !_list.IsVisible, "an image stays on the screen when the list goes");
        _list.Show();
        await _list.KeepOnScreenAsync(_long);
        _list.Show();
        await _list.KeepOnScreenAsync(_image);
        Check.Same(2, cards.Open.Count, "each item has only one card");
        var (image, text) = (cards.Open[0], cards.Open[1]);
        Check.That(!LastWindow.IsUsable(Screen.HandleOf(image)) && !LastWindow.IsUsable(0), "a card is never taken for the window to paste into");
        Check.Same(Environment.ProcessPath, Native.ProgramOf(Screen.HandleOf(image)), "the program of a window is known");
        Check.That(image.Topmost && !image.ShowInTaskbar && !image.Bounds.IntersectsWith(text.Bounds) && Screen.ForegroundProcess() == before, "the cards lie in front, beside each other, and take no focus");
        Check.Same(new Int32Rect((int)image.Bounds.X, (int)image.Bounds.Y, (int)image.Bounds.Width, (int)image.Bounds.Height), Screen.BoundsOf(Screen.HandleOf(image)), "a card is where it says");

        var was = image.Bounds;
        image.Grip(new Point(was.X + 10, was.Y + 10));
        image.DragTo(new Point(was.X - 90, was.Y + 60));
        Check.Same(new Rect(was.X - 100, was.Y + 50, was.Width, was.Height), image.Bounds, "a card follows the mouse");
        image.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent });
        image.DragTo(new Point(0, 0));
        Check.That(image.Bounds.X == was.X - 100, "and stays where it is let go");

        was = image.Bounds;
        var middle = new Point(was.X + was.Width / 2, was.Y + was.Height / 2);
        image.Resize(1.3, middle);
        var now = image.Bounds;
        Check.That(now.Width > was.Width * 1.2 && Math.Abs(now.Width / now.Height - was.Width / was.Height) < 0.05
            && Math.Abs(now.X + now.Width / 2 - middle.X) <= 1.5, "the wheel makes it larger around the mouse, in the same shape");
        image.Resize(1000, null);
        var area = Native.WorkAreaOf(Screen.HandleOf(image));
        Check.That(image.Bounds.Width <= area.Width && image.Bounds.Height <= area.Height, "but never larger than the screen");
        image.Resize(0.0001, null);
        Check.That(Math.Max(image.Bounds.Width, image.Bounds.Height) >= 60, "nor too small to be found");

        Inside(image).OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check.That(cards.Open.Count == 1 && cards.Open[0] == text, "its button closes it");
        cards.CloseAll();
        Check.Same(0, cards.Open.Count, "nothing is left of them");
        _list.Show();
        await Task.Delay(100);
    }

    /// <summary>Arrows, boxes and blurred areas on an image, in a window of its own.</summary>
    private async Task DrawsOnImagesAsync()
    {
        if (!onScreen) _list.PreparingEditor = Screen.MakeInvisible;
        var pasted = new List<ClipItem>();
        void Note(IReadOnlyList<ClipItem> items, bool plain, nint target) => pasted.Add(items.Single());
        _list.PasteRequested += Note;
        int count = _store.Items.Count;
        var original = _store.LoadImage(_image)!;
        async Task<ImageEditor> OpenAsync()
        {
            if (!_list.IsVisible) _list.Show();
            _list.StartEditing(_image);
            await Check.Until(() => _list.ImageEditor?.IsVisible == true && !_list.IsVisible, 3000);
            _list.ImageEditor!.UpdateLayout();
            return _list.ImageEditor;
        }
        var editor = await OpenAsync();
        var (bounds, area) = (Screen.BoundsOf(Screen.HandleOf(editor)), Native.WorkAreaOf(Screen.HandleOf(editor)));
        Check.That(!_list.IsVisible && bounds.X >= area.X && bounds.Y >= area.Y && bounds.X + bounds.Width <= area.Right && bounds.Y + bounds.Height <= area.Bottom, $"an image opens in its own window, on the screen ({bounds})");
        var view = Inside(editor).OfType<Viewbox>().Single();
        var paste = Inside(editor).OfType<Button>().Single(b => b.Content is "Paste" or "Copy");
        var picture = view.TransformToAncestor(editor).TransformBounds(new Rect(view.RenderSize));
        var tools = Inside(editor).OfType<RadioButton>().Where(t => t.GroupName == "Tools").ToList();
        Check.That(tools.Count == 3 && tools.All(t => t.IsVisible && picture.Top >= t.TranslatePoint(new Point(0, t.ActualHeight), editor).Y)
            && picture.Bottom <= paste.TranslatePoint(new Point(), editor).Y && picture.Width > 100, "the tools are above the image and the buttons below it");
        var chosen = Inside(tools.Single(t => t.IsChecked == true)).OfType<TextBlock>().Single();
        Check.That(chosen.Foreground is SolidColorBrush ink && ink.Color == ((SolidColorBrush)editor.FindResource("TextOnAccentFillColorPrimaryBrush")).Color, "the name of the chosen tool can be read on its colour");
        var layer = (FrameworkElement)((Grid)view.Child).Children[1];
        Check.That(layer.ActualWidth == _image.Width && layer.ActualHeight == _image.Height, "one unit is one pixel of the image, whatever its size on the screen");

        void Draw(int tool, Point from, Point to)
        {
            tools[tool].IsChecked = true;
            editor.Begin(from);
            editor.DrawTo(new Point(from.X + 1, from.Y + 1));
            editor.DrawTo(to);
            editor.End();
        }
        double w = _image.Width, h = _image.Height;
        var dots = Inside(editor).OfType<RadioButton>().Where(t => t.GroupName == "Colours").ToList();
        var undo = Inside(editor).OfType<Button>().Single(b => b.Content is "Undo");
        Check.That(dots.Count == 6 && dots.All(c => c.IsVisible && c.ActualWidth >= 24) && dots[0].IsChecked == true, "six colours to choose from, red at first");
        foreach (string font in new[] { "Cascadia Mono", "Verdana", "Segoe UI" })
        {
            editor.FontFamily = new FontFamily(font);
            editor.UpdateLayout();
            Check.That(undo.TranslatePoint(new Point(undo.ActualWidth, 0), editor).X <= editor.MinWidth - 20, $"everything fits in the narrowest window ({font})");
        }
        foreach (int i in new[] { 0, 1, 2, 3, 4, 5 })
        {
            dots[i].IsChecked = true;
            Draw(i % 2, new(w * 0.2, h * 0.2), new(w * 0.8, h * 0.8));
        }
        Check.Same("0, 1, 2, 3, 4, 5", string.Join(", ", editor.Marks.Select(m => m.Colour)), "each mark keeps the colour it was drawn in");
        double undoAt = undo.TranslatePoint(new Point(), editor).X;
        tools[2].IsChecked = true;
        editor.UpdateLayout();
        Check.That(dots.All(c => !c.IsVisible) && undo.TranslatePoint(new Point(), editor).X == undoAt, "blur needs no colour, and nothing moves");
        while (editor.Marks.Count > 0) editor.Undo();
        dots[0].IsChecked = true;
        Draw(0, new(w * 0.1, h * 0.9), new(w * 0.5, h * 0.5));
        Draw(1, new(w * 0.9, h * 0.9), new(w * 0.6, h * 0.6));
        Draw(2, new(-50, -50), new(w * 0.4, h * 0.4));
        Draw(0, new(9, 9), new(9.1, 9.1));
        Check.Same("Arrow, Box, Blur", string.Join(", ", editor.Marks.Select(m => m.Tool)), "three marks, and a click alone leaves none");
        Check.Same(new Point(0, 0), editor.Marks[2].From, "a mark ends at the edge of the image");
        editor.Undo();
        Check.Same(2, editor.Marks.Count, "undo takes back the last one");
        Draw(2, new(0, 0), new(w * 0.4, h * 0.4));

        _list.Show();
        _list.StartEditing(_image);
        Check.That(_list.ImageEditor == editor && editor.Marks.Count == 3 && !_list.IsVisible, "editing it again brings back what was drawn");

        await editor.FinishAsync();
        Check.That(_list.ImageEditor == null && pasted.Count == 1 && _store.Items.Count == count + 1, "the marked image is pasted once, and is a new item");
        var made = pasted[0];
        var marked = _store.LoadImage(made)!;
        Check.That(made != _image && made.Width == _image.Width && made.Height == _image.Height && !marked.SequenceEqual(original)
            && _store.LoadImage(_image)!.SequenceEqual(original), "in full size, and the original stays as it is");
        if (TextRecognizer.Language != null)
        {
            var words = string.Join(' ', (await TextRecognizer.ReadWordsAsync(original)).Select(x => x.Text));
            editor = await OpenAsync();
            tools = Inside(editor).OfType<RadioButton>().Where(t => t.GroupName == "Tools").ToList();
            Draw(2, new(0, 0), new(w, h));
            await editor.FinishAsync();
            var left = string.Join(' ', (await TextRecognizer.ReadWordsAsync(_store.LoadImage(pasted[^1])!)).Select(x => x.Text));
            Check.That(words.Contains("48213") && left.Length == 0, $"no text can be read where it is blurred ({words} / {left})");
            _store.Remove(pasted[^1]);
        }

        editor = await OpenAsync();
        await editor.FinishAsync();
        Check.That(pasted[^1] == _image && _store.Items.Count == count + 1, "without a mark the image itself is pasted");
        editor = await OpenAsync();
        tools = Inside(editor).OfType<RadioButton>().Where(t => t.GroupName == "Tools").ToList();
        Draw(1, new(1, 1), new(w, h));
        int before = pasted.Count;
        editor.Cancel();
        Check.That(_list.ImageEditor == null && _list.IsVisible && pasted.Count == before && _store.Items.Count == count + 1, "cancelling goes back to the list and keeps nothing");
        (ImageEditor.Chosen, ImageEditor.ChosenColour) = (MarkTool.Arrow, 0);
        _store.Remove(made);
        _list.PasteRequested -= Note;
        await Task.Delay(100);
    }

    private ClipRow RowOf(ClipItem item) => ((ListBox)_list.FindName("List")).Items.Cast<ClipRow>().First(r => r.Item == item);
    private bool Shows(string name) => ((UIElement)_list.FindName(name)).Visibility == Visibility.Visible;

    private void OpensInTheCentre()
    {
        var window = Screen.HandleOf(_list);
        Native.CentreOnCursorMonitor(window);
        var (bounds, area) = (Screen.BoundsOf(window), Native.WorkAreaOf(window));
        double x = bounds.X + bounds.Width / 2.0 - (area.Left + area.Right) / 2.0, y = bounds.Y + bounds.Height / 2.0 - (area.Top + area.Bottom) / 2.0;
        Check.That(Math.Abs(x) <= 1 && Math.Abs(y) <= 1, $"the window opens in the centre of the screen ({x}, {y} pixels off)");
    }

    private async Task LongLinksAsync()
    {
        var search = (TextBox)_list.FindName("SearchBox");
        var rows = (ListBox)_list.FindName("List");
        double Height(ClipItem item)
        {
            _list.UpdateLayout();
            rows.ScrollIntoView(RowOf(item));
            _list.UpdateLayout();
            return ((FrameworkElement)rows.ItemContainerGenerator.ContainerFromItem(RowOf(item))).ActualHeight;
        }
        var link = _store.Add(ClipItem.FromText("https://example.com/shop/" + string.Concat(Enumerable.Repeat("item-number/", 20)) + "needle"));
        Check.Same(Height(_link), Height(link), "a long link is as high as a short one");
        Check.That(Height(_long) > Height(link), "a long text still gets two lines");

        var text = TextOf("https://example.com/shop");
        Enter(text);
        Check.That(await Check.Until(() => Preview.IsOpen, 3000), "resting on a long link shows all of it");
        Leave(text);
        await Check.Until(() => !Preview.IsOpen, 3000);

        search.Text = "needle";
        Check.That(RowOf(link).Preview is ['…', ..] shown && shown.IndexOf("needle") < 20, "a word found far into a link is in view");
        search.Clear();
        _store.Remove(link);
    }

    private void ClearsAll()
    {
        var search = (TextBox)_list.FindName("SearchBox");
        if (!_link.Pinned) _store.TogglePin(_link);
        int before = _store.Items.Count;
        _list.Delete(_store.Items.First(i => !i.Pinned));
        _list.AskToClear();
        Check.That(Shows("ClearBar") && _store.Items.Count == before - 1, "Clear all asks first");
        Check.Same($"Delete all {before - 2} items? 1 pinned will stay.", ((TextBlock)_list.FindName("ClearText")).Text, "and says what will happen");
        _list.Prepare();
        _list.ClearAll();
        Check.That(!Shows("ClearBar") && _store.Items.Count == before - 1, "without an answer nothing is deleted");
        _list.AskToClear();
        _list.ClearAll();
        Check.That(!Shows("ClearBar") && _store.Items is [var left] && left == _link, "then only the pinned item is left");
        _list.Undo();
        Check.Same(1, _store.Items.Count, "nothing comes back");
        _list.AskToClear();
        Check.That(!Shows("ClearBar"), "with only pinned items there is nothing to ask");
    }

    private void CleansLinks()
    {
        var link = _store.Add(ClipItem.FromText("https://example.com/news?id=7&utm_source=mail"));
        const string clean = "https://example.com/news?id=7";
        Check.Same(clean, _list.ToUse([link]).Text, "a link is pasted without tracking");
        Check.Same(clean + Environment.NewLine + _link.Text, _list.ToUse([link, _link]).Text, "also together with others");
        Check.That(_store.Items.Contains(link) && RowOf(link).Preview.Contains("utm_source"), "the list keeps it as it was copied");
        var opened = new List<Uri>();
        var browse = _list.Browse;
        _list.Browse = opened.Add;
        // Not a click on the text: that depends on the keys the user is holding down.
        _list.BuildMenu(link).Items.OfType<MenuItem>().First(m => (m.Header as string) == "Open link").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); // hides the list
        _list.Browse = browse;
        Check.That(opened is [var uri] && uri.AbsoluteUri == clean, "it is opened without tracking too");
        _list.Show();

        _list.ShowQrCode(link);
        var texts = Inside(_list.Qr.Card).OfType<TextBlock>().Select(t => t.Text).ToList();
        Check.That(_list.Qr is { IsOpen: true, Code: not null } && texts.Contains(clean), "the QR code shows the clean link");
        _list.Hide();
        Check.That(!_list.Qr.IsOpen, "and goes away with the list");
        _list.Show();
        _store.Remove(link);
    }

    private void DragsOut()
    {
        DataObject? dragged = null;
        var (real, result) = (_list.Drag, DragDropEffects.None);
        _list.Drag = data => { dragged = data; return result; };

        _list.DragOut(_image);
        var files = dragged!.GetFileDropList();
        Check.That(dragged.ContainsImage() && files.Count == 1 && File.ReadAllBytes(files[0]!).SequenceEqual(_store.LoadImage(_image)!), "an image is dragged as a picture and as a file");
        File.Delete(files[0]!);

        var before = _store.Items.ToList();
        _list.DragOut(_link);
        Check.That(dragged.GetText() == _link.Text && !dragged.ContainsFileDropList(), "a text is dragged as text");
        Check.That(before.SequenceEqual(_store.Items), "a drag that ends nowhere changes nothing");

        _list.TogglePick(_link);
        _list.TogglePick(_long);
        _list.DragOut(_long);
        Check.Same(_link.Text + Environment.NewLine + _long.Text, dragged.GetText(), "dragging a picked item takes all of them");
        _list.Drag = real;
        _list.Prepare();
        if (!_list.IsVisible) _list.Show(); // it hides after a drag unless it has the focus, which it never has here
    }

    private void PicksSeveral()
    {
        var pastes = new List<IReadOnlyList<ClipItem>>();
        void Note(IReadOnlyList<ClipItem> items, bool plain, nint target) => pastes.Add(items);
        _list.PasteRequested += Note;
        var search = (TextBox)_list.FindName("SearchBox");

        _list.TogglePick(_long);
        _list.TogglePick(_link);
        Check.That(RowOf(_long).PickNumber == 1 && RowOf(_link).PickNumber == 2 && Shows("PickBar"), "picked items are numbered in their order");
        _list.TogglePick(_image);
        Check.Same(0, RowOf(_image).PickNumber, "an image cannot be picked");
        search.Text = "example.com";
        Check.Same(2, RowOf(_link).PickNumber, "searching keeps what was picked");
        search.Clear();
        _list.PastePicked();
        Check.That(pastes is [[var first, var second]] && first == _long && second == _link, "they are pasted together, in that order");
        _list.TogglePick(_long);
        Check.Same(1, RowOf(_link).PickNumber, "picking again takes an item out");
        _list.Delete(_link);
        Check.That(!Shows("PickBar"), "a deleted item is no longer picked");
        _list.Undo();
        _list.TogglePick(_link);
        _list.Prepare();
        Check.That(RowOf(_link).PickNumber == 0 && !Shows("PickBar"), "the next time nothing is picked");
        _list.PasteRequested -= Note;
    }

    private void NamesItems()
    {
        var search = (TextBox)_list.FindName("SearchBox");
        var name = (TextBox)_list.FindName("NameBox");
        var list = (ListBox)_list.FindName("List");
        _list.StartNaming(_link);
        Check.That(Shows("NameBar") && !Shows("KeysBar"), "there is a place to type the name");
        name.Text = " Site ";
        _list.SaveName();
        Check.That(_link is { Name: "Site", Pinned: true } && !Shows("NameBar"), "the item has the name and is pinned");
        search.Text = "site";
        Check.That(list.SelectedItem is ClipRow row && row.Item == _link, "typing the name selects it, ready for Enter");
        search.Clear();
        _list.StartNaming(_long);
        name.Text = "SITE";
        _list.SaveName();
        Check.That(_long.Name == null && Shows("NameBar"), "a name cannot be used twice");
        _list.StartNaming(_link);
        name.Text = "";
        _list.SaveName();
        Check.That(_link.Name == null, "an empty name takes it away");
        _store.TogglePin(_link);
    }

    private async Task TextFromImageAsync()
    {
        if (Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages() == null)
        {
            Console.WriteLine("  skip  text from an image: Windows has no recognition language installed");
            return;
        }
        if (onScreen) await _list.CopyTextFromImageAsync(_image); // uses the clipboard
        string text = onScreen ? Clipboard.GetText() : await TextRecognizer.ReadAsync(_store.LoadImage(_image)!) ?? "";
        Check.Same("Invoice number 48213 / Thank you for your order", text.ReplaceLineEndings(" / "), "text from an image");

        await new ImageTextReader(_store, TextRecognizer.Language, TextRecognizer.ReadWordsAsync).RunAsync();
        var search = (TextBox)_list.FindName("SearchBox");
        var list = (ListBox)_list.FindName("List");
        search.Text = "48213 thank"; // across the line break
        Check.That(list.Items.OfType<ClipRow>().Any(r => r.Item == _image), "searching finds the words in an image");
        search.Text = "invoice";
        _list.UpdateLayout();
        await OpenImageAsync();
        var mark = Inside(Preview.Card).OfType<WordMarks>().First();
        // The picture has "Invoice" near the left edge, in the upper half.
        Check.That(mark.Places is [{ X: > 0.02 and < 0.1, Y: > 0.2 and < 0.5, Width: > 0.05 and < 0.25 }], "the word is marked in the enlarged image");
        Leave(Thumbnail);
        await Task.Delay(700);
        search.Clear();
    }

    /// <summary>With a picture made here in place of the real screen, and without the real clipboard.</summary>
    private async Task ReadsTheScreenAsync()
    {
        var (take, put) = (_list.TakePicture, _list.PutOnClipboard);
        var copied = new List<string>();
        var screen = new ScreenPicture(PictureOfText(), new Rect(0, 0, 640, 200));
        _list.TakePicture = () => screen;
        _list.PutOnClipboard = data => copied.Add(data.GetText());
        _list.PreparingScreen = w => { w.ShowActivated = false; if (!onScreen) Screen.MakeInvisible(w); };
        async Task Open() { _list.Prepare(); _list.Show(); await Task.Delay(100); _ = _list.ReadScreenAsync(); await Task.Delay(100); }
        int before = _store.Items.Count;

        await Open();
        var selection = _list.Selection!;
        Check.That(!_list.IsVisible && selection.IsVisible, "the list makes room for the picture of the screen");
        var place = Screen.BoundsOf(Screen.HandleOf(selection));
        Check.Same(new Int32Rect(0, 0, 640, 200), place, "it covers exactly the whole screen");
        selection.Start(new Point(100, 100));
        selection.DragTo(new Point(102, 101));
        selection.LetGo();
        Check.That(!selection.Chosen.IsCompleted, "a mere click does not end it");

        var clock = Stopwatch.StartNew();
        selection.Start(new Point(320, 84)); // from the bottom right, around the first line only
        selection.DragTo(new Point(24, 50));
        selection.LetGo();
        bool noted = await Check.Until(() => _list.Note != null, 3000);
        Check.That(noted && clock.ElapsedMilliseconds < 1000, $"the text is there at once ({clock.ElapsedMilliseconds} ms)");
        Check.Same("Invoice number 48213", copied.SingleOrDefault(), "only the text in the box is copied");
        Check.That(_store.Items.Count == before + 1 && _store.Items[0].Text == "Invoice number 48213", "and it is the first item in the list");
        Check.That(!selection.IsVisible && _list.Selection == null, "the picture is gone");

        await Open();
        Check.That(_list.Note == null, "the note makes room too");
        _list.Selection!.Start(new Point(500, 5));
        _list.Selection.DragTo(new Point(620, 40));
        _list.Selection.LetGo();
        Check.That(await Check.Until(() => _list.Note != null, 3000) && copied.Count == 1, "a box without text copies nothing and says so");
        Check.That(await Check.Until(() => _list.Note == null, 6000), "the note goes away by itself");

        await Open();
        _list.Selection!.Finish(null);
        await Task.Delay(100);
        Check.That(_list.Selection == null && _list.Note == null && copied.Count == 1, "giving up does nothing");

        _list.Prepare();
        _list.Show();
        _list.TakePicture = () => throw new System.ComponentModel.Win32Exception(5);
        await _list.ReadScreenAsync();
        Check.That(_list.IsVisible && _list.Selection == null, "if Windows does not allow the picture, the list stays");
        (_list.TakePicture, _list.PutOnClipboard, _list.PreparingScreen) = (take, put, null);
        _store.Remove(_store.Items[0]);
        await Task.Delay(200);
    }

    private static BitmapSource PictureOfText()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 640, 200));
            dc.DrawText(new FormattedText("Invoice number 48213\nThank you for your order", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 24, Brushes.Black, 1), new Point(30, 50));
        }
        var bitmap = new RenderTargetBitmap(640, 200, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
