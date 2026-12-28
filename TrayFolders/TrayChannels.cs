using System.Runtime.InteropServices;

namespace TrayFolders;

/// <summary>How one tray icon's owner wants to be told about clicks.</summary>
internal sealed class IconChannel
{
    public IntPtr Hwnd;
    public uint Uid;
    public Guid Guid;
    /// <summary>The private message number the app chose for its icon.</summary>
    public uint Callback;
    /// <summary>0 = classic notifications, 3 and 4 = the newer layouts (NIM_SETVERSION).</summary>
    public uint Version;
    public uint Pid;
    public string ExePath = "";
    /// <summary>We saw the app register the icon from scratch, so callback and version are both what it means now.</summary>
    public bool Announced;
    public long Seen;

    // An icon whose registration we never saw: the message number is known some other way (Source says how),
    // the layout is only assumed until a right click shows that the app reacts to it.
    public string Source = "";
    public int Hits, Doubts, Misses;
    public bool GaveUp;
    /// <summary>The layout is the one a right click settled in an earlier run of ours; not confirmed in this one yet.</summary>
    public bool Recalled;
}

/// <summary>
/// Talking to tray icons without going through Explorer.
///
/// An app registers its icon with Shell_NotifyIcon, naming one of its windows and a private message number.
/// Explorer then reports every click on the icon by sending that message to that window. Whoever knows the
/// window, the icon's id and the message number can report a click just as well: the app reacts at once and
/// at the mouse pointer, and the hidden-icons flyout is not involved at all.
///
/// Windows keeps the message number to itself. But Shell_NotifyIcon hands each registration to the first
/// top-level window of class "Shell_TrayWnd" it finds. So for a second or two we put a hidden window of that
/// class in front of the taskbar, ask the apps we care about to register again (with "TaskbarCreated", the
/// message every tray app answers after an Explorer restart), note what they send, and pass every message on
/// to the real taskbar unchanged. With "live icons" on (<see cref="LiveIcons"/>) the window stays for as long
/// as the app runs, so the new pictures apps give their icons are seen too.
///
/// Not every app answers. For those the message number is worked out without them where that is possible
/// (see <see cref="Guesses"/>), and the layout is settled by watching the first right click.
/// </summary>
internal static class TrayChannels
{
    private const uint WM_DESTROY = 0x0002, WM_CLOSE = 0x0010, WM_WINDOWPOSCHANGING = 0x0046, WM_COPYDATA = 0x004A,
                       WM_COMMAND = 0x0111, WM_TIMER = 0x0113;
    private const uint WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, WM_CONTEXTMENU = 0x007B, NIN_SELECT = 0x0400;
    private const uint WM_USER = 0x0400;
    private const uint NIF_MESSAGE = 0x1, NIF_GUID = 0x20;
    private const uint WS_POPUP = 0x80000000;
    private const uint TraySignature = 0x34753423;
    private const int MinMs = 1200, QuietMs = 500, MaxMs = 4000;
    /// <summary>How long to listen when a program asked for the first time stays silent. Those that answer do so
    /// within a second; but some that never answer refresh their icon every few seconds, message number
    /// included (DesktopOK: every five), and that is as good.</summary>
    private const int PatientMs = 7000;

    private static readonly object Sync = new();
    private static readonly List<IconChannel> Channels = new();
    private static readonly Dictionary<uint, (long When, int Times)> Asked = new();   // process id → last asked, how often
    private const int MaxAsks = 2;
    private static readonly object CaptureGate = new();
    private static readonly ManualResetEventSlim Idle = new(true);
    private static HashSet<string> _learning = new(StringComparer.OrdinalIgnoreCase);

    // one capture at a time (CaptureGate): whom it asked, and since when
    private static long _started, _lastMessage;
    private static int _notes;
    private static bool _patient;
    private static HashSet<string> _awaited = new(StringComparer.OrdinalIgnoreCase);
    private static HashSet<uint> _askedPids = new();
    private static volatile bool _capturing;
    /// <summary>Requests of programs a capture asked that are with Explorer now, their answer still to come.</summary>
    private static int _inFlight;
    private static int _picturesWaiting;

    // the window in front of the taskbar; these belong to the listening thread
    private static IntPtr _real, _fake;
    private static uint _taskbarCreated;
    private static WndProcDelegate? _proc;
    private static bool _lost;
    private static volatile bool _first;
    // who wants the window: each capture for its few seconds, live icons for as long as they are on
    private static readonly object ListenGate = new();
    private static int _holds;
    private static Thread? _listener;
    private static readonly ManualResetEventSlim Wanted = new(false), Ready = new(false);
    /// <summary>How long a taskbar that has just come (Explorer restarted) is left alone before we stand in front of it.</summary>
    private const int SettleMs = 3000;
    /// <summary>
    /// How long an icon request may take Explorer. Long enough that a slow yes reaches the app as a yes; a
    /// taskbar that has stopped responding altogether is given up on at once (ABORTIFHUNG).
    /// </summary>
    private const uint IconRequestMs = 10000;

    // ---- using a channel -------------------------------------------------------------------------------------

    /// <summary>
    /// The ids of the icons a program has in the tray right now, going by what it told us when it registered
    /// them: its window and the id are known from then, and Explorer says whether such an icon still exists.
    /// (Icons known by GUID are found from their records and are not listed here.)
    /// </summary>
    public static List<uint> IconIds(string exePath)
    {
        List<IconChannel> mine;
        lock (Sync)
            mine = Channels.Where(c => c.Guid == Guid.Empty && string.Equals(c.ExePath, exePath, StringComparison.OrdinalIgnoreCase)).ToList();
        return mine.Where(c => Native.IsWindow(c.Hwnd) && Native.IconRect(c.Hwnd, c.Uid, Guid.Empty, out _))
                   .Select(c => c.Uid).Distinct().ToList();
    }

    /// <summary>The live channel for a folder item, or null when its app has not told us yet.</summary>
    public static IconChannel? For(FolderItem item)
    {
        // security software is never sent a click: nothing heard about its icon is put to use (see Askable)
        if (Categorizer.IsSecuritySoftware(item)) return null;
        var mine = Live(item.ExePath);
        if (mine.Count <= 1) return mine.FirstOrDefault();
        // a program with several icons: take the one the item's record names
        var (uid, guid) = TrayRegistry.Identity(item.RegKey);
        if (guid != null && Guid.TryParse(guid, out Guid g)) return mine.FirstOrDefault(c => c.Guid == g);
        return uid == null ? null : mine.FirstOrDefault(c => c.Guid == Guid.Empty && c.Uid == uid);
    }

    /// <summary>
    /// The channels of one program that can be used right now, newest first. A channel whose window is gone is
    /// dropped, unless the program merely moved its icon to a fresh window (Wallpaper Engine does, each time it
    /// registers): the same run of the same program uses the same message number and layout, so the channel
    /// follows the icon to whichever of the program's windows Explorer says holds it now.
    /// </summary>
    private static List<IconChannel> Live(string exePath)
    {
        List<IconChannel> mine;
        lock (Sync)
            mine = Channels.Where(c => c.Callback != 0 && !c.GaveUp &&
                                       string.Equals(c.ExePath, exePath, StringComparison.OrdinalIgnoreCase))
                           .OrderByDescending(c => c.Seen).ToList();

        Dictionary<uint, List<IntPtr>>? windows = null;
        foreach (var c in mine.ToList())
        {
            if (Native.IsWindow(c.Hwnd) && WindowPid(c.Hwnd) == c.Pid) continue;

            IntPtr now = IntPtr.Zero;
            if (c.Guid == Guid.Empty && string.Equals(Native.ProcessPath(c.Pid), c.ExePath, StringComparison.OrdinalIgnoreCase))
            {
                windows ??= Native.WindowsByProcess();
                if (windows.TryGetValue(c.Pid, out var list))
                    now = list.FirstOrDefault(h => Native.IconRect(h, c.Uid, Guid.Empty, out _));
            }
            lock (Sync)
            {
                bool taken = now != IntPtr.Zero && Channels.Any(x => x != c && x.Hwnd == now && x.Uid == c.Uid && x.Guid == Guid.Empty);
                if (now == IntPtr.Zero || taken)
                {
                    Channels.Remove(c);
                    mine.Remove(c);
                }
                else
                {
                    if (Log.On) Log.Write($"channels: {Path.GetFileName(c.ExePath)} moved its icon {c.Uid} from window 0x{c.Hwnd.ToInt64():X} to 0x{now.ToInt64():X}");
                    c.Hwnd = now;
                }
            }
        }
        return mine;
    }

    /// <summary>
    /// Report a click to the icon's owner the way Explorer does. Returns false when Windows refuses to deliver
    /// (the owner runs elevated and we do not), so the caller can take the long way round.
    /// </summary>
    public static bool Send(IconChannel c, ClickKind kind)
    {
        var p = Native.CursorPos();
        // the app will want to come forward (a menu only closes properly when its owner is in front)
        Native.AllowSetForegroundWindow(c.Pid);

        bool v4 = c.Version >= 4;
        IntPtr w = v4 ? new IntPtr((long)(uint)(((p.Y & 0xFFFF) << 16) | (p.X & 0xFFFF))) : new IntPtr((long)c.Uid);
        bool Tell(uint what) =>
            SendNotifyMessage(c.Hwnd, c.Callback, w, v4 ? new IntPtr((long)(what | ((c.Uid & 0xFFFF) << 16))) : new IntPtr((long)what));

        // Explorer follows a button release with NIN_SELECT / WM_CONTEXTMENU from version 3 on
        bool extra = c.Version >= 3;
        return kind switch
        {
            ClickKind.Left => Tell(WM_LBUTTONDOWN) && Tell(WM_LBUTTONUP) && (!extra || Tell(NIN_SELECT)),
            ClickKind.Right => Tell(WM_RBUTTONDOWN) && Tell(WM_RBUTTONUP) && (!extra || Tell(WM_CONTEXTMENU)),
            // the second click of a double click (the first one went out as a left click)
            _ => Tell(WM_LBUTTONDBLCLK) && Tell(WM_LBUTTONUP) && (!extra || Tell(NIN_SELECT)),
        };
    }

    /// <summary>
    /// Report a click and say whether that settled it. For an icon whose registration we saw, sending is enough.
    /// For one whose message number was worked out some other way, the layout (classic or version 4) is only
    /// assumed, and the wrong one is simply ignored by the app. A right click tells: an app that understood
    /// shows a menu. So the first right click tries the assumed layout, then the other, and remembers which one
    /// got a reaction; until then other clicks go through Explorer, where a click repeated by mistake could
    /// switch something on and off again. What a right click settled is kept in the settings file, so the next
    /// run starts with the right layout (<see cref="Recall"/>).
    /// </summary>
    public static bool Deliver(IconChannel c, ClickKind kind, out string how)
    {
        if (c.Announced || (kind != ClickKind.Right && c.Hits > 0))
        {
            bool ok = Send(c, kind);
            how = ok ? "sent" : "refused by Windows";
            return ok;
        }
        if (kind != ClickKind.Right)
        {
            how = "layout not confirmed yet (the first right click does that)";
            return false;
        }

        var before = Showing(c.Pid);
        IntPtr front = Native.GetForegroundWindow();
        if (!Send(c, kind)) { how = "refused by Windows"; return false; }
        bool seenThisRun = c.Hits > 0 && !c.Recalled;
        if (Reacted(c.Pid, before, front, seenThisRun ? 1500 : 1000))
        {
            how = c.Recalled ? "sent, the app reacted (layout remembered from an earlier run)" : "sent, the app reacted";
            c.Hits++;
            c.Doubts = 0;
            if (!seenThisRun) Remember(c);
            return true;
        }
        if (seenThisRun)
        {
            // it understood this layout before, so it is probably just busy. Twice in a row: start over.
            if (++c.Doubts >= 2) { c.Hits = 0; c.Doubts = 0; c.Version = OtherLayout(c.Version); Forget(c); }
            how = "sent, no reaction seen";
            return true;
        }

        // assumed, or remembered from an earlier run and no longer true (the program was updated): try the other
        uint first = c.Version;
        c.Version = OtherLayout(first);
        if (Send(c, kind) && Reacted(c.Pid, before, front, 1000))
        {
            how = $"no reaction to the v{first} layout, the app reacted to v{c.Version}";
            c.Hits = Math.Max(c.Hits, 1);
            Remember(c);
            return true;
        }
        c.Version = first;
        c.GaveUp = ++c.Misses >= 2;
        how = "no reaction to either layout" + (c.GaveUp ? ", for the second time: not trying the direct way again" : "");
        return false;
    }

    // ---- what right clicks settled, kept between runs -----------------------------------------------------

    /// <summary>
    /// The same icon of the same program with the same message number means the same layout next time as
    /// well: a program does not change how it registers its icon between two starts, only between versions.
    /// </summary>
    private static string LayoutKey(IconChannel c) =>
        $"{c.ExePath.ToLowerInvariant()}|{c.Callback:X}|{(c.Guid != Guid.Empty ? c.Guid.ToString() : c.Uid.ToString())}";

    /// <summary>A layout that is only assumed: use the one an earlier right click settled, if there was one.</summary>
    private static void Recall(IconChannel c)
    {
        if (c.Announced || c.Hits > 0 || c.Callback == 0 || c.ExePath.Length == 0) return;
        if (App.Config.ClickLayout(LayoutKey(c)) is not uint version) return;
        c.Version = version;
        c.Hits = 1;
        c.Recalled = true;
    }

    private static void Remember(IconChannel c)
    {
        c.Recalled = false;
        if (c.Announced || c.ExePath.Length == 0) return;
        if (App.Config.SetClickLayout(LayoutKey(c), c.Version)) App.Config.Save();
    }

    private static void Forget(IconChannel c)
    {
        c.Recalled = false;
        if (App.Config.SetClickLayout(LayoutKey(c), null)) App.Config.Save();
    }

    private static uint OtherLayout(uint version) => version >= 3 ? 0u : 4u;

    private static HashSet<IntPtr> Showing(uint pid)
    {
        var set = new HashSet<IntPtr>();
        Native.EnumWindows((h, _) =>
        {
            if (Native.IsWindowVisible(h) && WindowPid(h) == pid) set.Add(h);
            return true;
        }, IntPtr.Zero);
        return set;
    }

    /// <summary>Did the program put up a window (a menu is one) or come to the front since the click?</summary>
    private static bool Reacted(uint pid, HashSet<IntPtr> before, IntPtr frontBefore, int maxMs)
    {
        long until = Environment.TickCount64 + maxMs;
        do
        {
            Thread.Sleep(15);
            IntPtr front = Native.GetForegroundWindow();
            if (front != IntPtr.Zero && front != frontBefore && WindowPid(front) == pid) return true;
            bool fresh = false;
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || before.Contains(h) || WindowPid(h) != pid) return true;
                fresh = true;
                return false;
            }, IntPtr.Zero);
            if (fresh) return true;
        } while (Environment.TickCount64 < until);
        return false;
    }

    /// <summary>If this program is being asked right now, wait for its answer (a second or two at most).</summary>
    public static void WaitIfLearning(string exePath, int maxMs)
    {
        // only while an answer is likely: a program that has not answered after the usual few seconds is one
        // of the slow or silent ones, and a click should not sit waiting for those
        long until = Math.Min(Environment.TickCount64 + maxMs, Interlocked.Read(ref _started) + MaxMs);
        while (Environment.TickCount64 < until)
        {
            long now = Environment.TickCount64;
            lock (Sync)
            {
                if (!_learning.Contains(exePath)) return;
                // answered: the icon is registered, and the message layout either came or had 150 ms to come
                if (Channels.Any(c => c.Announced && c.Callback != 0 && (c.Version > 0 || now - c.Seen >= 150) &&
                                      string.Equals(c.ExePath, exePath, StringComparison.OrdinalIgnoreCase))) return;
            }
            if (Idle.Wait(25)) return;
        }
    }

    // ---- learning channels -----------------------------------------------------------------------------------

    /// <summary>
    /// Ask the running programs behind these icons how their icons want to be called. Returns at once.
    /// A process that was asked less than <paramref name="againAfterMs"/> ago is left alone.
    /// </summary>
    public static void LearnAsync(IEnumerable<FolderItem> items, long againAfterMs = long.MaxValue)
    {
        var wanted = Askable(items);
        if (wanted.Count == 0) return;
        new Thread(() =>
        {
            try { Learn(wanted, againAfterMs); }
            catch (Exception ex) { Log.Write($"channels: learning failed: {ex.GetType().Name}: {ex.Message}"); }
        }) { IsBackground = true, Name = "tray channels" }.Start();
    }

    /// <summary>
    /// The programs behind these icons that may be asked. Security software is left out
    /// (<see cref="Categorizer.IsSecuritySoftware(FolderItem)"/>): its programs are never asked to register
    /// their icons again and never sent a click (<see cref="For"/>), so a click on such an icon in a folder
    /// goes through Explorer, like a click on it in the tray. An icon's title can say what its file does not,
    /// so one such icon leaves its whole program out. This goes by the icons alone, never by what else is
    /// installed or running.
    /// </summary>
    internal static HashSet<string> Askable(IEnumerable<FolderItem> items)
    {
        var list = items.Where(i => !string.IsNullOrEmpty(i.ExePath)).ToList();
        var paths = new HashSet<string>(list.Select(i => i.ExePath), StringComparer.OrdinalIgnoreCase);
        paths.ExceptWith(list.Where(i => Categorizer.IsSecuritySoftware(i)).Select(i => i.ExePath).ToList());
        return paths;
    }

    private static void Learn(HashSet<string> exePaths, long againAfterMs)
    {
        lock (CaptureGate)
        {
            // programs whose icon we can already call need nothing
            exePaths.RemoveWhere(path => Live(path).Count > 0);
            if (exePaths.Count == 0) return;

            var pidsByPath = ProcessSnapshot.PidsByPath();
            var targets = new Dictionary<uint, string>();   // process id → the path we know the program by
            var before = new Dictionary<uint, (long When, int Times)>();   // how often each was asked before this
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool patient = false;
            long now = Environment.TickCount64;
            uint self = (uint)Environment.ProcessId;   // our own folder icons need no asking
            lock (Sync)
            {
                foreach (string path in exePaths)
                {
                    if (!pidsByPath.TryGetValue(path, out var pids)) continue;
                    foreach (uint pid in pids)
                    {
                        // a program that stayed silent twice will not answer a third time
                        Asked.TryGetValue(pid, out var asked);
                        if (pid == self || asked.Times >= MaxAsks || (asked.Times > 0 && now - asked.When < againAfterMs)) continue;
                        before[pid] = asked;
                        Asked[pid] = (now, asked.Times + 1);
                        patient |= asked.Times == 0;
                        targets[pid] = path;
                        paths.Add(path);
                    }
                }
                if (targets.Count == 0) return;
                _learning = paths;
                Interlocked.Exchange(ref _started, now);
                Idle.Reset();
            }

            var windows = Native.WindowsByProcess();
            List<IconChannel> guesses = new();
            try
            {
                // before our window stands in front of the taskbar: this asks Explorer where icons are
                guesses = Guesses(targets, windows);
                // no point in waiting long for a program we can reach without its answer
                var awaited = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
                awaited.ExceptWith(guesses.Select(g => g.ExePath));
                if (!Capture(targets.Keys, windows, awaited, patient))
                {
                    // nobody was asked after all (no taskbar to stand in front of): the asks are not used up
                    lock (Sync)
                        foreach (var (pid, old) in before)
                        {
                            if (old.Times == 0) Asked.Remove(pid);
                            else Asked[pid] = old;
                        }
                }
            }
            finally
            {
                lock (Sync) _learning = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Idle.Set();
            }

            lock (Sync)
            {
                foreach (var g in guesses)
                {
                    Recall(g);
                    // it answered after all: that is better knowledge
                    if (Channels.Any(c => c.Announced && string.Equals(c.ExePath, g.ExePath, StringComparison.OrdinalIgnoreCase))) continue;
                    // the same icon known already (from its own updates, or tried and given up on before)
                    var same = Channels.FirstOrDefault(c => g.Guid != Guid.Empty ? c.Guid == g.Guid && c.Pid == g.Pid
                                                                                  : c.Guid == Guid.Empty && c.Hwnd == g.Hwnd && c.Uid == g.Uid);
                    if (same == null) Channels.Add(g);
                    else if (!same.GaveUp && same.Hits == 0 && g.Hits > 0)
                    {
                        same.Hits = g.Hits; same.Version = g.Version; same.Source = g.Source; same.Recalled = g.Recalled;
                    }
                }
                // and the icons known from their own updates (their channel was made while listening)
                foreach (var c in Channels.Where(c => paths.Contains(c.ExePath))) Recall(c);
            }

            if (Log.On)
            {
                List<IconChannel> got;
                lock (Sync) got = Channels.Where(c => c.Callback != 0 && paths.Contains(c.ExePath)).ToList();
                Log.Write($"channels: asked {paths.Count} program(s) ({targets.Count} processes), {_notes} registration messages seen, " +
                          $"know {got.Count}: " + string.Join("; ", got.Select(c =>
                              $"{Path.GetFileName(c.ExePath)} window 0x{c.Hwnd.ToInt64():X} id {c.Uid} message 0x{c.Callback:X} v{c.Version}" +
                              (c.Announced ? "" : $" (not from an answer: {c.Source}{(c.Recalled ? "; layout remembered from an earlier right click" : c.Hits > 0 ? "" : "; layout assumed until a right click confirms it")})"))));
                var silent = paths.Where(p => !got.Any(c => string.Equals(c.ExePath, p, StringComparison.OrdinalIgnoreCase))).ToList();
                if (silent.Count > 0) Log.Write("channels: nothing known about " + string.Join(", ", silent.Select(Path.GetFileName)));
            }
        }
    }

    private static readonly System.Text.RegularExpressions.Regex WpfUiTrayWindow = new(@"^wpfui_th_\d+_(\d+)$");

    /// <summary>
    /// Message numbers that can be had without the program's answer. Two cases:
    ///
    /// The WPF-UI library (CompactGUI uses it) does not put its icon back after an Explorer restart, so it does
    /// not answer either. But it always uses message 0x800 with the classic layout, and names its hidden icon
    /// window "wpfui_th_{parent}_{icon id}".
    ///
    /// Intel's tray library (Driver &amp; Support Assistant) keeps its icon on a message-only window, which
    /// Explorer's broadcast never reaches, and ignores the question when asked directly. Instead it registers
    /// its icon afresh once a minute, far too rarely to wait for. It always uses message 0x8001 and version 4,
    /// one window of class "NotifyIconListenerWindowClass" per icon, and identifies the icon by GUID.
    ///
    /// A program that runs with higher rights than we do may never get our question: Windows does not deliver
    /// messages upwards. Nothing is tried to find its number another way: unless the program happens to
    /// refresh its icon while we listen, clicks on it go through Explorer.
    /// </summary>
    private static List<IconChannel> Guesses(Dictionary<uint, string> targets, Dictionary<uint, List<IntPtr>> windows)
    {
        var found = new List<IconChannel>();
        List<TrayRegEntry>? records = null;
        foreach (var (pid, path) in targets)
        {
            if (!windows.TryGetValue(pid, out var list) || list.Count == 0) continue;
            long now = Environment.TickCount64;

            foreach (IntPtr h in list)
            {
                var title = new System.Text.StringBuilder(64);
                if (InternalGetWindowText(h, title, title.Capacity) == 0) continue;
                var m = WpfUiTrayWindow.Match(title.ToString());
                // Hits = 1: the layout is no assumption here. The library never asks Windows for a newer one
                // (its only commands are add, modify and delete), so Explorer talks to it the classic way.
                if (m.Success && uint.TryParse(m.Groups[1].Value, out uint id) && Native.IconRect(h, id, Guid.Empty, out _))
                    found.Add(new IconChannel { Hwnd = h, Uid = id, Callback = 0x800, Version = 0, Hits = 1, Pid = pid, ExePath = path, Seen = now,
                                                Source = "the WPF-UI library's fixed number" });
            }

            // with several such windows there is no telling which icon is whose
            var intel = list.Where(h => Native.ClassName(h) == "NotifyIconListenerWindowClass").ToList();
            if (intel.Count == 1)
            {
                records ??= TrayRegistry.ReadAll();
                var live = records.Where(r => r.IconGuid != null && string.Equals(r.ExePath, path, StringComparison.OrdinalIgnoreCase))
                                  .Select(r => Guid.TryParse(r.IconGuid, out Guid g) ? g : Guid.Empty).Distinct()
                                  .Where(g => g != Guid.Empty && Native.IconRect(IntPtr.Zero, 0, g, out _)).ToList();
                if (live.Count == 1)
                    found.Add(new IconChannel { Hwnd = intel[0], Uid = 0, Guid = live[0], Callback = 0x8001, Version = 4, Hits = 1, Pid = pid, ExePath = path, Seen = now,
                                                Source = "Intel's tray library's fixed number" });
            }
        }
        return found;
    }

    /// <summary>Ask these programs and listen for their answers. False when nobody could be asked.</summary>
    private static bool Capture(ICollection<uint> pids, Dictionary<uint, List<IntPtr>> windows, HashSet<string> awaited, bool patient)
    {
        _notes = 0;
        _awaited = awaited;
        _patient = patient;
        _askedPids = new HashSet<uint>(pids);
        bool first = Hold(2000);
        try
        {
            // The window may not stand yet: a taskbar that has just come gets a moment first. Or it stood already
            // (live icons) and is behind the taskbar for a moment after a click on it.
            long until = Environment.TickCount64 + SettleMs + 1500;
            while (!first && Environment.TickCount64 < until)
            {
                Thread.Sleep(100);
                first = _first;
            }
            if (Log.On) Log.Write($"channels: listening window 0x{_fake.ToInt64():X} in front of taskbar 0x{_real.ToInt64():X}: {first}");
            if (!first)
            {
                Log.Write("channels: no listening window in front of the taskbar (no taskbar, or it has just come); nobody asked");
                return false;
            }
            _capturing = true;
            // Every window of the program is asked, message-only ones included: those Explorer's own
            // broadcast cannot reach, so a program that keeps its icon on one has never heard the question.
            int told = 0;
            var refused = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (uint pid in pids)
            {
                if (!windows.TryGetValue(pid, out var list)) continue;
                foreach (IntPtr h in list)
                {
                    if (SendNotifyMessage(h, _taskbarCreated, IntPtr.Zero, IntPtr.Zero)) told++;
                    else if (Log.On) refused.Add($"{Path.GetFileName(Native.ProcessPath(pid) ?? "?")} ({pid})");
                }
            }
            if (Log.On) Log.Write($"channels: asked {told} windows to register their icons again" +
                                  (refused.Count > 0 ? "; Windows would not deliver to " + string.Join(", ", refused) : "") +
                                  (patient ? $"; waiting up to {PatientMs / 1000} s for {awaited.Count} asked for the first time" : ""));
            Interlocked.Exchange(ref _lastMessage, Environment.TickCount64);
            Interlocked.Exchange(ref _started, Interlocked.Read(ref _lastMessage));
            while (true)
            {
                Thread.Sleep(100);
                long now = Environment.TickCount64, age = now - Interlocked.Read(ref _started);
                bool enough = age > MaxMs || (age > MinMs && now - Interlocked.Read(ref _lastMessage) > QuietMs);
                // a program asked for the first time gets longer, as long as somebody is still missing
                if (_patient && !EveryoneAnswered()) enough = age > PatientMs;
                // an asked program's request still with Explorer: what follows it (the layout it wants) comes after
                // the answer, so the window stays until then (up to the longest an answer may take)
                if (Volatile.Read(ref _inFlight) > 0 && age < PatientMs + IconRequestMs) enough = false;
                if (enough) break;
            }
            return true;
        }
        finally
        {
            _capturing = false;
            Release();
        }
    }

    /// <summary>
    /// Ask the programs behind these icons to register them again, for their pictures as they are now: live
    /// icons were just switched on, and until an app changes its icon only Windows' old picture is known.
    /// Unlike <see cref="LearnAsync"/> this asks programs whose icons can already be called too, and counts no
    /// asks. Returns at once.
    /// </summary>
    public static void AskForPicturesAsync(IEnumerable<FolderItem> items)
    {
        var wanted = Askable(items);
        if (wanted.Count == 0) return;
        // switched on several times while another asking ran: one round is enough
        if (Interlocked.Exchange(ref _picturesWaiting, 1) == 1) return;
        new Thread(() =>
        {
            try
            {
                lock (CaptureGate)
                {
                    Interlocked.Exchange(ref _picturesWaiting, 0);
                    // switched off again while another asking ran
                    if (!LiveIcons.On) return;
                    var pidsByPath = ProcessSnapshot.PidsByPath();
                    uint self = (uint)Environment.ProcessId;
                    var pids = wanted.Where(pidsByPath.ContainsKey).SelectMany(p => pidsByPath[p]).Where(pid => pid != self).Distinct().ToList();
                    if (pids.Count == 0) return;
                    if (Log.On) Log.Write($"live icons: asking {pids.Count} process(es) of the grouped icons to register them again");
                    Capture(pids, Native.WindowsByProcess(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), patient: false);
                }
            }
            catch (Exception ex) { Log.Write($"live icons: asking failed: {ex.GetType().Name}: {ex.Message}"); }
        }) { IsBackground = true, Name = "tray pictures" }.Start();
    }

    // ---- the window in front of the taskbar -------------------------------------------------------------------

    /// <summary>
    /// Ask for the window in front of the taskbar, and wait up to <paramref name="waitMs"/> for it to stand.
    /// True when it is the first window of the taskbar's class now. Every Hold needs its <see cref="Release"/>.
    /// </summary>
    internal static bool Hold(int waitMs)
    {
        if (LiveIcons.NoStandIn) return false;   // the off-screen tests: never in front of the real taskbar
        lock (ListenGate)
        {
            if (_holds++ == 0)
            {
                Ready.Reset();
                Wanted.Set();
            }
            if (_listener == null)
            {
                _listener = new Thread(Listen) { IsBackground = true, Name = "tray listener" };
                _listener.Start();
            }
        }
        if (waitMs > 0) Ready.Wait(waitMs);
        return _first;
    }

    /// <summary>Done with the window: once nobody holds it, it goes (within a tenth of a second).</summary>
    internal static void Release()
    {
        lock (ListenGate)
        {
            if (_holds == 0) return;
            if (--_holds == 0) Wanted.Reset();
        }
    }

    private static bool Held
    {
        get { lock (ListenGate) return _holds > 0; }
    }

    /// <summary>
    /// The listening thread: puts the window up whenever somebody holds it, and takes it down when nobody does,
    /// or when the taskbar goes away. It stays for the rest of the run, waiting for the next hold.
    /// </summary>
    private static void Listen()
    {
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        IntPtr inst = GetModuleHandle(null);
        _proc = WndProc;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
            hInstance = inst,
            lpszClassName = TrayAutomation.TrayClass,
        };
        if (RegisterClassEx(ref wc) == 0)
        {
            Log.Write($"channels: RegisterClass failed ({Marshal.GetLastWin32Error()})");
            lock (ListenGate) _listener = null;
            Ready.Set();
            return;
        }

        // the taskbar last seen, and since when it is there as far as we know
        IntPtr known = IntPtr.Zero;
        long since = 0;
        bool sawItGo = false;
        while (true)
        {
            Wanted.Wait();
            // what is passed on goes straight to the taskbar, never to another program's window standing in front of it
            _real = TrayAutomation.FindTray();
            if (_real == IntPtr.Zero)
            {
                // no taskbar (Explorer is starting, or not running): nobody waits for that, and we look again soon
                _first = false;
                Ready.Set();
                sawItGo = true;
                Thread.Sleep(500);
                continue;
            }
            if (_real != known)
            {
                known = _real;
                since = sawItGo ? Environment.TickCount64 : TaskbarSince(_real);
                sawItGo = false;
            }
            long left = SettleMs - (Environment.TickCount64 - since);
            if (left > 0)
            {
                // a taskbar that has just come gets a moment to itself before a window of its class stands ahead of it
                _first = false;
                Ready.Set();
                Thread.Sleep((int)Math.Min(left, 500));
                continue;
            }

            Native.GetWindowRect(_real, out var r);
            // never shown; it only has to be the first "Shell_TrayWnd" in z-order. It has the taskbar's place and
            // size, for programs that look for the taskbar's window to see where the taskbar is.
            _fake = CreateWindowEx((uint)(Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE), TrayAutomation.TrayClass,
                null, WS_POPUP, r.Left, r.Top, r.Width, r.Height, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            if (_fake == IntPtr.Zero)
            {
                Log.Write($"channels: CreateWindow failed ({Marshal.GetLastWin32Error()})");
                _first = false;
                Ready.Set();
                Thread.Sleep(5000);
                continue;
            }
            // programs with fewer rights than ours (some packaged ones) hand their icons to the taskbar too: Explorer
            // lets those messages through, so this window has to as well
            ChangeWindowMessageFilterEx(_fake, WM_COPYDATA, 1 /* MSGFLT_ALLOW */, IntPtr.Zero);
            _first = ComeFirst();
            Ready.Set();
            SetTimer(_fake, new UIntPtr(1), 100, IntPtr.Zero);

            IntPtr stood = _fake;
            while (true)
            {
                int got = GetMessage(out MSG msg, IntPtr.Zero, 0, 0);
                // Ours is posted only when the window is destroyed. A quit somebody posted to "the taskbar" (a way
                // of ending Explorer) reaches this window, which stays: Tick takes it down when it is time.
                if (got == 0 && Native.IsWindow(stood)) continue;
                if (got <= 0) break;
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
            if (Native.IsWindow(stood)) DestroyWindow(stood);
            // the window is gone: nobody holds it any more, or the taskbar went away
            _fake = IntPtr.Zero;
            _first = false;
            if (_lost)
            {
                _lost = false;
                sawItGo = true;
            }
        }
    }

    /// <summary>
    /// Since when a taskbar we see for the first time is there, as far as can be told: since its process
    /// started (an old one needs no waiting). Unknown counts as long ago.
    /// </summary>
    private static long TaskbarSince(IntPtr taskbar)
    {
        long now = Environment.TickCount64;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)WindowPid(taskbar));
            double age = (DateTime.Now - p.StartTime).TotalMilliseconds;
            return age >= 0 ? now - (long)age : now - SettleMs;
        }
        catch { return now - SettleMs; }
    }

    /// <summary>Every tenth of a second while the window stands.</summary>
    private static void Tick(IntPtr h)
    {
        if (!Held || h != _fake)
        {
            DestroyWindow(h);
            return;
        }
        // never shown (see WM_WINDOWPOSCHANGING); should anything have shown it all the same, hidden again
        if (Native.IsWindowVisible(h)) ShowWindow(h, 0 /* SW_HIDE */);
        if (!Native.IsWindow(_real))
        {
            // Explorer's taskbar went away (Explorer ended or restarts). Out of the way at once: the new taskbar
            // comes with no other window of its class about, and gets a moment before we stand in front again.
            if (Log.On) Log.Write("channels: the taskbar went away; the listening window goes too, until a new one has settled");
            _lost = true;
            DestroyWindow(h);
            return;
        }
        if (Native.GetWindowRect(_real, out var r) && Native.GetWindowRect(h, out var mine) &&
            (r.Left != mine.Left || r.Top != mine.Top || r.Width != mine.Width || r.Height != mine.Height))
            Native.SetWindowPos(h, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        // the taskbar comes to the front of the always-on-top windows when it is clicked: back in front of it
        _first = ComeFirst();
        Ready.Set();
    }

    private static bool ComeFirst()
    {
        if (FindWindow(TrayAutomation.TrayClass, null) == _fake) return true;
        Native.SetWindowPos(_fake, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        return FindWindow(TrayAutomation.TrayClass, null) == _fake;
    }

    private static IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try
        {
            switch (msg)
            {
                case WM_COPYDATA:
                {
                    var request = Read(l);
                    bool asked = request is { Asked: true };
                    if (asked) Interlocked.Increment(ref _inFlight);
                    IntPtr res;
                    try
                    {
                        // icon requests one at a time and in order, each with Explorer's answer as soon as it is given
                        res = request != null ? ToTaskbar(msg, w, l, 0x3 /* BLOCK | ABORTIFHUNG */, IconRequestMs)
                                              : ToTaskbar(msg, w, l);
                    }
                    finally
                    {
                        if (asked)
                        {
                            // the quiet a capture waits for counts from the answer: the app speaks again after it
                            Interlocked.Exchange(ref _lastMessage, Environment.TickCount64);
                            Interlocked.Decrement(ref _inFlight);
                        }
                    }
                    // Explorer says no to an icon it already has. To an app we asked, it must look like the fresh
                    // start it was asked to make, or some never go on to say which message layout they want.
                    return request is { } r && Apply(r, res != IntPtr.Zero) ? new IntPtr(1) : res;
                }
                case WM_TIMER:
                    Tick(h);
                    return IntPtr.Zero;
                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
                case WM_COMMAND:
                    return ToTaskbar(msg, w, l);
                case WM_CLOSE:
                    // Never closes this window. Not passed on either: there is no telling a close meant for the
                    // taskbar (which answers with the shut-down dialog) from one meant for this app, which ending
                    // it gently sends to each of its windows.
                    return IntPtr.Zero;
                case WM_WINDOWPOSCHANGING:
                {
                    // Never shown, whoever asks: a program that shows "the taskbar" by its class name finds this
                    // window first, and shown it would be an empty bar over the taskbar, taking its clicks.
                    var pos = Marshal.PtrToStructure<WINDOWPOS>(l);
                    if ((pos.flags & Native.SWP_SHOWWINDOW) != 0)
                    {
                        pos.flags &= ~Native.SWP_SHOWWINDOW;
                        Marshal.StructureToPtr(pos, l, false);
                    }
                    break;
                }
            }
            // whatever else somebody meant for the taskbar. Our own question is a broadcast-style message the
            // taskbar has no use for.
            if (msg >= WM_USER && msg != _taskbarCreated) return ToTaskbar(msg, w, l);
        }
        catch (Exception ex) { Log.Write($"channels: window procedure: {ex.GetType().Name}: {ex.Message}"); }
        return DefWindowProc(h, msg, w, l);
    }

    private static bool EveryoneAnswered()
    {
        lock (Sync)
            return _awaited.All(path => Channels.Any(c => c.Callback != 0 && string.Equals(c.ExePath, path, StringComparison.OrdinalIgnoreCase)));
    }

    private static IntPtr ToTaskbar(uint msg, IntPtr w, IntPtr l, uint flags = 0x2 /* ABORTIFHUNG */, uint timeoutMs = 3000)
    {
        SendMessageTimeout(_real, msg, w, l, flags, timeoutMs, out IntPtr res);
        return res;
    }

    /// <summary>One Shell_NotifyIcon request, as read from the message.</summary>
    private readonly record struct IconRequest(uint What, IntPtr Hwnd, uint Uid, uint Flags, uint Callback, uint Version, Guid Guid,
                                               uint Pid, int Bytes, bool Capturing, bool Asked);

    /// <summary>
    /// A request as the window gets it, put to use with the answer the taskbar gave (<paramref name="accepted"/>).
    /// True for "add this icon" from a program a capture asked just now.
    /// </summary>
    internal static bool Note(IntPtr lParam, bool accepted) => Read(lParam) is { } r && Apply(r, accepted);

    /// <summary>
    /// Read a Shell_NotifyIcon request on its way to the taskbar: null for anything else. Its picture goes to
    /// <see cref="LiveIcons"/> at once (the app waits for the answer, so the icon it names is still there).
    /// </summary>
    private static IconRequest? Read(IntPtr lParam)
    {
        var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
        // 1 = Shell_NotifyIcon (0 = appbar messages, 3 = "where is this icon"): those just pass through
        if (cds.dwData != new IntPtr(1) || cds.lpData == IntPtr.Zero || cds.cbData < 32) return null;
        IntPtr p = cds.lpData;
        if (U(p, 0) != TraySignature)
        {
            if (Log.On && _capturing) Log.Write($"channels:   icon message with an unknown header 0x{U(p, 0):X} ({cds.cbData} bytes), passed on unread");
            return null;
        }

        // { signature, NIM_ message, NOTIFYICONDATA with 32-bit handles }
        uint what = U(p, 4), hwnd32 = U(p, 12), uid = U(p, 16), flags = U(p, 20), callback = U(p, 24), icon32 = U(p, 28);
        uint version = cds.cbData >= 812 ? U(p, 808) : 0;
        Guid guid = (flags & NIF_GUID) != 0 && cds.cbData >= 960 ? Marshal.PtrToStructure<Guid>(p + 944) : Guid.Empty;
        IntPtr hwnd = new(unchecked((int)hwnd32));
        uint pid = WindowPid(hwnd);
        bool capturing = _capturing, asked = capturing && _askedPids.Contains(pid);
        if (capturing)
        {
            _notes++;
            // only the programs asked count: with live icons on, others keep talking all the while
            if (asked) Interlocked.Exchange(ref _lastMessage, Environment.TickCount64);
        }
        LiveIcons.Note(what, pid, hwnd, uid, guid, flags, new IntPtr(unchecked((int)icon32)));
        return new IconRequest(what, hwnd, uid, flags, callback, version, guid, pid, cds.cbData, capturing, asked);
    }

    /// <summary>
    /// What a request tells about how the icon wants to be called, once the taskbar has answered it. True for
    /// "add this icon" from a program a capture asked just now (its answer is a yes, whatever Explorer said).
    /// </summary>
    private static bool Apply(IconRequest r, bool accepted)
    {
        long now = Environment.TickCount64;
        bool answer = r.Asked && r.What == Native.NIM_ADD;
        // An icon registered from scratch: Explorer took it, or it is the answer to our question. An add Explorer
        // turned down (it has that icon already) changes nothing about how the icon is called: the app may never
        // say which layout it wants after a no, so the one it agreed on before still holds.
        bool fresh = r.What == Native.NIM_ADD && (accepted || answer);
        lock (Sync)
        {
            var c = Channels.FirstOrDefault(x => r.Guid != Guid.Empty ? x.Guid == r.Guid && x.Pid == r.Pid
                                                                      : x.Guid == Guid.Empty && x.Hwnd == r.Hwnd && x.Uid == r.Uid);
            switch ((int)r.What)
            {
                case Native.NIM_ADD:
                case Native.NIM_MODIFY:
                    if (c == null)
                    {
                        if (r.Hwnd == IntPtr.Zero) break;
                        // channels whose window is gone (their program ended without saying so) make room first
                        Channels.RemoveAll(x => x.Hwnd != IntPtr.Zero && !Native.IsWindow(x.Hwnd) && x.Guid == Guid.Empty && x.Pid != r.Pid &&
                                                !string.Equals(Native.ProcessPath(x.Pid), x.ExePath, StringComparison.OrdinalIgnoreCase));
                        c = new IconChannel { Hwnd = r.Hwnd, Uid = r.Uid, Guid = r.Guid, Pid = r.Pid, ExePath = Native.ProcessPath(r.Pid) ?? "" };
                        Channels.Add(c);
                    }
                    if (r.Hwnd != IntPtr.Zero) c.Hwnd = r.Hwnd;
                    if ((r.Flags & NIF_MESSAGE) != 0) c.Callback = r.Callback;
                    if (fresh)
                    {
                        c.Announced = true;
                        c.GaveUp = false;
                        c.Recalled = false;
                        c.Version = 0;   // a NIM_SETVERSION follows if the app wants a newer layout
                    }
                    else if (!c.Announced && c.Hits == 0)
                    {
                        // Some apps never register again but keep refreshing their icon, message number included
                        // (DesktopOK does, every five seconds). The layout was agreed on before we listened; an
                        // app that reuses its structure still carries the version in it.
                        c.Source = r.What == Native.NIM_ADD ? "an add Explorer turned down (it had the icon)" : "the app's own icon updates";
                        c.Version = r.Version is 3 or 4 ? r.Version : 0;
                    }
                    c.Seen = now;
                    break;
                case Native.NIM_SETVERSION:
                    if (c != null) { c.Version = r.Version; c.Seen = now; }
                    break;
                case Native.NIM_DELETE:
                    if (c != null) Channels.Remove(c);
                    break;
            }
        }
        if (Log.On && r.Capturing)
            Log.Write($"channels:   {(r.What switch { 0 => "add", 1 => "modify", 2 => "delete", 3 => "focus", 4 => "version", _ => "?" + r.What })} " +
                      $"from {Path.GetFileName(Native.ProcessPath(r.Pid) ?? "?")} window 0x{r.Hwnd.ToInt64():X} id {r.Uid} flags 0x{r.Flags:X} " +
                      $"message 0x{r.Callback:X} version {r.Version}{(r.Guid != Guid.Empty ? " guid " + r.Guid : "")} ({r.Bytes} bytes)" +
                      (r.What == Native.NIM_ADD ? (accepted ? ", taken" : answer ? ", answered yes by us" : ", turned down") : ""));
        return answer;
    }

    private static uint U(IntPtr p, int offset) => unchecked((uint)Marshal.ReadInt32(p, offset));

    private static uint WindowPid(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        return pid;
    }

    // ---- interop only this class needs -----------------------------------------------------------------------

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public Native.POINT pt; public uint extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, IntPtr instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string? title, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint msg, uint action, IntPtr info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMessage(out MSG msg, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr proc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeoutMs, out IntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SendNotifyMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    /// <summary>The title as the window manager has it: unlike GetWindowText this never calls into the other program.</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(IntPtr h, System.Text.StringBuilder text, int max);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
