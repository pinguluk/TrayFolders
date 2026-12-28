using System.Windows.Media.Imaging;

namespace TrayFolders;

/// <summary>
/// Tray icons as their apps draw them now.
///
/// Windows keeps a picture of each tray icon in the icon's record, but it takes that picture once, the first
/// time it sees the icon, and never again: a chat app's mark for unread messages, say, never shows in it. Each
/// new picture an app gives its icon goes to the taskbar's window and nowhere else. With the setting on, the
/// window that stands in front of the taskbar for a moment to learn how icons are clicked
/// (<see cref="TrayChannels"/>) stays there while the app runs: it still passes everything on to the taskbar
/// unchanged, and keeps a copy of each picture here. An icon is shown as it is now from the first time its app
/// changes it, or registers it again, after the setting went on; until then Windows' picture is shown. (When
/// it goes on, and at the start, the programs of the grouped icons are asked to register them again.)
///
/// Nothing heard about the icons of security software is put to use (as for clicks: see
/// <see cref="TrayChannels.Askable"/>).
/// </summary>
internal static class LiveIcons
{
    private const uint NIF_ICON = 0x2;

    private sealed class Live
    {
        public required string ExePath;
        public uint Pid, Uid;
        public Guid Guid;
        public IntPtr Hwnd;
        public BitmapSource? Picture;
        /// <summary>What the picture looks like, to tell a new picture from the same one given again.</summary>
        public ulong Look;
        /// <summary>A copy of the newest picture, not drawn yet.</summary>
        public IntPtr Waiting;
        public long Stamp;
    }

    private static readonly object Sync = new();
    private static readonly List<Live> Icons = new();
    private static readonly HashSet<string> Touched = new(StringComparer.OrdinalIgnoreCase);
    private static readonly AutoResetEvent Work = new(false);
    private static readonly uint Self = (uint)Environment.ProcessId;
    private static Thread? _drawer;
    private static long _stamp;
    private static volatile bool _on;

    /// <summary>
    /// Only the off-screen tests set this: no window is put in front of the taskbar, neither for live icons nor
    /// for asking programs (<see cref="TrayChannels.Hold"/> holds nothing), and requests reach
    /// <see cref="Note"/> by hand.
    /// </summary>
    internal static bool NoStandIn = false;

    /// <summary>The pictures of the icons of these programs changed (raised on a thread of its own).</summary>
    public static event Action<IReadOnlyCollection<string>>? Changed;

    public static bool On => _on;

    /// <summary>The setting: on keeps the window in front of the taskbar for as long as it stays on.</summary>
    public static void Set(bool on)
    {
        if (on == _on) return;
        List<string> paths;
        lock (Sync)
        {
            // nothing heard in an earlier time on is put to use: the app may have changed its icon meanwhile
            paths = Icons.Select(l => l.ExePath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var l in Icons) Forget(l);
            Icons.Clear();
            Touched.Clear();
            _on = on;
        }
        if (Log.On) Log.Write(on ? "live icons: on, the listening window stays in front of the taskbar"
                                 : "live icons: off, Windows' pictures are shown again");
        if (!NoStandIn)
        {
            if (on) TrayChannels.Hold(0);
            else TrayChannels.Release();
        }
        if (!on && paths.Count > 0) Changed?.Invoke(paths);
    }

    /// <summary>
    /// One Shell_NotifyIcon request on its way to the taskbar. Called on the listening thread while the app
    /// waits for its answer, so the icon it names is still there: a copy is taken at once and drawn later, on
    /// a thread of its own.
    /// </summary>
    internal static void Note(uint what, uint pid, IntPtr hwnd, uint uid, Guid guid, uint flags, IntPtr icon)
    {
        if (!_on || pid == 0 || pid == Self) return;
        if (what == (uint)Native.NIM_DELETE)
        {
            lock (Sync)
            {
                var gone = Find(pid, hwnd, uid, guid);
                if (gone == null) return;
                Icons.Remove(gone);
                Forget(gone);
                Touched.Add(gone.ExePath);
            }
            Wake();
            return;
        }
        if ((what != (uint)Native.NIM_ADD && what != (uint)Native.NIM_MODIFY) || (flags & NIF_ICON) == 0 || icon == IntPtr.Zero) return;

        string? path;
        lock (Sync) path = Find(pid, hwnd, uid, guid)?.ExePath;
        path ??= Native.ProcessPath(pid);   // outside the lock: this asks Windows
        if (string.IsNullOrEmpty(path)) return;
        IntPtr copy = Native.CopyIcon(icon);
        if (copy == IntPtr.Zero) return;
        lock (Sync)
        {
            // switched off while the copy was taken (Set clears under this lock)
            if (!_on)
            {
                Native.DestroyIcon(copy);
                return;
            }
            var l = Find(pid, hwnd, uid, guid);
            if (l == null)
            {
                // icons whose window is gone (their program ended without saying so) make room first
                Prune();
                l = new Live { ExePath = path, Pid = pid, Uid = uid, Guid = guid, Hwnd = hwnd };
                Icons.Add(l);
            }
            if (hwnd != IntPtr.Zero) l.Hwnd = hwnd;
            // a newer picture came before the last one was drawn: only the newest counts
            if (l.Waiting != IntPtr.Zero) Native.DestroyIcon(l.Waiting);
            l.Waiting = copy;
        }
        Wake();
    }

    /// <summary>
    /// The picture the icon of this record has now, or null: the setting is off, its app has not changed it
    /// since we listen, its program has ended, or it belongs to security software.
    /// </summary>
    public static BitmapSource? For(TrayRegEntry e) => Find(e)?.Picture;

    /// <summary>
    /// As <see cref="For(TrayRegEntry)"/>, with all records at hand (<paramref name="all"/>), so that a program
    /// whose icon id changes with every start is covered too: no record names the id it uses now, so its one
    /// icon goes with its record (as <see cref="TrayRegistry.PresentKeys"/> and <see cref="TrayChannels.For"/>
    /// have it).
    /// </summary>
    public static BitmapSource? For(TrayRegEntry e, IReadOnlyList<TrayRegEntry> all) => Find(e, all)?.Picture;

    /// <summary>Changes whenever the picture <see cref="For(TrayRegEntry, IReadOnlyList{TrayRegEntry})"/> gives changes (0: none), for telling whether to draw again.</summary>
    public static long Stamp(TrayRegEntry e, IReadOnlyList<TrayRegEntry> all) => Find(e, all)?.Stamp ?? 0;

    private static Live? Find(TrayRegEntry e, IReadOnlyList<TrayRegEntry> all)
    {
        if (Find(e) is { } exact) return exact;
        if (!_on || !string.IsNullOrEmpty(e.IconGuid) || string.IsNullOrEmpty(e.ExePath)) return null;
        bool Same(string path) => string.Equals(path, e.ExePath, StringComparison.OrdinalIgnoreCase);
        // the ids other icons of the program are known by (records of this same icon, made under another id
        // before, do not count: they carry its name)
        var named = all.Where(x => string.IsNullOrEmpty(x.IconGuid) && x.Uid != null && Same(x.ExePath) &&
                                   !string.Equals(x.Title, e.Title, StringComparison.OrdinalIgnoreCase))
                       .Select(x => x.Uid!.Value).ToHashSet();
        List<Live> mine;
        lock (Sync)
            mine = Icons.Where(l => l.Picture != null && l.Guid == Guid.Empty && Same(l.ExePath) &&
                                    (l.Hwnd == IntPtr.Zero || Native.IsWindow(l.Hwnd))).ToList();
        // only a program with one such icon, and only an id that belongs to no other record of it
        if (mine.Count != 1 || named.Contains(mine[0].Uid) || Categorizer.IsSecuritySoftware(e)) return null;
        // and only when the record's own id has no icon now: an icon its app has not changed yet is not heard of
        // here, and must not get another icon's picture
        if (mine[0].Hwnd != IntPtr.Zero && e.Uid is uint own && Native.IconRect(mine[0].Hwnd, own, Guid.Empty, out _)) return null;
        return mine[0];
    }

    private static Live? Find(TrayRegEntry e)
    {
        if (!_on || string.IsNullOrEmpty(e.ExePath)) return null;
        Guid g = Guid.TryParse(e.IconGuid, out Guid parsed) ? parsed : Guid.Empty;
        if (g == Guid.Empty && e.Uid == null) return null;
        Live? best = null;
        lock (Sync)
        {
            foreach (var l in Icons)
            {
                if (l.Picture == null || (g != Guid.Empty ? l.Guid != g : l.Guid != Guid.Empty || l.Uid != e.Uid)) continue;
                if (!string.Equals(l.ExePath, e.ExePath, StringComparison.OrdinalIgnoreCase)) continue;
                if (l.Hwnd != IntPtr.Zero && !Native.IsWindow(l.Hwnd)) continue;
                if (best == null || l.Stamp > best.Stamp) best = l;
            }
        }
        if (best != null && Categorizer.IsSecuritySoftware(e)) return null;
        return best;
    }

    /// <summary>The icon a request is about, as Explorer tells icons apart: by GUID, else by window and id.</summary>
    private static Live? Find(uint pid, IntPtr hwnd, uint uid, Guid guid) =>
        Icons.FirstOrDefault(l => l.Pid == pid && (guid != Guid.Empty ? l.Guid == guid : l.Guid == Guid.Empty && l.Hwnd == hwnd && l.Uid == uid));

    /// <summary>Drop the icons whose window is gone (their program ended without saying so). Under <see cref="Sync"/>.</summary>
    private static void Prune()
    {
        foreach (var dead in Icons.Where(x => x.Hwnd != IntPtr.Zero && !Native.IsWindow(x.Hwnd)).ToList())
        {
            Icons.Remove(dead);
            Forget(dead);
            if (dead.Picture != null) Touched.Add(dead.ExePath);
        }
    }

    private static void Forget(Live l)
    {
        if (l.Waiting != IntPtr.Zero) Native.DestroyIcon(l.Waiting);
        l.Waiting = IntPtr.Zero;
    }

    private static void Wake()
    {
        lock (Sync)
        {
            if (_drawer == null)
            {
                _drawer = new Thread(Drawer) { IsBackground = true, Name = "live icons" };
                // pictures are made with WPF, which wants a thread of this kind
                _drawer.SetApartmentState(ApartmentState.STA);
                _drawer.Start();
            }
        }
        Work.Set();
    }

    private static void Drawer()
    {
        while (true)
        {
            // also every few seconds: an icon whose program ended without taking it away goes back to Windows' picture
            if (!Work.WaitOne(5000))
            {
                lock (Sync) Prune();
            }
            try { Draw(); }
            catch (Exception ex) { Log.Write($"live icons: drawing failed: {ex.GetType().Name}: {ex.Message}"); }
        }
    }

    private static void Draw()
    {
        while (true)
        {
            List<(Live L, IntPtr Icon)> work;
            lock (Sync)
            {
                work = Icons.Where(l => l.Waiting != IntPtr.Zero).Select(l => (l, l.Waiting)).ToList();
                foreach (var (l, _) in work) l.Waiting = IntPtr.Zero;
            }
            foreach (var (l, icon) in work)
            {
                BitmapSource? picture = null;
                // one picture Windows cannot draw must not keep the others (each copy is destroyed either way)
                try { picture = Gfx.FromIcon(icon) as BitmapSource; }
                catch (Exception ex) { Log.Write($"live icons: drawing one picture failed: {ex.GetType().Name}: {ex.Message}"); }
                if (picture == null) continue;
                // many apps give their icon again with each change of its tooltip: the same picture is no news
                ulong look = Look(picture);
                lock (Sync)
                {
                    if (l.Picture != null && l.Look == look) continue;
                    l.Picture = picture;
                    l.Look = look;
                    l.Stamp = ++_stamp;
                    if (Icons.Contains(l)) Touched.Add(l.ExePath);
                }
            }
            List<string> touched;
            lock (Sync)
            {
                if (Icons.Any(l => l.Waiting != IntPtr.Zero)) continue;   // more came while these were drawn
                touched = Touched.ToList();
                Touched.Clear();
            }
            if (touched.Count > 0) Changed?.Invoke(touched);
            return;
        }
    }

    /// <summary>Size and pixels of a picture, boiled down (FNV-1a).</summary>
    private static ulong Look(BitmapSource picture)
    {
        var bgra = new FormatConvertedBitmap(picture, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var px = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        ulong h = 14695981039346656037UL ^ (ulong)bgra.PixelWidth << 32 ^ (ulong)bgra.PixelHeight;
        foreach (byte b in px) h = (h ^ b) * 1099511628211UL;
        return h;
    }
}
