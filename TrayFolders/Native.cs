using System.Runtime.InteropServices;
using System.Text;

namespace TrayFolders;

/// <summary>Win32 interop used across the app.</summary>
internal static class Native
{
    // ---- messages / constants -------------------------------------------------
    public const int WM_NULL = 0x0000;
    public const int WM_SETTINGCHANGE = 0x001A;
    public const int WM_DISPLAYCHANGE = 0x007E;
    public const int WM_DPICHANGED = 0x02E0;
    public const int WM_CONTEXTMENU = 0x007B;
    public const int WM_COMMAND = 0x0111;
    public const int WM_MOUSEMOVE = 0x0200;
    public const int WM_LBUTTONUP = 0x0202;
    public const int WM_RBUTTONUP = 0x0205;
    public const int WM_USER = 0x0400;
    public const int WM_APP = 0x8000;

    public const int NIN_SELECT = WM_USER + 0;
    public const int NIN_KEYSELECT = WM_USER + 1;
    public const int NIN_POPUPOPEN = WM_USER + 6;
    public const int NIN_POPUPCLOSE = WM_USER + 7;

    public const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4;
    public const uint NOTIFYICON_VERSION_4 = 4;

    public const int GWL_STYLE = -16;
    public const long WS_CAPTION = 0x00C00000;
    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000,
                      WS_EX_NOACTIVATE = 0x08000000;
    public const uint LWA_ALPHA = 0x2;

    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    public const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, VK_MBUTTON = 0x04, VK_APPS = 0x5D, VK_ESCAPE = 0x1B;
    public const int SM_CXICON = 11, SM_CXSMICON = 49;
    public const int SPI_SETNONCLIENTMETRICS = 0x002A, SPI_SETICONMETRICS = 0x002E, SPI_SETWORKAREA = 0x002F;

    public const uint MF_STRING = 0x0, MF_SEPARATOR = 0x800, MF_GRAYED = 0x1, MF_CHECKED = 0x8;
    public const uint TPM_RIGHTBUTTON = 0x2, TPM_RETURNCMD = 0x100, TPM_NONOTIFY = 0x80, TPM_BOTTOMALIGN = 0x20;

    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const uint ASFW_ANY = 0xFFFFFFFF;

    // ---- structs ---------------------------------------------------------------
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
        public readonly RECT Inflate(int d) => new() { Left = Left - d, Top = Top - d, Right = Right + d, Bottom = Bottom + d };
        public static RECT Union(RECT a, RECT b) => new()
        {
            Left = Math.Min(a.Left, b.Left), Top = Math.Min(a.Top, b.Top),
            Right = Math.Max(a.Right, b.Right), Bottom = Math.Max(a.Bottom, b.Bottom)
        };
        public override readonly string ToString() => $"({Left},{Top},{Right},{Bottom})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONIDENTIFIER
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot, yHotspot;
        public IntPtr hbmMask, hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    // ---- shell -----------------------------------------------------------------
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern bool Shell_NotifyIcon(int dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("shell32.dll")]
    public static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    public const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0, SHGFI_SMALLICON = 0x1;

    /// <summary>
    /// An icon stored in a file (a program, a DLL, an .ico), whatever the file is called. S_OK with the icon, S_FALSE
    /// when the file stores none, an error when it cannot be read. <paramref name="phiconSmall"/> may be zero.
    /// </summary>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHDefExtractIcon(string pszIconFile, int iIndex, uint uFlags, out IntPtr phiconLarge, IntPtr phiconSmall, uint nIconSize);

    // ---- user32 ----------------------------------------------------------------
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);

    /// <summary>Every top-level window that is visible right now.</summary>
    public static HashSet<IntPtr> VisibleTopLevels() => new(VisibleTopLevelsInOrder());

    /// <summary>Every top-level window that is visible right now, front to back.</summary>
    public static List<IntPtr> VisibleTopLevelsInOrder()
    {
        var list = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h)) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>Child windows (at any depth) of the given window that have this class.</summary>
    public static List<IntPtr> ChildWindows(IntPtr parent, string className)
    {
        var list = new List<IntPtr>();
        if (parent == IntPtr.Zero) return list;
        EnumChildWindows(parent, (h, _) =>
        {
            if (ClassName(h) == className) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromRect(ref RECT rc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO info);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
    /// <summary>A copy of an icon, ours to keep (another program's icon included: icons belong to the session).</summary>
    [DllImport("user32.dll")] public static extern IntPtr CopyIcon(IntPtr hIcon);
    [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr hMenu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenu(IntPtr hMenu, uint flags, UIntPtr id, string? text);
    [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(IntPtr hMenu, uint flags, int x, int y, IntPtr hWnd, IntPtr tpm);

    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hMon, int type, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Have Windows draw a window's title bar dark or light (Windows 10 20H1 and later).</summary>
    public static void DarkTitleBar(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero) return;
        int on = dark ? 1 : 0;
        try { DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int)); }
        catch { /* older Windows: the title bar stays as it is */ }
    }

    // ---- gdi -------------------------------------------------------------------
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, IntPtr bits);
    public const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;

    // ---- kernel32 --------------------------------------------------------------
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool QueryFullProcessImageName(IntPtr hProcess, uint flags, StringBuilder name, ref int size);

    // ---- helpers ---------------------------------------------------------------
    public static string ClassName(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>
    /// First top-level window with the given class that is not one of ours (FindWindow proved flaky for XAML
    /// island hosts, and for a moment we own a window with the taskbar's class name ourselves: see TrayChannels).
    /// </summary>
    public static IntPtr FindTopLevel(string className, bool preferVisible = false)
    {
        IntPtr found = IntPtr.Zero;
        uint self = (uint)Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (ClassName(h) != className) return true;
            GetWindowThreadProcessId(h, out uint owner);
            if (owner == self) return true;
            if (found == IntPtr.Zero) found = h;
            if (!preferVisible || IsWindowVisible(h)) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static bool AnyVisibleTopLevel(string className)
    {
        bool any = false;
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && ClassName(h) == className) { any = true; return false; }
            return true;
        }, IntPtr.Zero);
        return any;
    }

    public static POINT CursorPos()
    {
        GetCursorPos(out var p);
        return p;
    }

    public static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>Down right now, or pressed since the previous check (catches a click that is over between two polls).</summary>
    public static bool DownOrPressed(int vk) => (GetAsyncKeyState(vk) & 0x8001) != 0;

    // ---- raw mouse input: the only dependable way to hear a click that lands in another app's window ----

    public const int WM_INPUT = 0x00FF;

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWMOUSE
    {
        public ushort usFlags, _align, usButtonFlags, usButtonData;
        public uint ulRawButtons;
        public int lLastX, lLastY;
        public uint ulExtraInformation;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTMOUSE { public RAWINPUTHEADER header; public RAWMOUSE mouse; }

    [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr hRawInput, uint command, out RAWINPUTMOUSE data, ref uint size, uint headerSize);

    /// <summary>Start or stop sending WM_INPUT for the mouse (buttons and movement, system-wide) to a window.</summary>
    public static bool ListenForMouse(IntPtr hwnd, bool on)
    {
        var dev = new RAWINPUTDEVICE
        {
            usUsagePage = 1, usUsage = 2,                         // generic desktop / mouse
            dwFlags = on ? 0x100u /* INPUTSINK */ : 0x1u /* REMOVE */,
            hwndTarget = on ? hwnd : IntPtr.Zero,
        };
        return RegisterRawInputDevices(new[] { dev }, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    /// <summary>True when a WM_INPUT message reports a mouse button going down.</summary>
    public static bool IsMouseButtonDown(IntPtr hRawInput)
    {
        uint size = (uint)Marshal.SizeOf<RAWINPUTMOUSE>();
        uint got = GetRawInputData(hRawInput, 0x10000003 /* RID_INPUT */, out var data, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>());
        if (got == uint.MaxValue || got == 0) return false;
        return data.header.dwType == 0 /* mouse */ && (data.mouse.usButtonFlags & 0x0155) != 0;   // any of the five buttons down
    }

    public static void TapKey(ushort vk)
    {
        var inputs = new INPUT[2];
        inputs[0].type = 1; inputs[0].U.ki = new KEYBDINPUT { wVk = vk };
        inputs[1].type = 1; inputs[1].U.ki = new KEYBDINPUT { wVk = vk, dwFlags = 0x2 /* KEYUP */ };
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void RightClickAt(int x, int y)
    {
        GetCursorPos(out var old);
        SetCursorPos(x, y);
        Thread.Sleep(40);
        var inputs = new INPUT[2];
        inputs[0].type = 0; inputs[0].U.mi = new MOUSEINPUT { dwFlags = 0x0008 };
        inputs[1].type = 0; inputs[1].U.mi = new MOUSEINPUT { dwFlags = 0x0010 };
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
        Thread.Sleep(60);
        SetCursorPos(old.X, old.Y);
    }

    public static (RECT monitor, RECT work, double scale) MonitorAt(int x, int y)
    {
        var hMon = MonitorFromPoint(new POINT { X = x, Y = y }, 2 /* NEAREST */);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(hMon, ref mi);
        double scale = 1.0;
        if (GetDpiForMonitor(hMon, 0, out uint dx, out _) == 0 && dx > 0) scale = dx / 96.0;
        return (mi.rcMonitor, mi.rcWork, scale);
    }

    public static string? ProcessPath(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return ProcessPathUnopened(pid);
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    // ---- image path of a process we may not open (an elevated app's tray icon is still in our tray) -------------
    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING { public ushort Length; public ushort MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_PROCESS_ID_INFORMATION { public IntPtr ProcessId; public UNICODE_STRING ImageName; }
    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, ref SYSTEM_PROCESS_ID_INFORMATION info, int length, out int returned);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string device, StringBuilder target, int max);

    private static List<(string Device, string Drive)>? _volumes;

    /// <summary>"\Device\HarddiskVolume3\x" → "C:\x".</summary>
    private static string? DosPath(string ntPath)
    {
        var volumes = _volumes;
        if (volumes == null)
        {
            volumes = new List<(string, string)>();
            foreach (string root in Environment.GetLogicalDrives())
            {
                string drive = root[..2];
                var sb = new StringBuilder(512);
                if (QueryDosDevice(drive, sb, sb.Capacity) != 0) volumes.Add((sb.ToString(), drive));
            }
            _volumes = volumes;
        }
        foreach (var (device, drive) in volumes)
            if (ntPath.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase))
                return drive + ntPath[device.Length..];
        return null;
    }

    /// <summary>The kernel tells the image name of any process id without a handle (class 88, SystemProcessIdInformation).</summary>
    private static string? ProcessPathUnopened(uint pid)
    {
        const int cap = 2048;
        IntPtr buf = Marshal.AllocHGlobal(cap);
        try
        {
            var info = new SYSTEM_PROCESS_ID_INFORMATION { ProcessId = new IntPtr(pid) };
            info.ImageName.MaximumLength = cap;
            info.ImageName.Buffer = buf;
            if (NtQuerySystemInformation(88, ref info, Marshal.SizeOf<SYSTEM_PROCESS_ID_INFORMATION>(), out _) != 0) return null;
            if (info.ImageName.Length == 0) return null;
            return DosPath(Marshal.PtrToStringUni(buf, info.ImageName.Length / 2));
        }
        catch { return null; }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // ---- where Explorer shows a given notification icon ---------------------------------------------------------
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    /// <summary>
    /// Screen rectangle of the icon an app registered as (window, id) or by GUID. For an icon parked in the
    /// overflow it is the icon's place inside the flyout while that is open, and the ^ button otherwise.
    /// </summary>
    public static bool IconRect(IntPtr hwnd, uint uid, Guid guid, out RECT rect)
    {
        var id = new NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf<NOTIFYICONIDENTIFIER>(), hWnd = hwnd, uID = uid, guidItem = guid };
        try { return Shell_NotifyIconGetRect(ref id, out rect) >= 0 && rect.Right > rect.Left; }
        catch { rect = default; return false; }
    }

    /// <summary>Every top-level and message-only window, by owning process: the windows an app can hang a tray icon on.</summary>
    public static Dictionary<uint, List<IntPtr>> WindowsByProcess()
    {
        var map = new Dictionary<uint, List<IntPtr>>();
        void Add(IntPtr h)
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (!map.TryGetValue(pid, out var list)) map[pid] = list = new List<IntPtr>();
            list.Add(h);
        }
        EnumWindows((h, _) => { Add(h); return true; }, IntPtr.Zero);
        IntPtr messageOnly = new(-3), cur = IntPtr.Zero;
        for (int guard = 0; guard < 20000 && (cur = FindWindowEx(messageOnly, cur, null, null)) != IntPtr.Zero; guard++) Add(cur);
        return map;
    }
}
