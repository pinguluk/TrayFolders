using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TrayFolders;

internal sealed class FlyoutTile : INotifyPropertyChanged
{
    public required FolderItem Item { get; init; }
    /// <summary>The name under the icon and at the top while the pointer is on it: the user's own for it, or the app's.</summary>
    public string Title => Item.ShownName;
    /// <summary>Only for an icon with a name of the user's own: that name, and what the app calls it.</summary>
    public string? Tip => Item.HasOwnName ? $"{Item.Name}\nThe app calls it: {Item.Title}" : null;
    public string AppName => Item.HasOwnName ? $"The app calls it: {Item.Title}" : "";
    private ImageSource? _picture;
    /// <summary>Set again while the folder is open when the app gives its icon a new picture (live icons).</summary>
    public ImageSource? Picture
    {
        get => _picture;
        set
        {
            if (ReferenceEquals(_picture, value)) return;
            _picture = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Picture)));
        }
    }

    private double _opacity = 1;
    public double Opacity
    {
        get => _opacity;
        set { _opacity = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Opacity))); }
    }

    private bool _dragging;
    /// <summary>The user is dragging this icon to another place in the folder.</summary>
    public bool Dragging
    {
        get => _dragging;
        set { _dragging = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Dragging))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>The folder's contents, shown above its tray icon. Never takes focus, so typing elsewhere is not interrupted.</summary>
internal partial class FlyoutWindow : Window
{
    private const double ShadowMargin = 14;   // must match Card.Margin in XAML
    private const double Gap = 6;             // DIPs between the tray icon and the card

    private readonly DispatcherTimer _watch;
    private DispatcherTimer? _closeTimer, _statusTimer;
    private IntPtr _hwnd;
    private Native.RECT _iconRect;
    private bool _hasIconRect;
    private long _outsideSince = -1;
    private int _busy;
    private bool _listening;
    private long _quietUntil;      // clicks we inject ourselves while forwarding must not close the flyout
    private FolderItem? _lastItem;
    private long _lastClickTick;
    /// <summary>The user dragged the icons of the open folder into another order (already written to the folder).</summary>
    internal event Action<Folder>? Reordered;

    private ObservableCollection<FlyoutTile> _tiles = new();
    private double _tileW = 40, _tileH = 40;      // one icon's cell, in device-independent pixels
    private int _cols = 1;

    // dragging an icon to another place in the folder
    private FlyoutTile? _pressTile;               // the icon the left button went down on
    private FrameworkElement? _pressElement;      // ... and its button
    private Point _pressAt;                       // where it went down, measured from the icons' top left
    private bool _dragging;
    private int _dropAt = -1;                     // while dragging: it would land in front of the icon with this number
    private DragGhost? _ghost;                    // the copy that follows the pointer

    // After a right click the clicked app's menu counts as part of the folder (see MenuUp).
    private const int MenuPatienceMs = 3000;      // how long an app may take to put its menu up
    private const int MenuLongestMs = 180_000;    // a "menu" that never goes away is something else
    private HashSet<IntPtr>? _menuBefore;         // what was on screen before the right click; null: no menu expected
    private string[] _menuApps = Array.Empty<string>();
    private readonly Dictionary<uint, bool> _menuRelated = new();
    private readonly List<IntPtr> _menuWindows = new();
    private long _menuSince;
    private bool _menuSeen;
    private IntPtr _behind;                       // the menu window the folder has stepped behind
    private bool _clicked;                        // a click was passed on while the folder has been open (for the log)

    public Folder? Folder { get; private set; }
    public bool Pinned { get; set; }

    public FlyoutWindow()
    {
        InitializeComponent();
        _watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        _watch.Tick += (_, _) => Watch();
        // the card grows and shrinks (status line): keep it sitting on the taskbar edge
        SizeChanged += (_, _) => { if (IsVisible) Dispatcher.BeginInvoke(DispatcherPriority.Background, Place); };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE,
                new IntPtr(ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        };
    }

    /// <summary>
    /// While the flyout is open Windows tells it about every mouse button press (raw input), wherever it lands.
    /// Polling the button state is not enough: a quick click is over between two polls. Nothing is recorded;
    /// a press outside the flyout closes it.
    /// </summary>
    private void ListenForClicks(bool on)
    {
        if (_hwnd == IntPtr.Zero || on == _listening) return;
        if (Native.ListenForMouse(_hwnd, on)) _listening = on;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_INPUT && IsVisible && _busy == 0 && Environment.TickCount64 >= _quietUntil &&
            Native.IsMouseButtonDown(lParam) && !PointerInside())
        {
            if (MenuUp() && PointerOnMenu()) _quietUntil = Environment.TickCount64 + 400;   // choosing from the app's menu
            else CloseFlyout("a click elsewhere");
        }
        return IntPtr.Zero;   // not handled: Windows still has to release the input data
    }

    /// <summary>
    /// Sizes from the settings: how big the icons are, whether their names show, how many go in a row.
    /// (The colours are the theme's and need nothing here.)
    /// </summary>
    private void ApplyLook(int count)
    {
        var cfg = App.Config;
        double icon = cfg.IconSize;
        _tileW = cfg.ShowNames ? Math.Max(icon + 24, 74) : icon + 24;
        _tileH = icon + 24 + (cfg.ShowNames ? 30 : 0);
        Resources["TileW"] = _tileW;
        Resources["TileH"] = _tileH;
        Resources["IconPx"] = icon;
        Resources["BackdropPx"] = icon + 8;
        Resources["NameVis"] = cfg.ShowNames ? Visibility.Visible : Visibility.Collapsed;
        _cols = count <= 0 ? 1
              : cfg.Columns > 0 ? Math.Min(cfg.Columns, count)
              : count <= 4 ? count : Math.Min(6, (int)Math.Ceiling(Math.Sqrt(count)));
    }

    public void ShowFor(Folder folder, Native.RECT? iconRect, bool pinned, IReadOnlyList<TrayRegEntry> entries)
    {
        Folder = folder;
        Pinned = pinned;
        _hasIconRect = iconRect.HasValue;
        _iconRect = iconRect ?? default;
        _outsideSince = -1;
        _lastItem = null;
        _clicked = false;
        _closeTimer?.Stop();
        ForgetMenu();
        HideStatus();
        EndDrag();
        Fill(folder, entries);

        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (!IsVisible) Show();
        ListenForClicks(true);
        // layout first, then place (twice: moving to a monitor with another DPI changes our pixel size)
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Place();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                Place();
                Appear();
            });
        });
        PressedSinceLastTick();   // forget clicks from before the flyout opened
        _watch.Start();
        DimClosedApps(_tiles.ToList(), entries);
    }

    /// <summary>
    /// The card comes into view where it was placed: fading in over 90 ms, or at once when Windows is set to show
    /// no animations (Themes.Motion). It goes at once in both cases.
    /// </summary>
    internal void Appear()
    {
        BeginAnimation(OpacityProperty, null);
        if (Themes.Motion) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(90)));
        else Opacity = 1;
    }

    /// <summary>Show the icons' pictures as they are now: an app gave its icon a new one (<see cref="LiveIcons"/>).</summary>
    internal void RefreshPictures(IReadOnlyList<TrayRegEntry> entries)
    {
        foreach (var tile in _tiles) tile.Picture = Gfx.PictureFor(tile.Item, entries);
    }

    /// <summary>
    /// A picture of a folder as it would open with the settings as they are now, for the preview on the settings
    /// page. Nothing comes on screen: a pop-up of its own is filled, laid out in memory, drawn and dropped.
    /// <paramref name="running"/> says which programs count as running. Also returns the middle of the first icon.
    /// </summary>
    internal static (BitmapSource Picture, Point FirstIcon)? Picture(Folder folder, IReadOnlyList<TrayRegEntry> entries,
                                                                     ISet<string> running, DpiScale dpi)
    {
        FlyoutWindow? w = null;
        try
        {
            w = new FlyoutWindow();
            w.Fill(folder, entries, running);
            if (w.Content is not FrameworkElement card) return null;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));   // its margin, where the shadow falls, is part of that
            card.UpdateLayout();
            var size = card.DesiredSize;
            if (size.Width < 1 || size.Height < 1) return null;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
                                             96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bmp.Render(card);
            bmp.Freeze();
            var first = w._tiles.Count > 0
                ? w.Tiles.TranslatePoint(new Point(w._tileW / 2, (App.Config.IconSize + 24) / 2.0), card)
                : new Point(card.ActualWidth / 2, card.ActualHeight / 2);
            // the card was arranged inside its margin; the picture starts at the margin's outer corner
            return (bmp, new Point(first.X + card.Margin.Left, first.Y + card.Margin.Top));
        }
        catch { return null; }
        finally
        {
            try { w?.Close(); } catch { }
        }
    }

    /// <summary>
    /// Put a folder's icons on the card, at the size and in the rows the settings ask for. With
    /// <paramref name="running"/> given, that is taken as the programs that run (the preview's example).
    /// </summary>
    private void Fill(Folder folder, IReadOnlyList<TrayRegEntry> entries, ISet<string>? running = null)
    {
        // An icon whose app is closed (Explorer has no tray icon for it: IconLocator.Present) is drawn faded
        // (DimClosedApps), or left out if its switch or the setting for all says so. What is left out has to be
        // known before the card is laid out, so only then is Explorer asked here, before anything shows.
        IEnumerable<FolderItem> shown = folder.Items;
        bool all = App.Config.HideClosedApps, given = running != null;
        if (given || all || folder.Items.Any(i => i.HideWhenClosed))
        {
            try
            {
                var there = given ? folder.Items.Where(i => running!.Contains(i.ExePath)).ToHashSet()
                                  : IconLocator.Present(folder.Items, entries);
                shown = folder.Items.Where(i => !(all || i.HideWhenClosed) || there.Contains(i)).ToList();
            }
            catch { }   // then they are all shown
        }
        _tiles = new ObservableCollection<FlyoutTile>(
            shown.Select(i => new FlyoutTile
            {
                Item = i, Picture = Gfx.PictureFor(i, entries),
                Opacity = given && !running!.Contains(i.ExePath) ? 0.4 : 1,
            }));
        int n = _tiles.Count;
        EmptyText.Text = Ui.Text(folder.Items.Count == 0 ? "Empty folder. Right-click its icon, then Folder settings."
                                                         : "None of this folder's apps is open right now.");
        ApplyLook(n);
        Tiles.ItemsSource = _tiles;
        Tiles.Width = _cols * _tileW;
        Header.Text = folder.Name;
        Header.Width = Math.Max(150, _cols * _tileW - 12);   // fixed, so the card doesn't resize as the text changes
        EmptyText.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Icons of apps that are closed are drawn faded (clicking one starts the app). Closed: Explorer has no tray
    /// icon for it now, because it is not running or runs in the background without one.
    /// </summary>
    private async void DimClosedApps(List<FlyoutTile> tiles, IReadOnlyList<TrayRegEntry> entries)
    {
        try
        {
            var items = tiles.Select(t => t.Item).ToList();
            var there = await Task.Run(() => IconLocator.Present(items, entries));
            foreach (var t in tiles)
                t.Opacity = there.Contains(t.Item) ? 1 : 0.4;
        }
        catch { }
    }

    private void Place()
    {
        if (_hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var wr)) return;
        Native.RECT anchor;
        if (_hasIconRect) anchor = _iconRect;
        else
        {
            var p = Native.CursorPos();
            anchor = new Native.RECT { Left = p.X - 8, Top = p.Y - 8, Right = p.X + 8, Bottom = p.Y + 8 };
        }
        var (mon, work, scale) = Native.MonitorAt(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2);
        int m = (int)Math.Round(ShadowMargin * scale), gap = (int)Math.Round(Gap * scale);
        var (x, y) = PlaceCard(Rect(anchor), Rect(work), Rect(mon), wr.Width, wr.Height, m, gap, _hasIconRect);
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);

        static Int32Rect Rect(Native.RECT r) => new(r.Left, r.Top, r.Width, r.Height);
    }

    private enum Side { Bottom, Top, Right, Left }

    /// <summary>
    /// Where the pop-up's window goes (its top left corner), all in physical pixels: on the side of the folder
    /// icon away from the taskbar, then kept on the monitor. <paramref name="anchor"/> is the icon, or a small
    /// square around the pointer when <paramref name="hasIconRect"/> is false; <paramref name="w"/> and
    /// <paramref name="h"/> are the window's size with its shadow margin <paramref name="m"/>.
    /// The taskbar is on the side where the icon lies outside the work area. A taskbar that hides itself leaves
    /// the work area the whole monitor: then it is on the monitor's edge nearest to the icon.
    /// </summary>
    internal static (int X, int Y) PlaceCard(Int32Rect anchor, Int32Rect work, Int32Rect mon, int w, int h, int m, int gap, bool hasIconRect)
    {
        int aLeft = anchor.X, aTop = anchor.Y, aRight = anchor.X + anchor.Width, aBottom = anchor.Y + anchor.Height;
        int workLeft = work.X, workTop = work.Y, workRight = work.X + work.Width, workBottom = work.Y + work.Height;
        int monLeft = mon.X, monTop = mon.Y, monRight = mon.X + mon.Width, monBottom = mon.Y + mon.Height;
        int ax = aLeft + anchor.Width / 2, ay = aTop + anchor.Height / 2;

        Side side;
        if (!hasIconRect || aTop >= workBottom - 2) side = Side.Bottom;   // or unknown: open upwards
        else if (aBottom <= workTop + 2) side = Side.Top;
        else if (aLeft >= workRight - 2) side = Side.Right;
        else if (aRight <= workLeft + 2) side = Side.Left;
        else
        {
            // the icon is inside the work area: the taskbar hides itself. Ties go to the bottom, then top, right, left.
            int toBottom = monBottom - ay, toTop = ay - monTop, toRight = monRight - ax, toLeft = ax - monLeft;
            int least = Math.Min(Math.Min(toBottom, toTop), Math.Min(toRight, toLeft));
            side = toBottom == least ? Side.Bottom : toTop == least ? Side.Top : toRight == least ? Side.Right : Side.Left;
        }

        int x, y;
        switch (side)
        {
            case Side.Bottom:
                x = ax - w / 2;
                y = Math.Min(aTop, workBottom) - gap - (h - m);
                break;
            case Side.Top:
                x = ax - w / 2;
                y = Math.Max(aBottom, workTop) + gap - m;
                break;
            case Side.Right:
                x = Math.Min(aLeft, workRight) - gap - (w - m);
                y = ay - h / 2;
                break;
            default:
                x = Math.Max(aRight, workLeft) + gap - m;
                y = ay - h / 2;
                break;
        }
        // keep the visible card (window minus shadow margin) on this monitor
        x = Math.Clamp(x, monLeft + 4 - m, Math.Max(monLeft + 4 - m, monRight - 4 + m - w));
        y = Math.Clamp(y, monTop + 4 - m, Math.Max(monTop + 4 - m, monBottom - 4 + m - h));
        return (x, y);
    }

    private Native.RECT CardRect()
    {
        Native.GetWindowRect(_hwnd, out var wr);
        double scale = Native.MonitorAt(wr.Left + wr.Width / 2, wr.Top + wr.Height / 2).scale;
        int m = (int)Math.Round(ShadowMargin * scale);
        return new Native.RECT { Left = wr.Left + m, Top = wr.Top + m, Right = wr.Right - m, Bottom = wr.Bottom - m };
    }

    /// <summary>Close when the pointer wanders off (hover mode) or a click lands elsewhere (any mode).</summary>
    private void Watch()
    {
        if (!IsVisible || _hwnd == IntPtr.Zero) { _watch.Stop(); return; }
        // asked on every tick, also while the pointer is inside, so a click on a tile is never counted later
        bool pressed = PressedSinceLastTick();
        // while an icon is being dragged the button is down and the pointer may well be outside the card
        if (_busy > 0 || _dragging) { _outsideSince = -1; return; }
        bool menu = MenuUp();
        if (PointerInside()) { _outsideSince = -1; return; }

        long now = Environment.TickCount64;
        if (menu && PointerOnMenu())
        {
            if (pressed) _quietUntil = now + 400;   // choosing from the app's menu is not a click elsewhere
            _outsideSince = -1;
            return;
        }
        if (pressed && now >= _quietUntil) { CloseFlyout("a click elsewhere"); return; }   // backup for the raw-input listener
        if (menu) { _outsideSince = -1; return; }
        if (Pinned) return;
        if (_outsideSince < 0) _outsideSince = now;
        else if (now - _outsideSince > 320) CloseFlyout("the pointer left");
    }

    /// <summary>
    /// After a right click the clicked app's menu belongs to the folder: the folder stays while that menu shows,
    /// and choosing from it does not count as a click elsewhere. True while the menu is up or may still come.
    /// </summary>
    private bool MenuUp()
    {
        if (_menuBefore == null) return false;
        long waited = Environment.TickCount64 - _menuSince;
        _menuWindows.Clear();
        foreach (var (h, popup) in OverflowSession.NewWindows(_menuBefore, _menuApps, _menuRelated))
            if (popup) _menuWindows.Add(h);
        if (_menuWindows.Count > 0 && waited < MenuLongestMs)
        {
            if (!_menuSeen && Log.On) Log.Write($"  folder: the app's menu is up after {waited} ms, staying open with it");
            _menuSeen = true;
            StepBehind(_menuWindows[^1]);   // the rearmost of them
            return true;
        }
        if (!_menuSeen && waited <= MenuPatienceMs) return true;   // not up yet
        if (Log.On) Log.Write(_menuSeen ? "  folder: the app's menu is gone" : "  folder: the app showed no menu");
        ForgetMenu();
        _outsideSince = -1;
        return false;
    }

    private bool PointerOnMenu()
    {
        var p = Native.CursorPos();
        foreach (IntPtr h in _menuWindows)
            if (Native.GetWindowRect(h, out var r) && r.Inflate(2).Contains(p.X, p.Y)) return true;
        return false;
    }

    /// <summary>A right click went to this app: from now on its menu is part of the folder.</summary>
    private void ExpectMenu(HashSet<IntPtr> before, string exePath)
    {
        if (!IsVisible) return;
        _menuBefore = before;
        _menuApps = new[] { exePath };
        _menuRelated.Clear();
        _menuWindows.Clear();
        _menuSeen = false;
        _menuSince = Environment.TickCount64;
        _outsideSince = -1;
    }

    /// <summary>
    /// The app's menu opens at the pointer, and the pointer is over the folder: the menu has to be in front.
    /// A menu that is not an always-on-top window would open behind the folder, so the folder steps right
    /// behind the menu for as long as that shows.
    /// </summary>
    private void StepBehind(IntPtr menu)
    {
        if (menu == _behind || _hwnd == IntPtr.Zero) return;
        _behind = menu;
        Native.SetWindowPos(_hwnd, menu, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private void ForgetMenu()
    {
        _menuBefore = null;
        _menuWindows.Clear();
        _menuRelated.Clear();
        _menuSeen = false;
        if (_behind == IntPtr.Zero) return;
        _behind = IntPtr.Zero;      // back in front of everything
        if (_hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>Over the card, over the folder's tray icon, or on the way between the two.</summary>
    private bool PointerInside()
    {
        var p = Native.CursorPos();
        var card = CardRect().Inflate(6);
        if (card.Contains(p.X, p.Y)) return true;
        if (!_hasIconRect) return false;
        // the icon itself, plus the strip between icon and card so the pointer can travel across the gap
        var hull = Native.RECT.Union(card, _iconRect);
        var icon = _iconRect.Inflate(3);
        bool inGap = hull.Contains(p.X, p.Y) &&
                     (p.Y < _iconRect.Top && p.Y >= card.Bottom || p.Y >= _iconRect.Bottom && p.Y < card.Top ||
                      p.X < _iconRect.Left && p.X >= card.Right || p.X >= _iconRect.Right && p.X < card.Left);
        return icon.Contains(p.X, p.Y) || inGap;
    }

    /// <summary>Any mouse button down now or clicked since the last call (a quick click is shorter than one tick).</summary>
    private static bool PressedSinceLastTick() =>
        Native.DownOrPressed(Native.VK_LBUTTON) | Native.DownOrPressed(Native.VK_RBUTTON) | Native.DownOrPressed(Native.VK_MBUTTON);

    public void CloseFlyout(string? why = null)
    {
        _watch.Stop();
        _closeTimer?.Stop();
        EndDrag();
        ForgetMenu();
        ListenForClicks(false);
        Pinned = false;
        if (!IsVisible) return;
        if (why != null && _clicked && Log.On) Log.Write($"  folder closed: {why}");
        Hide();
    }

    private void Tile_Enter(object sender, MouseEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FlyoutTile tile) Header.Text = tile.Title;
    }

    private void Tile_Leave(object sender, MouseEventArgs e) => Header.Text = Folder?.Name ?? "";

    // ---- dragging an icon to another place in the folder -----------------------------------------------------
    //
    // It works like dragging an icon in Windows' own tray. Press an icon and move: the icon stays where it is,
    // faded, a copy of it follows the pointer, and a bar between two icons shows where it would land. Nothing
    // moves until the button is let go; then the icon goes there and the others close up. A press that does not
    // move stays an ordinary click.

    private void Tile_Down(object sender, MouseButtonEventArgs e)
    {
        _pressElement = sender as FrameworkElement;
        _pressTile = _pressElement?.DataContext as FlyoutTile;
        _pressAt = e.GetPosition(Tiles);
        _dragging = false;
        _dropAt = -1;
    }

    private void Tiles_MouseMove(object sender, MouseEventArgs e)
    {
        if (_pressTile == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(drop: true); return; }   // let go without our seeing it
        var p = e.GetPosition(Tiles);
        if (!_dragging)
        {
            if (_tiles.Count < 2 || _busy > 0) return;
            if (Math.Abs(p.X - _pressAt.X) < 5 && Math.Abs(p.Y - _pressAt.Y) < 5) return;
            BeginDrag();
        }
        DragTo(p);
        _ghost?.Follow();
    }

    private void BeginDrag()
    {
        if (_pressTile == null || _dragging) return;
        _dragging = true;
        _ghost = CarryIcon();   // before the icon fades
        _pressTile.Dragging = true;
        _closeTimer?.Stop();
        Header.Text = Ui.Text("Drop where it should go");
        // Last, with everything in place: taking the mouse makes WPF report a mouse move at once, which comes
        // back into Tiles_MouseMove before this call returns. It also takes the press away from the icon's
        // button, so letting go is not a click.
        Tiles.CaptureMouse();
    }

    /// <summary>A copy of the pressed icon's picture, held where the button went down on it.</summary>
    private DragGhost? CarryIcon()
    {
        try
        {
            if (_pressElement == null) return null;
            // the picture with its backdrop, not the whole cell with its hover colour
            FrameworkElement what = _pressElement;
            if (FirstImage(_pressElement) is { } image) what = VisualTreeHelper.GetParent(image) as FrameworkElement ?? image;
            var corner = what.TranslatePoint(new Point(0, 0), Tiles);
            return DragGhost.Carry(what, new Point(_pressAt.X - corner.X, _pressAt.Y - corner.Y));
        }
        catch { return null; }   // then it is dragged without a copy
    }

    private static Image? FirstImage(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Image image) return image;
            if (FirstImage(child) is { } deeper) return deeper;
        }
        return null;
    }

    /// <summary>
    /// The pointer is at <paramref name="p"/> (measured from the icons' top left): find the gap between two icons
    /// that is nearest to it, in the row it is in, and stand the bar there. Nothing moves yet.
    /// </summary>
    private void DragTo(Point p)
    {
        if (!_dragging || _pressTile == null) return;
        int count = _tiles.Count, rows = (count + _cols - 1) / _cols;
        int row = Math.Clamp((int)Math.Floor(p.Y / _tileH), 0, rows - 1);
        int inRow = Math.Min(_cols, count - row * _cols);                    // the last row may be shorter
        int gap = Math.Clamp((int)Math.Floor(p.X / _tileW + 0.5), 0, inRow); // 0: in front of the row's first icon
        _dropAt = row * _cols + gap;
        DropBar.Height = Math.Max(8, _tileH - 10);
        Canvas.SetLeft(DropBar, gap * _tileW - DropBar.Width / 2);
        Canvas.SetTop(DropBar, row * _tileH + 5);
        DropBar.Visibility = Visibility.Visible;
    }

    private void Tiles_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging) e.Handled = true;
        EndDrag(drop: true);
    }

    private void Tiles_LostCapture(object sender, MouseEventArgs e)
    {
        if (_dragging && !Tiles.IsMouseCaptured) EndDrag();
    }

    /// <summary>The drag is over. With <paramref name="drop"/> the icon goes where the bar stands; without, it stays.</summary>
    private void EndDrag(bool drop = false)
    {
        var tile = _pressTile;
        _pressTile = null;
        _pressElement = null;
        if (!_dragging) return;
        _dragging = false;
        int at = _dropAt;
        _dropAt = -1;
        _ghost?.Close();
        _ghost = null;
        DropBar.Visibility = Visibility.Collapsed;
        if (tile != null) tile.Dragging = false;
        if (Tiles.IsMouseCaptured) Tiles.ReleaseMouseCapture();
        Header.Text = Folder?.Name ?? "";
        _quietUntil = Environment.TickCount64 + 250;   // letting go outside the card is not a click elsewhere
        _outsideSince = -1;
        if (!drop || tile == null || Folder == null || at < 0) return;
        int from = _tiles.IndexOf(tile);
        if (from < 0) return;
        int to = Math.Clamp(at > from ? at - 1 : at, 0, _tiles.Count - 1);   // taking it out moves the later ones up by one
        if (to == from) return;                                              // dropped beside its own place
        // the folder may have changed meanwhile (the settings window is a second place to edit it)
        var shown = new HashSet<FolderItem>(_tiles.Select(t => t.Item));
        if (shown.Count != _tiles.Count || !shown.All(Folder.Items.Contains)) return;
        _tiles.Move(from, to);
        // Icons that are left out of the pop-up (their app is not running) keep their places in the folder: the
        // ones that are shown take, in their new order, the places the shown ones had.
        var order = new Queue<FolderItem>(_tiles.Select(t => t.Item));
        for (int i = 0; i < Folder.Items.Count; i++)
            if (shown.Contains(Folder.Items[i])) Folder.Items[i] = order.Dequeue();
        if (Log.On) Log.Write($"folder '{Folder.Name}': icons put in a new order by dragging");
        Reordered?.Invoke(Folder);
    }

    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlyoutTile tile) return;
        long now = Environment.TickCount64;
        bool isDouble = ReferenceEquals(_lastItem, tile.Item) && now - _lastClickTick <= Native.GetDoubleClickTime();
        _lastItem = isDouble ? null : tile.Item;
        _lastClickTick = now;
        Forward(tile, isDouble ? ClickKind.Double : ClickKind.Left);
    }

    private void Tile_RightUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FlyoutTile tile) return;
        e.Handled = true;
        Forward(tile, ClickKind.Right);
    }

    private async void Forward(FlyoutTile tile, ClickKind kind)
    {
        // We just received the user's click, so we may hand the right to come to the foreground to the target app.
        Native.AllowSetForegroundWindow(Native.ASFW_ANY);
        _closeTimer?.Stop();
        HideStatus();
        ForgetMenu();
        _clicked = true;
        // a right click makes the app put up its menu: note what is on screen now, to tell that menu from the rest
        var before = kind == ClickKind.Right ? Native.VisibleTopLevels() : null;
        _busy++;
        ForwardResult result;
        try { result = await Task.Run(() => TrayAutomation.Forward(tile.Item, kind, App.Config)); }
        catch { result = ForwardResult.Failed; }
        finally { _busy--; _quietUntil = Environment.TickCount64 + 250; }

        if (result is ForwardResult.NotFound or ForwardResult.Failed)
        {
            ShowStatus($"Couldn't reach “{tile.Title}”. Is its tray icon still there?");
            return;
        }
        if (kind == ClickKind.Right)
        {
            // the folder stays: the app's menu belongs to it while it shows, and another icon may be next
            ExpectMenu(before!, tile.Item.ExePath);
            return;
        }
        if (kind != ClickKind.Left) { CloseFlyout("after a double click"); return; }
        if (!App.Config.CloseAfterClick) return;   // stays until a click elsewhere (or, opened by hover, until the pointer leaves)

        // stay a moment so a second click can become a double click
        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Native.GetDoubleClickTime() + 80) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer?.Stop();
            if (_busy == 0) CloseFlyout("after a left click");
        };
        _closeTimer.Start();
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusText.Visibility = Visibility.Visible;
        _statusTimer?.Stop();
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _statusTimer.Tick += (_, _) => HideStatus();
        _statusTimer.Start();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, Place);
    }

    private void HideStatus()
    {
        _statusTimer?.Stop();
        StatusText.Visibility = Visibility.Collapsed;
    }
}
