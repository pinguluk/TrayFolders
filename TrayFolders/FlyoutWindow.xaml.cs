using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TrayFolders;

internal sealed class FlyoutTile : INotifyPropertyChanged
{
    public required FolderItem Item { get; init; }
    public string Title => Item.Title;
    public ImageSource? Picture { get; init; }

    private double _opacity = 1;
    public double Opacity
    {
        get => _opacity;
        set { _opacity = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Opacity))); }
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
    private List<FlyoutTile> _tiles = new();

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

    private void ApplyTheme()
    {
        bool light = Gfx.TaskbarIsLight();
        Color ink = light ? Colors.Black : Colors.White;
        Card.Background = new SolidColorBrush(light ? Color.FromArgb(0xF7, 0xF3, 0xF3, 0xF6) : Color.FromArgb(0xF5, 0x20, 0x20, 0x28));
        Card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, ink.R, ink.G, ink.B));
        var fore = new SolidColorBrush(ink);
        Header.Foreground = fore;
        EmptyText.Foreground = fore;
        Resources["TileHover"] = new SolidColorBrush(Color.FromArgb(0x26, ink.R, ink.G, ink.B));
        Resources["TilePressed"] = new SolidColorBrush(Color.FromArgb(0x14, ink.R, ink.G, ink.B));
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
        ApplyTheme();

        _tiles = folder.Items.Select(i => new FlyoutTile { Item = i, Picture = Gfx.PictureFor(i, entries) }).ToList();
        Tiles.ItemsSource = _tiles;
        int n = _tiles.Count;
        int cols = n <= 4 ? Math.Max(n, 1) : Math.Min(6, (int)Math.Ceiling(Math.Sqrt(n)));
        Tiles.Width = cols * 40;
        Header.Text = folder.Name;
        Header.Width = Math.Max(150, cols * 40 - 12);   // fixed, so the card doesn't resize as the text changes
        EmptyText.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;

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
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(90)));
            });
        });
        PressedSinceLastTick();   // forget clicks from before the flyout opened
        _watch.Start();
        DimStoppedApps(_tiles);
    }

    /// <summary>Icons whose app is not running are drawn faded (clicking them starts the app).</summary>
    private async void DimStoppedApps(List<FlyoutTile> tiles)
    {
        try
        {
            var running = await Task.Run(ProcessSnapshot.RunningPaths);
            foreach (var t in tiles)
                t.Opacity = running.Contains(t.Item.ExePath) ? 1 : 0.4;
        }
        catch { }
    }

    private void Place()
    {
        if (_hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var wr)) return;
        int w = wr.Width, h = wr.Height;
        Native.RECT anchor;
        if (_hasIconRect) anchor = _iconRect;
        else
        {
            var p = Native.CursorPos();
            anchor = new Native.RECT { Left = p.X - 8, Top = p.Y - 8, Right = p.X + 8, Bottom = p.Y + 8 };
        }
        int ax = anchor.Left + anchor.Width / 2, ay = anchor.Top + anchor.Height / 2;
        var (mon, work, scale) = Native.MonitorAt(ax, ay);
        int m = (int)Math.Round(ShadowMargin * scale), gap = (int)Math.Round(Gap * scale);

        int x, y;
        if (anchor.Top >= work.Bottom - 2 || !_hasIconRect)      // taskbar at the bottom (or unknown): open upwards
        {
            x = ax - w / 2;
            y = Math.Min(anchor.Top, work.Bottom) - gap - (h - m);
        }
        else if (anchor.Bottom <= work.Top + 2)                  // taskbar at the top
        {
            x = ax - w / 2;
            y = Math.Max(anchor.Bottom, work.Top) + gap - m;
        }
        else if (anchor.Left >= work.Right - 2)                  // taskbar on the right
        {
            x = Math.Min(anchor.Left, work.Right) - gap - (w - m);
            y = ay - h / 2;
        }
        else                                                     // taskbar on the left
        {
            x = Math.Max(anchor.Right, work.Left) + gap - m;
            y = ay - h / 2;
        }
        // keep the visible card (window minus shadow margin) on this monitor
        x = Math.Clamp(x, mon.Left + 4 - m, Math.Max(mon.Left + 4 - m, mon.Right - 4 + m - w));
        y = Math.Clamp(y, mon.Top + 4 - m, Math.Max(mon.Top + 4 - m, mon.Bottom - 4 + m - h));
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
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
        if (_busy > 0) { _outsideSince = -1; return; }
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
