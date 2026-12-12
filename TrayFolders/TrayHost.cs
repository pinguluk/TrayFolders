using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace TrayFolders;

internal enum TrayEvent { Hover, HoverEnd, Click, ContextMenu }

/// <summary>Owns one notification-area icon per folder and turns shell callbacks into events.</summary>
internal sealed class TrayHost : IDisposable
{
    private const int CallbackMessage = Native.WM_APP + 17;
    /// <summary>The longest tooltip a folder icon gets: its name is cut there, and that is the name the tray shows.</summary>
    internal const int TipMax = 120;
    private readonly HwndSource _source;
    private readonly uint _taskbarCreated;
    private readonly Dictionary<uint, Folder> _folders = new();
    private readonly Dictionary<uint, IntPtr> _icons = new();
    private readonly HashSet<uint> _promotionChecked = new();

    public event Action<Folder, TrayEvent>? Event;
    public event Action? TaskbarRecreated;
    public IntPtr Handle => _source.Handle;

    /// <summary>Show Windows' normal tooltip (the folder name). Off when hovering opens the folder instead.</summary>
    public bool StandardTooltip { get; set; }

    private uint Flags => Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | (StandardTooltip ? 0x80u /* NIF_SHOWTIP */ : 0u);

    public TrayHost()
    {
        // A real (hidden) top-level window: message-only windows never receive the "TaskbarCreated" broadcast.
        var p = new HwndSourceParameters("TrayFoldersHost")
        {
            Width = 0, Height = 0, PositionX = -32000, PositionY = -32000,
            WindowStyle = unchecked((int)0x80000000),      // WS_POPUP
            ExtendedWindowStyle = 0x00000080,              // WS_EX_TOOLWINDOW
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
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
        foreach (var f in folders)
        {
            IntPtr icon = render(f);
            bool exists = _folders.ContainsKey(f.Uid);
            _folders[f.Uid] = f;
            var data = NewData(f.Uid);
            data.uFlags = Flags;
            data.uCallbackMessage = CallbackMessage;
            data.hIcon = icon;
            data.szTip = Trim(f.Name, TipMax);
            if (exists)
                Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref data);
            else
                AddIcon(ref data);
            if (_icons.TryGetValue(f.Uid, out IntPtr old) && old != IntPtr.Zero) Native.DestroyIcon(old);
            _icons[f.Uid] = icon;
            if (_promotionChecked.Add(f.Uid)) EnsurePromoted(f.Uid);
        }
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];

    private Native.NOTIFYICONDATA NewData(uint uid) => new()
    {
        cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _source.Handle,
        uID = uid,
        szTip = "", szInfo = "", szInfoTitle = "",
    };

    private void AddIcon(ref Native.NOTIFYICONDATA data)
    {
        Native.Shell_NotifyIcon(Native.NIM_ADD, ref data);
        // Version 4: richer callbacks (NIN_SELECT, NIN_POPUPOPEN on hover) and no default tooltip, since
        // NIF_SHOWTIP is not set. That hover notification is what opens the folder.
        var v = NewData(data.uID);
        v.uVersion = Native.NOTIFYICON_VERSION_4;
        Native.Shell_NotifyIcon(Native.NIM_SETVERSION, ref v);
    }

    private void Remove(uint uid)
    {
        var data = NewData(uid);
        Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
        _folders.Remove(uid);
        _promotionChecked.Remove(uid);
        if (_icons.Remove(uid, out IntPtr icon) && icon != IntPtr.Zero) Native.DestroyIcon(icon);
    }

    private void ReAdd(uint uid)
    {
        if (!_folders.TryGetValue(uid, out var f)) return;
        var del = NewData(uid);
        Native.Shell_NotifyIcon(Native.NIM_DELETE, ref del);
        var data = NewData(uid);
        data.uFlags = Flags;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icons.TryGetValue(uid, out IntPtr icon) ? icon : IntPtr.Zero;
        data.szTip = Trim(f.Name, TipMax);
        AddIcon(ref data);
    }

    /// <summary>
    /// Windows 11 parks every new tray icon in the ^ overflow. Wait for Explorer to create the settings entry
    /// for our icon, then mark it "show in tray". Explorer only reads that mark when it starts (tested: neither
    /// a live registry write nor re-adding the icon moves it), so until then the icon stays in the overflow
    /// unless the user drags it out.
    /// </summary>
    private static void EnsurePromoted(uint uid)
    {
        string? self = Environment.ProcessPath;
        if (self == null) return;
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
            // Explorer restarted: every icon is gone, put ours back.
            foreach (uint uid in _folders.Keys.ToList()) ReAdd(uid);
            TaskbarRecreated?.Invoke();
        }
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
        foreach (uint uid in _folders.Keys.ToList()) Remove(uid);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
