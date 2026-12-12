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
/// to the real taskbar unchanged.
///
/// Not every app answers. For those the message number is worked out without them where that is possible
/// (see <see cref="Guesses"/>), and the layout is settled by watching the first right click.
/// </summary>
internal static class TrayChannels
{
    private const uint WM_DESTROY = 0x0002, WM_COPYDATA = 0x004A, WM_COMMAND = 0x0111, WM_TIMER = 0x0113;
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
    private const int ERROR_ACCESS_DENIED = 5;

    private static readonly object Sync = new();
    private static readonly List<IconChannel> Channels = new();
    private static readonly Dictionary<uint, (long When, int Times)> Asked = new();   // process id → last asked, how often
    private const int MaxAsks = 2;
    private static readonly object CaptureGate = new();
    private static readonly ManualResetEventSlim Idle = new(true);
    private static HashSet<string> _learning = new(StringComparer.OrdinalIgnoreCase);

    // one capture at a time; these belong to the capture thread
    private static IntPtr _real, _fake;
    private static long _started, _lastMessage;
    private static int _notes;
    private static uint _taskbarCreated;
    private static WndProcDelegate? _proc;
    private static bool _patient;
    private static HashSet<string> _awaited = new(StringComparer.OrdinalIgnoreCase);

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
    /// Ask the running programs behind these paths how their icons want to be called. Returns at once.
    /// A process that was asked less than <paramref name="againAfterMs"/> ago is left alone.
    /// </summary>
    public static void LearnAsync(IEnumerable<string> exePaths, long againAfterMs = long.MaxValue)
    {
        var wanted = new HashSet<string>(exePaths.Where(p => !string.IsNullOrEmpty(p)), StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return;
        new Thread(() =>
        {
            try { Learn(wanted, againAfterMs); }
            catch (Exception ex) { Log.Write($"channels: learning failed: {ex.GetType().Name}: {ex.Message}"); }
        }) { IsBackground = true, Name = "tray channels" }.Start();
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
                Capture(targets.Keys, windows, awaited, patient);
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
    /// Message numbers that can be had without the program's answer. Three cases:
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
    /// A program that runs with higher rights than we do (NVIDIA's settings icon belongs to a system process)
    /// may never get our question: Windows does not deliver messages upwards. The one exception Windows makes
    /// for a tray icon's window is the icon's own message number, or Explorer could not report clicks either.
    /// So for such a window, the single number between WM_USER and 0xBFFF that is let through is the one. Each
    /// number is tried with an empty message, which for an icon means "no event".
    /// </summary>
    private static List<IconChannel> Guesses(Dictionary<uint, string> targets, Dictionary<uint, List<IntPtr>> windows)
    {
        var found = new List<IconChannel>();
        List<TrayRegEntry>? records = null;
        uint nobodyListens = Native.RegisterWindowMessage("TrayFolders.NobodyListens");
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

            // shielded from us? Then a message nobody can have asked for must bounce.
            if (PostMessage(list[0], nobodyListens, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != ERROR_ACCESS_DENIED) continue;
            records ??= TrayRegistry.ReadAll();
            foreach (uint uid in records.Where(r => r.Uid != null && string.Equals(r.ExePath, path, StringComparison.OrdinalIgnoreCase))
                                        .Select(r => r.Uid!.Value).Distinct())
            {
                IntPtr h = list.FirstOrDefault(w => Native.IconRect(w, uid, Guid.Empty, out _));
                if (h == IntPtr.Zero) continue;
                uint only = 0;
                int passed = 0;
                for (uint msg = WM_USER; msg <= 0xBFFF && passed < 2; msg++)
                    if (PostMessage(h, msg, IntPtr.Zero, IntPtr.Zero)) { passed++; only = msg; }
                if (Log.On) Log.Write($"channels: {Path.GetFileName(path)} ({pid}) runs with higher rights; of the private message numbers, Windows lets " +
                                      (passed == 1 ? $"only 0x{only:X} through to its icon window 0x{h.ToInt64():X} (icon {uid})" : passed == 0 ? "none through" : "several through, so it is not clear which is the icon's"));
                // version 4 first: an app with the classic layout ignores it, the other way round a menu can open in the wrong place
                if (passed == 1)
                    found.Add(new IconChannel { Hwnd = h, Uid = uid, Callback = only, Version = 4, Pid = pid, ExePath = path, Seen = now,
                                                Source = "the one number Windows lets through to it" });
            }
        }
        return found;
    }

    private static void Capture(ICollection<uint> pids, Dictionary<uint, List<IntPtr>> windows, HashSet<string> awaited, bool patient)
    {
        _notes = 0;
        _awaited = awaited;
        _patient = patient;
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        _real = Native.FindTopLevel(TrayAutomation.TrayClass);
        if (_real == IntPtr.Zero) { Log.Write("channels: no taskbar window"); return; }

        IntPtr inst = GetModuleHandle(null);
        _proc = WndProc;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
            hInstance = inst,
            lpszClassName = TrayAutomation.TrayClass,
        };
        if (RegisterClassEx(ref wc) == 0) { Log.Write($"channels: RegisterClass failed ({Marshal.GetLastWin32Error()})"); return; }
        try
        {
            Native.GetWindowRect(_real, out var r);
            // never shown; it only has to be the first "Shell_TrayWnd" in z-order
            _fake = CreateWindowEx((uint)(Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE), TrayAutomation.TrayClass,
                null, WS_POPUP, r.Left, r.Top, r.Width, r.Height, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            if (_fake == IntPtr.Zero) { Log.Write($"channels: CreateWindow failed ({Marshal.GetLastWin32Error()})"); return; }

            bool first = ComeFirst();
            if (Log.On) Log.Write($"channels: listening window 0x{_fake.ToInt64():X} in front of taskbar 0x{_real.ToInt64():X}: {first}");
            if (first)
            {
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
                _lastMessage = Environment.TickCount64;
                Interlocked.Exchange(ref _started, _lastMessage);
                SetTimer(_fake, new UIntPtr(1), 100, IntPtr.Zero);
            }
            else DestroyWindow(_fake);

            while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        finally
        {
            _fake = IntPtr.Zero;
            UnregisterClass(TrayAutomation.TrayClass, inst);
        }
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
                    bool add = Note(l);
                    IntPtr res = ToTaskbar(msg, w, l);
                    // Explorer says no to an icon it already has. To the app it must look like the fresh start it
                    // was asked to make, or some never go on to say which message layout they want.
                    return add ? new IntPtr(1) : res;
                }
                case WM_TIMER:
                {
                    long now = Environment.TickCount64, age = now - Interlocked.Read(ref _started);
                    bool enough = age > MaxMs || (age > MinMs && now - _lastMessage > QuietMs);
                    // a program asked for the first time gets longer, as long as somebody is still missing
                    if (_patient && !EveryoneAnswered()) enough = age > PatientMs;
                    if (enough) DestroyWindow(h);
                    else ComeFirst();
                    return IntPtr.Zero;
                }
                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
                case WM_COMMAND:
                    return ToTaskbar(msg, w, l);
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

    private static IntPtr ToTaskbar(uint msg, IntPtr w, IntPtr l)
    {
        SendMessageTimeout(_real, msg, w, l, 0x2 /* ABORTIFHUNG */, 3000, out IntPtr res);
        return res;
    }

    /// <summary>Read a Shell_NotifyIcon request. True for "add this icon".</summary>
    private static bool Note(IntPtr lParam)
    {
        var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
        // 1 = Shell_NotifyIcon (0 = appbar messages, 3 = "where is this icon"): those just pass through
        if (cds.dwData != new IntPtr(1) || cds.lpData == IntPtr.Zero || cds.cbData < 32) return false;
        IntPtr p = cds.lpData;
        if (U(p, 0) != TraySignature)
        {
            if (Log.On) Log.Write($"channels:   icon message with an unknown header 0x{U(p, 0):X} ({cds.cbData} bytes), passed on unread");
            return false;
        }

        // { signature, NIM_ message, NOTIFYICONDATA with 32-bit handles }
        uint what = U(p, 4), hwnd32 = U(p, 12), uid = U(p, 16), flags = U(p, 20), callback = U(p, 24);
        uint version = cds.cbData >= 812 ? U(p, 808) : 0;
        Guid guid = (flags & NIF_GUID) != 0 && cds.cbData >= 960 ? Marshal.PtrToStructure<Guid>(p + 944) : Guid.Empty;
        IntPtr hwnd = new(unchecked((int)hwnd32));
        uint pid = WindowPid(hwnd);
        long now = Environment.TickCount64;
        _lastMessage = now;
        _notes++;

        lock (Sync)
        {
            var c = Channels.FirstOrDefault(x => guid != Guid.Empty ? x.Guid == guid && x.Pid == pid
                                                                    : x.Guid == Guid.Empty && x.Hwnd == hwnd && x.Uid == uid);
            switch ((int)what)
            {
                case Native.NIM_ADD:
                case Native.NIM_MODIFY:
                    if (c == null)
                    {
                        if (hwnd == IntPtr.Zero) break;
                        c = new IconChannel { Hwnd = hwnd, Uid = uid, Guid = guid, Pid = pid, ExePath = Native.ProcessPath(pid) ?? "" };
                        Channels.Add(c);
                    }
                    if (hwnd != IntPtr.Zero) c.Hwnd = hwnd;
                    if ((flags & NIF_MESSAGE) != 0) c.Callback = callback;
                    if (what == Native.NIM_ADD)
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
                        c.Source = "the app's own icon updates";
                        c.Version = version is 3 or 4 ? version : 0;
                    }
                    c.Seen = now;
                    break;
                case Native.NIM_SETVERSION:
                    if (c != null) { c.Version = version; c.Seen = now; }
                    break;
                case Native.NIM_DELETE:
                    if (c != null) Channels.Remove(c);
                    break;
            }
        }
        if (Log.On)
            Log.Write($"channels:   {(what switch { 0 => "add", 1 => "modify", 2 => "delete", 3 => "focus", 4 => "version", _ => "?" + what })} " +
                      $"from {Path.GetFileName(Native.ProcessPath(pid) ?? "?")} window 0x{hwnd.ToInt64():X} id {uid} flags 0x{flags:X} " +
                      $"message 0x{callback:X} version {version}{(guid != Guid.Empty ? " guid " + guid : "")} ({cds.cbData} bytes)");
        return what == Native.NIM_ADD;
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, IntPtr instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string? title, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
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
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    /// <summary>The title as the window manager has it: unlike GetWindowText this never calls into the other program.</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(IntPtr h, System.Text.StringBuilder text, int max);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
