using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TrayFolders;

internal enum TrayEvent { Hover, HoverEnd, Click, ContextMenu }

/// <summary>Owns one notification-area icon per folder and turns shell callbacks into events.</summary>
internal sealed class TrayHost : IDisposable
{
    private const int CallbackMessage = Native.WM_APP + 17;
    /// <summary>The longest tooltip a folder icon gets: its name is cut there, and that is the name the tray shows.</summary>
    internal const int TipMax = 120;
    /// <summary>Screen and settings messages come in bursts: the folder icons are drawn again this long after the last.</summary>
    private const int RedrawDelayMs = 500;
    private readonly HwndSource _source;
    private readonly uint _taskbarCreated;
    private readonly Dictionary<uint, Folder> _folders = new();
    private readonly Dictionary<uint, IntPtr> _icons = new();
    private readonly HashSet<uint> _inTray = new();               // the folder icons Explorer took and still has
    private readonly Dictionary<uint, long> _missing = new();     // the ones it refused, since when
    private readonly HashSet<uint> _promotionChecked = new();
    private readonly DispatcherTimer _retry, _redraw;
    private readonly List<string> _redrawWhy = new();
    private bool _disposed;

    /// <summary>
    /// Only the off-screen tests set this. Every call to Explorer's tray (NIM_ADD, NIM_MODIFY, ...) goes to it
    /// instead, with the folder icon's id and picture, and its answer stands for Explorer's: no real tray icon
    /// is made, and the tests can play an Explorer that is not ready or has forgotten an icon.
    /// </summary>
    internal static Func<int, uint, IntPtr, bool>? ShellOverride = null;

    public event Action<Folder, TrayEvent>? Event;
    public event Action? TaskbarRecreated;
    /// <summary>
    /// The folder icons have to be drawn again, at the size <see cref="IconSize"/> gives now, and handed over with
    /// <see cref="Sync"/>: Explorer restarted (the icons it had are gone, and the new taskbar may have another
    /// scale), or the display, its scale or the size of small icons changed.
    /// </summary>
    public event Action? RedrawNeeded;
    public IntPtr Handle => _source.Handle;

    /// <summary>Show Windows' normal tooltip (the folder name). Off when hovering opens the folder instead.</summary>
    public bool StandardTooltip { get; set; }

    private uint Flags => Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | (StandardTooltip ? 0x80u /* NIF_SHOWTIP */ : 0u);

    public TrayHost()
    {
        // A real (hidden) top-level window: message-only windows never receive Windows' broadcasts ("TaskbarCreated",
        // and the changes of display and settings the folder icons are drawn again for).
        var p = new HwndSourceParameters("TrayFoldersHost")
        {
            Width = 0, Height = 0, PositionX = -32000, PositionY = -32000,
            WindowStyle = unchecked((int)0x80000000),      // WS_POPUP
            ExtendedWindowStyle = 0x00000080,              // WS_EX_TOOLWINDOW
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        _retry = new DispatcherTimer { Interval = RetryDelay(0) };
        _retry.Tick += (_, _) => Retry();
        _redraw = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(RedrawDelayMs) };
        _redraw.Tick += (_, _) => Redraw();
    }

    /// <summary>Icon size Explorer wants for the tray on the taskbar's monitor.</summary>
    public static int IconSize()
    {
        IntPtr tray = TrayAutomation.FindTray();
        uint dpi = tray != IntPtr.Zero ? Native.GetDpiForWindow(tray) : 96;
        if (dpi == 0) dpi = 96;
        int s = Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi);
        return s > 0 ? s : 16;
    }

    /// <summary>Make the tray show exactly these folders. <paramref name="render"/> returns a new HICON per folder.</summary>
    public void Sync(IReadOnlyList<Folder> folders, Func<Folder, IntPtr> render)
    {
        var wanted = folders.ToDictionary(f => f.Uid);
        foreach (uint uid in _folders.Keys.Where(k => !wanted.ContainsKey(k)).ToList())
            Remove(uid);
        foreach (var f in folders) Hand(f, render(f));
    }

    /// <summary>
    /// Draw these folders' icons again (pictures inside them changed: <see cref="LiveIcons"/>), leaving the others
    /// as they are. A folder that has no icon here is left alone: <see cref="Sync"/> decides which ones do.
    /// </summary>
    public void RedrawFolders(IEnumerable<Folder> folders, Func<Folder, IntPtr> render)
    {
        foreach (var f in folders)
            if (_folders.ContainsKey(f.Uid)) Hand(f, render(f));
    }

    private void Hand(Folder f, IntPtr icon)
    {
        _folders[f.Uid] = f;
        _icons.TryGetValue(f.Uid, out IntPtr old);
        _icons[f.Uid] = icon;
        if (!_inTray.Contains(f.Uid))
            Put(f.Uid);
        else
        {
            var data = Data(f.Uid);
            if (!Notify(Native.NIM_MODIFY, ref data))
            {
                // Explorer no longer has it (it restarted without our hearing of it, or dropped the icon)
                _inTray.Remove(f.Uid);
                if (Log.On) Log.Write($"folder icon '{f.Name}': Explorer no longer had it, adding it again");
                Put(f.Uid);
            }
        }
        // only now: Explorer has been handed the new picture
        if (old != IntPtr.Zero) Native.DestroyIcon(old);
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];

    private Native.NOTIFYICONDATA NewData(uint uid) => new()
    {
        cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _source.Handle,
        uID = uid,
        szTip = "", szInfo = "", szInfoTitle = "",
    };

    /// <summary>A folder icon as Explorer gets it: its picture, its name as the tooltip, and where to report to.</summary>
    private Native.NOTIFYICONDATA Data(uint uid)
    {
        var data = NewData(uid);
        data.uFlags = Flags;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icons.TryGetValue(uid, out IntPtr icon) ? icon : IntPtr.Zero;
        data.szTip = _folders.TryGetValue(uid, out var f) ? Trim(f.Name, TipMax) : "";
        return data;
    }

    /// <summary>Every call to Explorer's tray goes through here (see <see cref="ShellOverride"/>).</summary>
    private static bool Notify(int message, ref Native.NOTIFYICONDATA data) =>
        ShellOverride != null ? ShellOverride(message, data.uID, data.hIcon) : Native.Shell_NotifyIcon(message, ref data);

    /// <summary>
    /// Put a folder icon in the tray: add it, or change it if Explorer has it already (an add that went through
    /// although the call timed out, or a "TaskbarCreated" that another program sent). False when Explorer took
    /// neither: it is not ready yet (the user is signing in, or it is restarting), and <see cref="Retry"/> tries
    /// again in a moment. Without that, the icon would stay away until Explorer's next restart.
    /// </summary>
    private bool Put(uint uid)
    {
        var data = Data(uid);
        if (!Notify(Native.NIM_ADD, ref data) && !Notify(Native.NIM_MODIFY, ref data))
        {
            if (_missing.TryAdd(uid, Environment.TickCount64) && Log.On)
                Log.Write($"folder icon '{Name(uid)}': Explorer did not take it (not ready yet?), trying again");
            if (!_retry.IsEnabled)
            {
                _retry.Interval = RetryDelay(0);
                _retry.Start();
            }
            return false;
        }
        // Version 4: richer callbacks (NIN_SELECT, NIN_POPUPOPEN on hover) and no default tooltip, since
        // NIF_SHOWTIP is not set. That hover notification is what opens the folder.
        var v = NewData(uid);
        v.uVersion = Native.NOTIFYICON_VERSION_4;
        Notify(Native.NIM_SETVERSION, ref v);
        _inTray.Add(uid);
        if (_missing.Remove(uid, out long since) && Log.On)
            Log.Write($"folder icon '{Name(uid)}': in the tray now, {(Environment.TickCount64 - since + 500) / 1000} s after Explorer first refused it");
        if (_promotionChecked.Add(uid)) EnsurePromoted(uid);
        return true;
    }

    private string Name(uint uid) => _folders.TryGetValue(uid, out var f) ? f.Name : uid.ToString();

    /// <summary>
    /// How long until the next try for a folder icon Explorer refused: every 2 s for the first two minutes (the
    /// tray can take that long at sign-in), every 30 s after that.
    /// </summary>
    internal static TimeSpan RetryDelay(long missingForMs) => TimeSpan.FromSeconds(missingForMs < 120_000 ? 2 : 30);

    /// <summary>The timer for the folder icons Explorer refused: try them again, and stop once all are in.</summary>
    private void Retry()
    {
        if (_disposed) { _retry.Stop(); return; }
        foreach (uint uid in _missing.Keys.Order().ToList()) Put(uid);
        if (_missing.Count == 0)
        {
            _retry.Stop();
            return;
        }
        _retry.Interval = RetryDelay(Environment.TickCount64 - _missing.Values.Min());
    }

    /// <summary>Draw the folder icons again in a moment; more reasons that come meanwhile make it the same redraw.</summary>
    private void RedrawSoon(string why)
    {
        if (_disposed) return;
        if (!_redrawWhy.Contains(why)) _redrawWhy.Add(why);
        _redraw.Stop();
        _redraw.Start();
    }

    private void Redraw()
    {
        _redraw.Stop();
        if (_disposed) return;
        if (Log.On) Log.Write($"folder icons drawn again: {string.Join(", ", _redrawWhy)}");
        _redrawWhy.Clear();
        // the app draws them and hands them over (Sync): what is not in the tray is added there
        RedrawNeeded?.Invoke();
        // Nobody drew them: after an Explorer restart they still have to go back, with the pictures there are.
        // The ones Explorer refused are already being tried again (Retry).
        foreach (uint uid in _folders.Keys.Where(k => !_inTray.Contains(k) && !_missing.ContainsKey(k)).ToList())
            Put(uid);
    }

    private void Remove(uint uid)
    {
        var data = NewData(uid);
        Notify(Native.NIM_DELETE, ref data);
        _folders.Remove(uid);
        _inTray.Remove(uid);
        _missing.Remove(uid);
        if (_missing.Count == 0) _retry.Stop();
        _promotionChecked.Remove(uid);
        if (_icons.Remove(uid, out IntPtr icon) && icon != IntPtr.Zero) Native.DestroyIcon(icon);
    }

    /// <summary>
    /// Windows 11 parks every new tray icon in the ^ overflow. Wait for Explorer to create the settings entry
    /// for our icon, then mark it "show in tray". Explorer only reads that mark when it starts (tested: neither
    /// a live registry write nor re-adding the icon moves it), so until then the icon stays in the overflow
    /// unless the user drags it out. Done once Explorer has the icon: before, it has no entry to make.
    /// </summary>
    private static void EnsurePromoted(uint uid)
    {
        string? self = Environment.ProcessPath;
        // the off-screen tests' stand-in for Explorer makes no icon, so Windows has no entry to look for
        if (self == null || ShellOverride != null) return;
        Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                await Task.Delay(attempt == 0 ? 250 : 400);
                var mine = TrayRegistry.ReadAll()
                    .Where(e => e.Uid == uid && string.Equals(e.ExePath, self, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (mine.Count == 0) continue;
                foreach (var e in mine.Where(e => e.IsPromoted != true))
                {
                    if (!TrayRegistry.SetPromoted(e.Key, true) && Log.On && TrayRegistry.LastError != null)
                        Log.Write($"folder icon {uid}: Windows refused to set it to show in the tray: {TrayRegistry.LastError}");
                }
                return;
            }
        });
    }

    public bool TryGetRect(Folder f, out Native.RECT rect)
    {
        var id = new Native.NOTIFYICONIDENTIFIER
        {
            cbSize = Marshal.SizeOf<Native.NOTIFYICONIDENTIFIER>(),
            hWnd = _source.Handle,
            uID = f.Uid,
        };
        return Native.Shell_NotifyIconGetRect(ref id, out rect) == 0 && rect.Width > 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            long l = lParam.ToInt64();
            int ev = (int)(l & 0xFFFF);
            uint uid = (uint)((l >> 16) & 0xFFFF);
            if (_folders.TryGetValue(uid, out var folder))
            {
                switch (ev)
                {
                    case Native.NIN_POPUPOPEN:
                    case Native.WM_MOUSEMOVE:
                        Event?.Invoke(folder, TrayEvent.Hover);
                        break;
                    case Native.NIN_POPUPCLOSE:
                        Event?.Invoke(folder, TrayEvent.HoverEnd);
                        break;
                    case Native.NIN_SELECT:
                    case Native.NIN_KEYSELECT:
                        Event?.Invoke(folder, TrayEvent.Click);
                        break;
                    case Native.WM_CONTEXTMENU:
                        Event?.Invoke(folder, TrayEvent.ContextMenu);
                        break;
                }
            }
            handled = true;
        }
        else if (_taskbarCreated != 0 && msg == (int)_taskbarCreated)
        {
            // Explorer restarted: every icon is gone. Ours go back once they are drawn again, at the size the new
            // taskbar wants (an old picture was drawn for the old one). The restart brings a burst of settings
            // messages along (the new taskbar takes its place on the screen), and that is the same redraw.
            _inTray.Clear();
            RedrawSoon("Explorer restarted");
            TaskbarRecreated?.Invoke();
        }
        // This window is a hidden top-level window that nothing owns, so Windows' broadcasts of these reach it.
        else if (msg == Native.WM_DISPLAYCHANGE) RedrawSoon("the display changed");
        else if (msg == Native.WM_DPICHANGED) RedrawSoon("the scale changed");
        else if (msg == Native.WM_SETTINGCHANGE &&
                 wParam.ToInt64() is Native.SPI_SETICONMETRICS or Native.SPI_SETNONCLIENTMETRICS)
            RedrawSoon("icon sizes changed");
        // WM_DPICHANGED comes only when the monitor this window counts as on (the one nearest to its place far
        // outside the screen) gets another scale, and that need not be the taskbar's. A new scale on the
        // taskbar's monitor gives the taskbar another height in pixels, and so the screen's work area changes:
        // that Windows tells every top-level window.
        else if (msg == Native.WM_SETTINGCHANGE && wParam.ToInt64() == Native.SPI_SETWORKAREA)
            RedrawSoon("the work area changed");
        return IntPtr.Zero;
    }

    /// <summary>Native popup menu at the pointer. Returns the chosen command id, or 0.</summary>
    public int ShowMenu(IReadOnlyList<(int id, string text, bool isChecked)> items)
    {
        IntPtr menu = Native.CreatePopupMenu();
        try
        {
            foreach (var (id, text, isChecked) in items)
            {
                if (id == 0) Native.AppendMenu(menu, Native.MF_SEPARATOR, UIntPtr.Zero, null);
                else Native.AppendMenu(menu, Native.MF_STRING | (isChecked ? Native.MF_CHECKED : 0), (UIntPtr)(uint)id, text);
            }
            var pt = Native.CursorPos();
            Native.SetForegroundWindow(_source.Handle);   // required so the menu closes when clicking elsewhere
            int cmd = Native.TrackPopupMenuEx(menu,
                Native.TPM_RETURNCMD | Native.TPM_NONOTIFY | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN,
                pt.X, pt.Y, _source.Handle, IntPtr.Zero);
            Native.PostMessage(_source.Handle, Native.WM_NULL, IntPtr.Zero, IntPtr.Zero);
            return cmd;
        }
        finally { Native.DestroyMenu(menu); }
    }

    public void Dispose()
    {
        _disposed = true;
        _retry.Stop();
        _redraw.Stop();
        foreach (uint uid in _folders.Keys.ToList()) Remove(uid);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
