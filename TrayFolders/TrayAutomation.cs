using System.Diagnostics;
using System.Windows.Automation;

namespace TrayFolders;

internal enum ClickKind { Left, Right, Double }
internal enum ForwardResult { Ok, Launched, NotFound, Failed }

/// <summary>A native tray icon button as seen through UI Automation.</summary>
internal sealed class TrayButton
{
    public required AutomationElement Element { get; init; }
    public string Name { get; init; } = "";
    public Native.RECT Bounds { get; init; }
    public bool InOverflow { get; init; }
    /// <summary>BGRA grab of the icon area (PixSize×PixSize), used for matching against snapshots.</summary>
    public byte[]? Pixels { get; set; }
    public int PixSize { get; set; }
}

/// <summary>
/// Windows 11's tray is XAML inside Explorer; UI Automation is the one supported door into it.
/// Icons are "SystemTray.NormalButton" elements with AutomationId "NotifyItemIcon": Invoke = left click,
/// keyboard focus + the Menu key = right click. Icons parked in the overflow only exist while its flyout
/// is open, so that flyout is opened with ~0 opacity for the moment we need it.
/// </summary>
internal static class TrayAutomation
{
    public const string TrayClass = "Shell_TrayWnd";
    public const string OverflowClass = "TopLevelWindowForOverflowXamlIsland";
    /// <summary>One click is delivered at a time; cleaning up after a click waits its turn here too.</summary>
    internal static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>
    /// The taskbar's window. The visible one: a window of the same class that another program keeps hidden in front
    /// of it (to hear what apps send the taskbar, as TrayChannels does) is not the taskbar.
    /// </summary>
    public static IntPtr FindTray() => Native.FindTopLevel(TrayClass, preferVisible: true);
    public static IntPtr FindOverflow() => Native.FindTopLevel(OverflowClass, preferVisible: true);

    /// <summary>The child window that hosts a XAML island's content (the taskbar has one for the tray).</summary>
    private const string XamlHostClass = "Windows.UI.Composition.DesktopWindowContentBridge";

    /// <summary>
    /// Find elements inside one of Explorer's XAML windows, with Name and BoundingRectangle cached.
    /// While a tooltip is showing (the pointer rests on any tray icon, a folder's own icon included) Explorer
    /// adds a popup window next to the content and a search from the top window comes back empty until the
    /// tooltip is gone. A search that starts at the content window itself still works, so that is tried next.
    /// </summary>
    private static List<AutomationElement> FindInXaml(IntPtr hwnd, Condition cond)
    {
        var res = new List<AutomationElement>();
        var req = new CacheRequest { AutomationElementMode = AutomationElementMode.Full };
        req.Add(AutomationElement.NameProperty);
        req.Add(AutomationElement.BoundingRectangleProperty);
        using (req.Activate())
        {
            foreach (AutomationElement el in AutomationElement.FromHandle(hwnd).FindAll(TreeScope.Descendants, cond)) res.Add(el);
            if (res.Count > 0) return res;
            foreach (IntPtr host in Native.ChildWindows(hwnd, XamlHostClass))
            {
                try
                {
                    foreach (AutomationElement el in AutomationElement.FromHandle(host).FindAll(TreeScope.Descendants, cond)) res.Add(el);
                }
                catch { /* that host went away; the others may still answer */ }
            }
            if (Log.On && res.Count > 0) Log.Write($"  0x{hwnd.ToInt64():X} looked empty from the top (a tooltip is showing); found {res.Count} from its content window");
        }
        return res;
    }

    public static List<TrayButton> ReadButtons(IntPtr hwnd, bool overflow, bool capture)
    {
        var list = new List<TrayButton>();
        if (hwnd == IntPtr.Zero) return list;
        try
        {
            var found = FindInXaml(hwnd, new PropertyCondition(AutomationElement.AutomationIdProperty, "NotifyItemIcon"));
            if (Log.On && found.Count == 0) Log.Write($"  UI Automation found no icon buttons under 0x{hwnd.ToInt64():X}");

            byte[]? winPixels = null;
            int winW = 0, winH = 0;
            Native.RECT winRect = default;
            if (capture && overflow && Native.GetWindowRect(hwnd, out winRect))
                winPixels = Gfx.CaptureWindow(hwnd, out winW, out winH);

            foreach (AutomationElement el in found)
            {
                System.Windows.Rect r;
                string name;
                try { r = el.Cached.BoundingRectangle; name = el.Cached.Name ?? ""; }
                catch { continue; }
                if (r.IsEmpty || double.IsInfinity(r.Width) || r.Width < 4 || r.Height < 4) continue;

                var b = new TrayButton
                {
                    Element = el,
                    Name = name,
                    InOverflow = overflow,
                    Bounds = new Native.RECT { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom },
                };
                if (capture) GrabPixels(b, winPixels, winW, winH, winRect);
                list.Add(b);
            }
        }
        catch (Exception ex)
        {
            // Explorer busy or restarting: report what we have
            Log.Write($"  reading {(overflow ? "flyout" : "tray")} buttons failed after {list.Count}: {ex.GetType().Name}: {ex.Message}");
        }
        if (Log.On && list.Count == 0)
            Log.Write($"  read 0 {(overflow ? "flyout" : "tray")} buttons from window 0x{hwnd.ToInt64():X} " +
                      $"(thread {Thread.CurrentThread.GetApartmentState()}, visible {Native.IsWindowVisible(hwnd)})");
        return list;
    }

    private static void GrabPixels(TrayButton b, byte[]? winPixels, int winW, int winH, Native.RECT winRect)
    {
        var r = b.Bounds;
        double scale = Native.MonitorAt(r.Left + 2, r.Top + r.Height / 2).scale;
        int size = (int)Math.Round(16 * scale);
        // a tray slot is 32 DIPs wide; some buttons report a far wider rectangle, the icon is still in the first slot
        int slot = (int)Math.Round(32 * scale);
        int w = b.InOverflow ? r.Width : Math.Min(r.Width, slot);
        int x = r.Left + (w - size) / 2;
        int y = r.Top + (r.Height - size) / 2;
        byte[]? px;
        if (b.InOverflow)
            px = winPixels == null ? null : Gfx.Slice(winPixels, winW, winH, x - winRect.Left, y - winRect.Top, size);
        else
        {
            px = Gfx.CaptureScreen(x, y, size, size);
            if (px != null && Gfx.IsFlat(px)) px = null;
        }
        b.Pixels = px;
        b.PixSize = size;
    }

    /// <summary>The "show hidden icons" chevron: a tray-slot-sized system button (the input indicator is wider).</summary>
    public static AutomationElement? FindChevron(IntPtr tray)
    {
        if (tray == IntPtr.Zero) return null;
        try
        {
            var found = FindInXaml(tray, new AndCondition(
                new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"),
                new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton")));

            AutomationElement? best = null;
            double bestWidth = double.MaxValue;
            foreach (AutomationElement el in found)
            {
                var r = el.Cached.BoundingRectangle;
                if (r.IsEmpty || double.IsInfinity(r.Width)) continue;
                string name = el.Cached.Name ?? "";
                if (name.Contains("idden", StringComparison.OrdinalIgnoreCase)) return el;
                double scale = Native.MonitorAt((int)r.Left + 2, (int)(r.Top + r.Height / 2)).scale;
                if (r.Width <= 36 * scale && r.Width < bestWidth) { best = el; bestWidth = r.Width; }
            }
            if (Log.On && best == null) Log.Write($"  no ^ button among {found.Count} system tray buttons");
            return best;
        }
        catch (Exception ex)
        {
            Log.Write($"  looking for the ^ button failed: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    internal static void Invoke(AutomationElement el) =>
        ((InvokePattern)el.GetCurrentPattern(InvokePattern.Pattern)).Invoke();

    private static bool Act(TrayButton b, ClickKind kind)
    {
        var r = b.Bounds;
        int cx = r.Left + Math.Min(r.Width, r.Height) / 2, cy = r.Top + r.Height / 2;
        try
        {
            switch (kind)
            {
                case ClickKind.Left:
                    Invoke(b.Element);
                    return true;
                case ClickKind.Right:
                    // Explorer turns the Menu key on a focused tray button into a right click for the owning app,
                    // and moves the mouse pointer onto that button first, so the app's menu opens at its own icon
                    // (for a hidden icon: at its place in the invisible ^ flyout, right above the tray).
                    b.Element.SetFocus();
                    Thread.Sleep(70);
                    Native.TapKey(Native.VK_APPS);
                    return true;
                default:
                    // A real double click needs real mouse input; borrow the pointer for a moment.
                    Native.GetCursorPos(out var old);
                    Native.SetCursorPos(cx, cy);
                    Thread.Sleep(40);
                    var down = new Native.INPUT { type = 0 }; down.U.mi = new Native.MOUSEINPUT { dwFlags = 0x0002 };
                    var up = new Native.INPUT { type = 0 }; up.U.mi = new Native.MOUSEINPUT { dwFlags = 0x0004 };
                    int sz = System.Runtime.InteropServices.Marshal.SizeOf<Native.INPUT>();
                    Native.SendInput(2, new[] { down, up }, sz);
                    Thread.Sleep(60);
                    Native.SendInput(2, new[] { down, up }, sz);
                    Thread.Sleep(80);
                    Native.SetCursorPos(old.X, old.Y);
                    return true;
            }
        }
        catch
        {
            if (kind == ClickKind.Right)
            {
                try { Native.RightClickAt(cx, cy); return true; } catch { }
            }
            return false;
        }
    }

    /// <summary>Registry entries whose executable is currently running (the only ones that can own a live icon).</summary>
    public static List<TrayRegEntry> LiveEntries(List<TrayRegEntry> all, HashSet<string> running) =>
        all.Where(e => running.Contains(e.ExePath)).ToList();

    private static string Spot(List<string> keys, Dictionary<string, Native.RECT> where)
    {
        foreach (string k in keys)
            if (where.TryGetValue(k, out var r)) return r.ToString();
        return "nowhere";
    }

    private static string Span(List<TrayButton> buttons)
    {
        if (buttons.Count == 0) return "(none)";
        var all = buttons[0].Bounds;
        foreach (var b in buttons) all = Native.RECT.Union(all, b.Bounds);
        return all.ToString();
    }

    /// <summary>Deliver a click to the real tray icon behind a folder item.</summary>
    public static ForwardResult Forward(FolderItem item, ClickKind kind, AppConfig cfg)
    {
        // The short way: tell the icon's owner directly (see TrayChannels). Instant, and the app's menu or
        // window opens at the mouse pointer because Explorer's hidden-icons flyout is not involved.
        TrayChannels.WaitIfLearning(item.ExePath, 3500);
        var channel = TrayChannels.For(item);
        if (channel != null)
        {
            bool done = TrayChannels.Deliver(channel, kind, out string how);
            if (Log.On)
                Log.Write($"forward {kind} '{item.Title}' ({Path.GetFileName(item.ExePath)}): directly to window 0x{channel.Hwnd.ToInt64():X}, " +
                          $"message 0x{channel.Callback:X}, v{channel.Version}: {how}{(done ? "" : ", going through Explorer")}");
            if (done)
            {
                AppStarts.IconBack(item.ExePath);
                return ForwardResult.Ok;
            }
        }

        // The long way: press the real icon inside Explorer.
        Gate.Wait();
        try
        {
            // The first click of a double click on a closed app's icon has just started the app, which has no icon
            // yet: the second click has nothing to do, and need not open the ^ flyout to find that out.
            if (kind == ClickKind.Double && AppStarts.Recent(item.ExePath))
            {
                if (Log.On) Log.Write($"forward {kind} '{item.Title}' ({Path.GetFileName(item.ExePath)}): the app was started a moment ago, nothing to do");
                return ForwardResult.Launched;
            }
            var all = TrayRegistry.ReadAll();
            var running = ProcessSnapshot.RunningPaths();
            var live = LiveEntries(all, running);
            IntPtr tray = FindTray();

            var main = ReadButtons(tray, overflow: false, capture: true);
            var spots = IconLocator.Locate(live);
            var match = Matcher.Match(main, live, cfg, spots);
            var btn = Matcher.Resolve(item, match);
            if (Log.On)
                Log.Write($"forward {kind} '{item.Title}' ({Path.GetFileName(item.ExePath)}): {live.Count} live entries, {spots.Count} placed by Explorer, " +
                          $"{main.Count} tray buttons, {match.Count} paired; in tray: {(btn != null ? $"yes at {btn.Bounds}" : "no")}");
            if (btn != null)
            {
                AppStarts.IconBack(item.ExePath);
                return Act(btn, kind) ? ForwardResult.Ok : ForwardResult.Failed;
            }

            var taken = match.Keys();
            using (var ov = OverflowSession.Open(tray))
            {
                if (Log.On) Log.Write(ov == null ? "  no ^ flyout to open" : $"  ^ flyout open: {ov.Buttons.Count} buttons");
                if (ov != null)
                {
                    var rest = live.Where(e => !taken.Contains(e.Key)).ToList();
                    var mine = TrayRegistry.Siblings(rest, item).Select(e => e.Key).ToList();
                    // asked again now that the flyout is open: Explorer answers with the places inside it
                    var where = IconLocator.Locate(rest);
                    btn = Matcher.Resolve(item, Matcher.Match(ov.Buttons, rest, cfg, where));
                    // Explorer has the icon, yet no button we read sits at that spot: the flyout was still
                    // opening when we looked. Look again for a moment before giving up.
                    for (int i = 0; btn == null && i < 8 && mine.Any(where.ContainsKey); i++)
                    {
                        if (Log.On) Log.Write($"  not yet: Explorer puts it at {Spot(mine, where)}, buttons span {Span(ov.Buttons)}");
                        Thread.Sleep(70);
                        ov.Reread();
                        where = IconLocator.Locate(rest);
                        btn = Matcher.Resolve(item, Matcher.Match(ov.Buttons, rest, cfg, where));
                    }
                    if (Log.On)
                        Log.Write($"  in flyout: {(btn != null ? $"yes at {btn.Bounds} '{Matcher.FirstLine(btn.Name)}'" : "no")}; " +
                                  $"its records: {mine.Count}, Explorer puts it at {Spot(mine, where)}, buttons span {Span(ov.Buttons)}");
                    if (btn != null)
                    {
                        AppStarts.IconBack(item.ExePath);
                        var before = Native.VisibleTopLevels();
                        bool ok = Act(btn, kind);
                        ov.Finish(kind, before, item.ExePath);
                        return ok ? ForwardResult.Ok : ForwardResult.Failed;
                    }
                }
            }

            // Nothing to press. If Explorer has no icon at all for this app (it is not running, or it runs in the
            // background without one, as a service does), starting the program is what brings it up.
            if (kind != ClickKind.Right && File.Exists(item.ExePath) &&
                (!running.Contains(item.ExePath) ||
                 (item.ExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && IconLocator.Present(new[] { item }, all).Count == 0)))
            {
                if (Log.On) Log.Write($"  no tray icon for it ({(running.Contains(item.ExePath) ? "it runs in the background" : "not running")}): starting {item.ExePath}");
                return AppStarts.Start(item.ExePath) ? ForwardResult.Launched : ForwardResult.Failed;
            }
            return ForwardResult.NotFound;
        }
        catch { return ForwardResult.Failed; }
        finally
        {
            Gate.Release();
            // this click took the long way: ask the app again in a moment, so that the next one need not
            if (channel == null)
                Task.Delay(2500).ContinueWith(_ => TrayChannels.LearnAsync(new[] { item }, againAfterMs: 30_000));
        }
    }

    /// <summary>Which registry entries currently have a button in the visible part of the tray.</summary>
    public static HashSet<string> KeysVisibleInTray(List<TrayRegEntry> all, HashSet<string> running, AppConfig cfg)
    {
        var live = LiveEntries(all, running);
        var main = ReadButtons(FindTray(), overflow: false, capture: true);
        return Matcher.Match(main, live, cfg, IconLocator.Locate(live)).Keys();
    }

    /// <summary>The registry entries behind the icons that are visible in the tray right now, left to right.</summary>
    public static List<TrayRegEntry> EntriesVisibleInTray(AppConfig cfg)
    {
        var live = LiveEntries(TrayRegistry.ReadAll(), ProcessSnapshot.RunningPaths());
        var main = ReadButtons(FindTray(), overflow: false, capture: true);
        return Matcher.Match(main, live, cfg, IconLocator.Locate(live)).OnePerButton();
    }

    /// <summary>Tooltips of the icons that currently sit in the visible part of the tray.</summary>
    public static HashSet<string> NamesVisibleInTray() =>
        ReadButtons(FindTray(), overflow: false, capture: false).Select(b => b.Name).ToHashSet();

    /// <summary>Undo a leftover transparent overflow flyout (e.g. after a crash mid-click).</summary>
    public static void ResetOverflowAlpha()
    {
        IntPtr h = Native.FindTopLevel(OverflowClass);
        if (h == IntPtr.Zero) return;
        long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
        if ((ex & Native.WS_EX_LAYERED) == 0) return;
        Native.SetLayeredWindowAttributes(h, 0, 255, Native.LWA_ALPHA);
        Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex & ~Native.WS_EX_LAYERED));
    }
}

/// <summary>
/// Starting the app behind the faded icon of a closed app, once. A double click, or a second click while the
/// app is still coming up, would start it a second time, so a start of the same program within a few seconds
/// of the last one does nothing. Once a click has reached its icon, or after those seconds, a click on its
/// faded icon starts it again: the user closed it, or the first start came to nothing.
/// </summary>
internal static class AppStarts
{
    /// <summary>How long after a start of a program another start of it does nothing.</summary>
    internal const int QuietMs = 5000;
    private static readonly Dictionary<string, long> Started = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Only the off-screen tests set this: it is called instead of starting the program, which is then not started.</summary>
    internal static Func<string, bool>? StartOverride = null;

    /// <summary>
    /// Start the program, unless it was started less than <see cref="QuietMs"/> ago. True if it was started, now
    /// or then; false if it could not be started.
    /// </summary>
    public static bool Start(string exePath)
    {
        long now = Environment.TickCount64;
        lock (Started)
        {
            if (Started.TryGetValue(exePath, out long at) && now - at < QuietMs)
            {
                if (Log.On) Log.Write($"  {Path.GetFileName(exePath)} was started {now - at} ms ago: not starting it again");
                return true;
            }
            Started[exePath] = now;
        }
        bool started;
        try
        {
            if (StartOverride != null) started = StartOverride(exePath);
            else
            {
                Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
                started = true;
            }
        }
        catch { started = false; }
        // nothing was started: the next click tries again
        if (!started) IconBack(exePath);
        return started;
    }

    /// <summary>Started less than <see cref="QuietMs"/> ago, and its icon has not been reached since.</summary>
    public static bool Recent(string exePath)
    {
        lock (Started) return Started.TryGetValue(exePath, out long at) && Environment.TickCount64 - at < QuietMs;
    }

    /// <summary>
    /// A click reached the program's icon (or the start failed): a later start of it is a start of its own,
    /// not a second click on the way.
    /// </summary>
    public static void IconBack(string exePath)
    {
        lock (Started) Started.Remove(exePath);
    }
}

/// <summary>Opens Explorer's overflow flyout invisibly, exposes its buttons, and closes it again.</summary>
internal sealed class OverflowSession : IDisposable
{
    private IntPtr _tray, _hwnd;
    private long _oldEx;
    private bool _opened, _alpha, _finished;
    public List<TrayButton> Buttons { get; private set; } = new();

    /// <summary>Call with the click gate held (see <see cref="TrayAutomation.Gate"/>).</summary>
    public static OverflowSession? Open(IntPtr tray)
    {
        var s = new OverflowSession { _tray = tray, _hwnd = TrayAutomation.FindOverflow() };
        // an earlier click of ours may still be holding the flyout open (a double click's first half): keep it
        lock (Sync) { if (_owner != null) _owner._lastClick = Environment.TickCount64; }
        bool wasOpen = s._hwnd != IntPtr.Zero && Native.IsWindowVisible(s._hwnd);
        if (!wasOpen && !s.OpenIt()) return null;      // nothing is hidden

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 1500)
        {
            if (s._hwnd == IntPtr.Zero || !Native.IsWindow(s._hwnd))
            {
                s._hwnd = TrayAutomation.FindOverflow();
                if (s._opened) s.MakeInvisible();
            }
            if (s._hwnd != IntPtr.Zero && Native.IsWindowVisible(s._hwnd))
            {
                s.Buttons = TrayAutomation.ReadButtons(s._hwnd, overflow: true, capture: true);
                if (s.Buttons.Count > 0) break;
            }
            else if (!s._opened && sw.ElapsedMilliseconds > 200)
            {
                // it was open when we came and has closed since (the user clicked somewhere): open it ourselves
                if (!s.OpenIt()) return null;
            }
            Thread.Sleep(30);
        }
        // The flyout slides into place and fills in over a few frames. Positions matter (icons are told apart
        // by where Explorer says they are), so wait until two looks in a row agree.
        var settle = Stopwatch.StartNew();
        while (s.Buttons.Count > 0 && settle.ElapsedMilliseconds < 600)
        {
            Thread.Sleep(50);
            var again = TrayAutomation.ReadButtons(s._hwnd, overflow: true, capture: true);
            bool same = SameLayout(again, s.Buttons);
            if (again.Count > 0) s.Buttons = again;
            if (same) break;
        }
        return s;
    }

    private bool OpenIt()
    {
        var chevron = TrayAutomation.FindChevron(_tray);
        if (chevron == null && TrayChevron.IsHidden)
        {
            // Windows' ^ arrow is switched off: nothing to press, and no way into the flyout. Switch it on for
            // as long as this click takes; Explorer follows within a moment (about a tenth of a second).
            if (!TrayChevron.Set(false, "to reach an icon behind it", lent: true)) return false;
            lock (Sync) _arrowBorrowed = true;
            var sw = Stopwatch.StartNew();
            while (chevron == null && sw.ElapsedMilliseconds < 2500)
            {
                Thread.Sleep(40);
                chevron = TrayAutomation.FindChevron(_tray);
            }
            if (Log.On) Log.Write(chevron != null ? $"  the ^ arrow is there after {sw.ElapsedMilliseconds} ms" : "  the ^ arrow did not come up");
        }
        if (chevron == null) { ReturnArrow(); return false; }
        MakeInvisible();
        try { TrayAutomation.Invoke(chevron); }
        catch { RestoreAlpha(); ReturnArrow(); return false; }
        _opened = true;
        return true;
    }

    /// <summary>Windows' ^ arrow was off and one of our clicks switched it on to get into the flyout.</summary>
    private static bool _arrowBorrowed;

    /// <summary>
    /// The arrow was just set on purpose (the Settings page, the app's exit): a click still under way must
    /// not switch it off again when it ends.
    /// </summary>
    public static void ArrowDecided()
    {
        lock (Sync) _arrowBorrowed = false;
    }

    /// <summary>The flyout is closed again: switch Windows' ^ arrow off again if a click of ours switched it on.</summary>
    private static void ReturnArrow()
    {
        lock (Sync)
        {
            if (!_arrowBorrowed) return;
            _arrowBorrowed = false;
        }
        TrayChevron.Set(true, "the click is over", lent: true);
    }

    private static bool SameLayout(List<TrayButton> a, List<TrayButton> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Bounds.Left != b[i].Bounds.Left || a[i].Bounds.Top != b[i].Bounds.Top) return false;
        return true;
    }

    /// <summary>Look at the flyout's buttons again (it may not have finished opening the first time).</summary>
    public void Reread()
    {
        if (_hwnd == IntPtr.Zero || !Native.IsWindowVisible(_hwnd)) return;
        var again = TrayAutomation.ReadButtons(_hwnd, overflow: true, capture: true);
        if (again.Count > 0) Buttons = again;
    }

    private void MakeInvisible()
    {
        if (_hwnd == IntPtr.Zero || _alpha) return;
        _oldEx = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(_oldEx | Native.WS_EX_LAYERED));
        // alpha 1/255: invisible to the eye but still a normal input target for Explorer
        Native.SetLayeredWindowAttributes(_hwnd, 0, 1, Native.LWA_ALPHA);
        _alpha = true;
    }

    private void RestoreAlpha()
    {
        if (!_alpha || _hwnd == IntPtr.Zero) return;
        Native.SetLayeredWindowAttributes(_hwnd, 0, 255, Native.LWA_ALPHA);
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(_oldEx & ~Native.WS_EX_LAYERED));
        _alpha = false;
    }

    private void CloseNow()
    {
        if (_hwnd != IntPtr.Zero && Native.IsWindowVisible(_hwnd))
        {
            try
            {
                var chevron = TrayAutomation.FindChevron(_tray);
                if (chevron != null) TrayAutomation.Invoke(chevron);
            }
            catch { }
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 1000 && Native.IsWindowVisible(_hwnd)) Thread.Sleep(30);
        }
        RestoreAlpha();
        ReturnArrow();
    }

    // ---- closing it again -------------------------------------------------------------------------
    // Closing the flyout hands the foreground back to the taskbar, and that dismisses whatever the clicked app
    // has just popped up next to its icon: its menu (many apps draw their own instead of a standard Windows
    // menu) or a small panel that closes when it loses focus. So after a click the flyout stays, invisible,
    // for as long as such a pop-up is showing, and is closed once the app's answer is over.

    private enum Reaction { Nothing, Popup, Window }

    private static readonly object Sync = new();
    /// <summary>The session that opened the flyout and still has to close it.</summary>
    private static OverflowSession? _owner;
    private HashSet<IntPtr> _before = new();
    private readonly List<string> _targets = new();
    private long _lastClick;
    private int _patience;

    /// <summary>
    /// The click has been delivered: close the flyout when the app is done answering it.
    /// <paramref name="before"/> is what was on screen before the click, <paramref name="exePath"/> the app clicked.
    /// </summary>
    public void Finish(ClickKind kind, HashSet<IntPtr> before, string exePath)
    {
        if (_finished) return;
        _finished = true;
        // an app may take a moment to build its menu; a left click usually answers at once or not at all
        int patience = kind == ClickKind.Right ? 3000 : 700;
        lock (Sync)
        {
            // the flyout was already open: if an earlier click of ours is still waiting to close it, tell that one
            var owner = _opened ? this : _owner;
            if (owner == null) return;                  // the user had it open: leave it alone
            owner._targets.Add(exePath);
            owner._lastClick = Environment.TickCount64;
            owner._patience = Math.Max(owner._patience, patience);
            if (!_opened) return;
            _before = before;
            _owner = this;
        }
        Task.Run(() =>
        {
            IntPtr appWindow = IntPtr.Zero;
            try
            {
                while (true)
                {
                    IntPtr w = WaitForTheApp();
                    if (w != IntPtr.Zero) appWindow = w;
                    // close only between clicks, never under one that is being delivered right now
                    TrayAutomation.Gate.Wait();
                    try
                    {
                        bool mine;
                        lock (Sync)
                        {
                            bool another = Environment.TickCount64 - _lastClick < 300 && Native.IsWindowVisible(_hwnd);
                            if (another) continue;      // a second click came in while we were about to close
                            mine = _owner == null || ReferenceEquals(_owner, this);
                            if (ReferenceEquals(_owner, this)) _owner = null;
                        }
                        if (mine) CloseNow();           // otherwise a later click opened it anew and closes it itself
                        break;
                    }
                    finally { TrayAutomation.Gate.Release(); }
                }
            }
            catch
            {
                lock (Sync) { if (ReferenceEquals(_owner, this)) _owner = null; }
                try { CloseNow(); } catch { }
            }
            BringForward(appWindow);
        });
    }

    /// <summary>
    /// Closing the flyout leaves the taskbar with the keyboard focus. If the click made the app open a window,
    /// that window belongs in front, as it would be after a click on the icon itself.
    /// </summary>
    private void BringForward(IntPtr appWindow)
    {
        if (appWindow == IntPtr.Zero || !Native.IsWindowVisible(appWindow)) return;
        IntPtr front = Native.GetForegroundWindow();
        if (front == appWindow) return;
        // only take over from the taskbar; if the user has gone on to another program meanwhile, leave them there
        Native.GetWindowThreadProcessId(front, out uint frontPid);
        Native.GetWindowThreadProcessId(_tray, out uint shellPid);
        if (front != IntPtr.Zero && frontPid != shellPid) return;
        bool ok = Native.SetForegroundWindow(appWindow);
        if (Log.On) Log.Write($"  the taskbar was left in front; brought the app's window forward: {(ok ? "done" : "Windows refused")}");
    }

    /// <summary>Waits until the flyout may close. Returns the window the app opened in answer to the click, if any.</summary>
    private IntPtr WaitForTheApp()
    {
        Thread.Sleep(120);
        var related = new Dictionary<uint, bool>();
        int known = 0;
        bool sawPopup = false;
        IntPtr appWindow = IntPtr.Zero;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 180000 && Native.IsWindowVisible(_hwnd))
        {
            string[] targets; long since; int patience;
            lock (Sync) { targets = _targets.ToArray(); since = Environment.TickCount64 - _lastClick; patience = _patience; }
            if (targets.Length != known) { related.Clear(); known = targets.Length; }

            var now = Look(_before, targets, related, out IntPtr window);
            if (window != IntPtr.Zero) appWindow = window;
            if (now == Reaction.Popup) sawPopup = true;
            else if (since > 400 && (sawPopup || now == Reaction.Window)) break;   // its menu is gone, or a window opened
            else if (since > patience) break;                                      // it showed nothing
            Thread.Sleep(100);
        }
        if (Log.On)
            Log.Write($"  closing the ^ flyout after {sw.ElapsedMilliseconds} ms (" +
                      (sawPopup ? "the app's pop-up is gone" : appWindow != IntPtr.Zero ? "the app opened a window" : "the app showed nothing") + ")");
        return appWindow;
    }

    /// <summary>
    /// What the clicked apps have put on screen since the click: a menu-like pop-up, a normal window, or nothing.
    /// <paramref name="window"/> is the front-most normal window among them.
    /// </summary>
    private static Reaction Look(HashSet<IntPtr> before, string[] targets, Dictionary<uint, bool> related, out IntPtr window)
    {
        window = IntPtr.Zero;
        bool popup = false;
        foreach (var (h, isPopup) in NewWindows(before, targets, related))
        {
            if (isPopup) popup = true;
            else if (window == IntPtr.Zero) window = h;
        }
        return popup ? Reaction.Popup : window != IntPtr.Zero ? Reaction.Window : Reaction.Nothing;
    }

    /// <summary>
    /// The windows the clicked apps have put on screen since <paramref name="before"/> was taken, front to back,
    /// each with whether it is a menu-like pop-up (a standard menu, or a window of theirs without a title bar).
    /// <paramref name="related"/> remembers which processes belong to the clicked apps between calls.
    /// </summary>
    internal static List<(IntPtr hwnd, bool popup)> NewWindows(HashSet<IntPtr> before, string[] targets, Dictionary<uint, bool> related)
    {
        var found = new List<(IntPtr, bool)>();
        foreach (IntPtr h in Native.VisibleTopLevelsInOrder())
        {
            if (before.Contains(h)) continue;
            if (!Native.GetWindowRect(h, out var r) || r.Width < 8 || r.Height < 8) continue;
            if (Native.ClassName(h) == "#32768") { found.Add((h, true)); continue; }   // a standard menu, whoever shows it
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (!related.TryGetValue(pid, out bool mine))
                related[pid] = mine = IsOneOf(Native.ProcessPath(pid), targets);
            if (!mine) continue;
            bool captioned = (Native.GetWindowLongPtr(h, Native.GWL_STYLE).ToInt64() & Native.WS_CAPTION) == Native.WS_CAPTION;
            found.Add((h, !captioned));                                                 // without a title bar: the app's own menu or panel
        }
        return found;
    }

    /// <summary>The clicked program itself, or a helper program from the same folder.</summary>
    private static bool IsOneOf(string? path, string[] targets)
    {
        if (string.IsNullOrEmpty(path)) return false;
        string? dir = Path.GetDirectoryName(path);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (string t in targets)
        {
            if (path.Equals(t, StringComparison.OrdinalIgnoreCase)) return true;
            string? tdir = Path.GetDirectoryName(t);
            if (dir != null && tdir != null && dir.Equals(tdir, StringComparison.OrdinalIgnoreCase)
                && !dir.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>No click was delivered (the icon was not in the flyout): close it right away.</summary>
    public void Dispose()
    {
        if (_finished) return;
        _finished = true;
        if (_opened) CloseNow();
    }
}

internal static class ExplorerControl
{
    /// <summary>Restart the shell so it re-reads which icons are hidden. Open File Explorer windows close.</summary>
    public static void Restart()
    {
        IntPtr tray = TrayAutomation.FindTray();
        Process? shell = null;
        if (tray != IntPtr.Zero)
        {
            Native.GetWindowThreadProcessId(tray, out uint pid);
            try { shell = Process.GetProcessById((int)pid); } catch { }
            // 0x5B4 is what "Exit Explorer" (Ctrl+Shift+right-click on the taskbar) posts: a clean shutdown
            Native.PostMessage(tray, 0x5B4, IntPtr.Zero, IntPtr.Zero);
        }
        if (shell != null)
        {
            try
            {
                if (!shell.WaitForExit(6000)) shell.Kill();
                shell.WaitForExit(3000);
            }
            catch { }
        }
        Thread.Sleep(400);
        // a clean exit is not auto-restarted by Windows; a kill is. Start it only if no shell came back.
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 1500 && TrayAutomation.FindTray() == IntPtr.Zero) Thread.Sleep(100);
        if (TrayAutomation.FindTray() == IntPtr.Zero)
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            try { Process.Start(new ProcessStartInfo(explorer) { UseShellExecute = true }); } catch { }
        }
    }
}
