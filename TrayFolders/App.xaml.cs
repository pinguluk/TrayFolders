using System.Windows;
using System.Windows.Threading;

namespace TrayFolders;

public partial class App : Application
{
    private const string MutexName = "TrayFolders.SingleInstance";
    private const string ShowEventName = "TrayFolders.ShowManager";
    private const string QuitEventName = "TrayFolders.Quit";
    private const string ExitEventName = "TrayFolders.Exit";
    /// <summary>How long --exit waits for the copy that runs to close.</summary>
    private const int ExitWaitMs = 10_000;
    private const int CmdFolder = 1, CmdApp = 2, CmdExit = 4;

    internal static AppConfig Config { get; private set; } = new();
    internal static App Instance => (App)Current;

    private Mutex? _mutex;
    private bool _ownsMutex;
    private TrayHost? _host;
    private FlyoutWindow? _flyout;
    private ManagerWindow? _manager;
    private DispatcherTimer? _hoverTimer, _leaveTimer;
    private Folder? _hoverFolder, _suppressFolder;
    private bool _menuOpen;
    private List<TrayRegEntry>? _entries;
    private long _entriesTick;
    private readonly HashSet<string> _liveTouched = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherTimer? _liveTimer;
    private bool _exiting;          // ExitApp has begun: the window it closes must not ask again
    private bool _sessionEnding;    // Windows is signing out or shutting down: OnSessionEnding decides what is put back
    private EventWaitHandle? _showSignal, _quitSignal, _exitSignal;   // what a second start rings (CreateSignals)
    private readonly ManualResetEvent _stopListening = new(false);    // this copy is leaving: the signals are for the next one

    /// <summary>
    /// The off-screen tests put their own action here, so that asking to exit never shuts their host down.
    /// </summary>
    internal static Action? ExitOverride = null;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        var args = StartArgs.Parse(e.Args);

        if (args.Exit)
        {
            // Only the copy that runs is asked to leave. This one reads no settings, hides nothing, puts no icon
            // in the tray and does not keep the single-instance mark. With --quiet nothing says anything: the
            // running copy is rung the way --restore rings it, and leaves without its message.
            var (code, said) = AskToExit(MutexName, args.Quiet ? QuitEventName : ExitEventName, QuitEventName, ExitWaitMs);
            if (!args.Quiet) MessageBox.Show(said, "Tray Folders");
            Shutdown(code);
            return;
        }

        // The settings are read only by the copy that owns the single-instance mark: reading them can merge the
        // backup in or move a damaged file aside, which must never happen under a copy that is running.
        _mutex = new Mutex(true, MutexName, out _ownsMutex);

        if (args.Restore)
        {
            // escape hatch: put every icon we hid back in the tray, without needing the UI
            if (!_ownsMutex)
            {
                Signal(QuitEventName, 3000);    // a copy that is still starting quits once its start-up is over
                try { _ownsMutex = _mutex.WaitOne(5000); } catch (AbandonedMutexException) { _ownsMutex = true; }
                if (!_ownsMutex)
                {
                    // That copy still runs, and saves its own settings over these when it leaves: its next start
                    // would hide again what is put back here. So nothing is changed, and the exit code says so.
                    if (!args.Quiet)
                        MessageBox.Show("Tray Folders is running and did not close when asked, so nothing was changed.\n\n" +
                                        "Exit Tray Folders and run --restore again. If it does not answer, stop it: in Task Manager, " +
                                        "on the Details tab, end TrayFolders.exe.",
                                        "Tray Folders");
                    Shutdown(1);
                    return;
                }
            }
            Config = AppConfig.Load();
            // a copy of the app that was killed in the middle of a click can have left Windows' menu of hidden
            // icons invisible: the normal start repairs that, and so does this
            try { TrayAutomation.ResetOverflowAlpha(); } catch { }
            Config.CleanExit = true;    // whatever the last run left behind is undone here
            string report = RestoreAll();
            if (!args.Quiet) MessageBox.Show(report, "Tray Folders");
            Shutdown(RestoreExitCode());
            return;
        }

        TrayRetried = e.Args.Contains("--tray-retry");
        if (TrayRetried && !_ownsMutex)
        {
            try { _ownsMutex = _mutex.WaitOne(ExitWaitMs); }
            catch (AbandonedMutexException) { _ownsMutex = true; }
        }
        if (!_ownsMutex)
        {
            // already running: just bring up its window (--show asks for nothing else). A copy that is still
            // starting opens it once it is up.
            if (!Signal(ShowEventName, 5000))
            {
                // let go of the single-instance mark first: while this message is open, a new start must not take
                // itself for a second copy because of it
                _mutex.Dispose();
                _mutex = null;
                MessageBox.Show("Tray Folders is already running, but it did not answer.\n\n" +
                                "Close this message and start Tray Folders again in a moment. If it still does not answer, " +
                                "stop it: in Task Manager, on the Details tab, end TrayFolders.exe. Then start Tray Folders again.",
                                "Tray Folders");
            }
            Shutdown();
            return;
        }

        Config = AppConfig.Load();
        // From here on a second start finds this copy's signals, before anything in Windows is changed. What it
        // asks for is done once the start-up is over (StartListening).
        CreateSignals();
        NoteLastExit();
        TrayAutomation.ResetOverflowAlpha();
        ApplyHiding();
        // the user wants Windows' ^ arrow off while the app runs; the last exit switched it on again
        if (Config.HideChevron && !TrayChevron.IsHidden) TrayChevron.Set(true, "the app started");
        Themes.Apply(Config);
        Ui.Apply(Config.Language);
        // Windows switched between light and dark, or got a new accent colour: follow, the folder icons too
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, ev) =>
        {
            if (ev.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color or
                               Microsoft.Win32.UserPreferenceCategory.VisualStyle)
                Dispatcher.BeginInvoke(WindowsLookChanged);
        };

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1, Config.HoverDelayMs)) };
        _hoverTimer.Tick += (_, _) => HoverElapsed();
        _leaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _leaveTimer.Tick += (_, _) => CheckLeftIcon();

        Attach(new TrayHost());
        SyncTray();
        // with live icons on (and a folder in the tray to show them), the window that hears the icons' new
        // pictures stands from now on
        LiveIcons.Changed += paths => Dispatcher.BeginInvoke(() => LiveChanged(paths));
        LiveIcons.Set(Config.WantsLiveIcons);
        StartListening();
        LearnChannels();
        if (args.Background)
        {
            // started with Windows: other apps are still putting their icons up, so ask the late ones once more
            var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            later.Tick += (_, _) => { later.Stop(); LearnChannels(againAfterMs: 30_000); };
            later.Start();
        }

        if (OpensWindow(args, Config)) ShowManager();
        BackgroundOptionsChanged();
    }

    /// <summary>
    /// A copy that starts opens its window, unless it was started with Windows (--background) and has something
    /// to do in the tray: a folder icon to show, or a hidden folder whose icons it keeps out of the tray. Folders
    /// that only show their single icon itself leave it nothing to do, as no folder at all does. --show opens it
    /// all the same.
    /// </summary>
    internal static bool OpensWindow(StartArgs args, AppConfig cfg) => args.Show || !args.Background || !cfg.HasTrayWork;

    /// <summary>
    /// --exit: ring the copy that runs to leave the normal way, and wait up to <paramref name="waitMs"/> for it to
    /// let go of the single-instance mark <paramref name="mark"/>. A copy that does not listen to
    /// <paramref name="ring"/> (an older version knows only "quit") is rung with <paramref name="fallback"/>.
    /// The mark is let go of again at once: the copy that asks leaves as well. Returns the exit code, 0 when that
    /// copy closed or none was running and 1 when it did not close in time, and what to tell the user.
    /// <paramref name="startMs"/>: how long a copy that is still starting may take to make its signals.
    /// </summary>
    internal static (int Code, string Said) AskToExit(string mark, string ring, string fallback, int waitMs, int startMs = 3000)
    {
        using var mutex = new Mutex(false, mark);
        bool gone;
        try { gone = mutex.WaitOne(0); } catch (AbandonedMutexException) { gone = true; }   // a copy that was killed
        if (gone)
        {
            mutex.ReleaseMutex();
            return (0, "Tray Folders is not running.");
        }
        long until = Environment.TickCount64 + waitMs;
        if (!Signal(ring, startMs) && ring != fallback) Signal(fallback);
        try { gone = mutex.WaitOne((int)Math.Max(0, until - Environment.TickCount64)); } catch (AbandonedMutexException) { gone = true; }
        if (!gone)
            return (1, "Tray Folders is running and did not close when asked.\n\n" +
                       "If it does not answer, stop it: in Task Manager, on the Details tab, end TrayFolders.exe.");
        mutex.ReleaseMutex();
        return (0, "Tray Folders has closed.");
    }

    /// <summary>
    /// "Load settings from a file…": these settings take the place of the ones in use. The window then saves and
    /// applies them as any change made there (they carry this copy's list of the icons it hid, so it puts
    /// back exactly what it hid and no longer groups).
    /// </summary>
    internal static void UseConfig(AppConfig cfg) => Config = cfg;

    /// <summary>
    /// Windows is shutting down or the user signs out. If the app starts with Windows it will be back before
    /// anyone looks at the tray, so the icons stay as they are; otherwise they would stay hidden with no app
    /// running to show them.
    /// </summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        _sessionEnding = true;
        if (_ownsMutex && Config.RestoreOnExit && !Autostart.IsEnabled) RestoreIcons("Windows is closing and the app does not start with it");
        if (_ownsMutex && Config.HideChevron && !Autostart.IsEnabled)
        {
            OverflowSession.ArrowDecided();
            TrayChevron.Set(false, "Windows is closing and the app does not start with it");
        }
        if (_ownsMutex && _host != null) MarkCleanExit();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        if (_ownsMutex) { try { _mutex?.ReleaseMutex(); } catch { } }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(AppConfig.Dir);
            File.AppendAllText(Path.Combine(AppConfig.Dir, "error.log"), $"{DateTime.Now:s}  {ex}\n\n");
        }
        catch { }
    }

    /// <summary>
    /// Ring the copy that is running: "show your window" or "quit". A copy that is still starting may not have
    /// made its signals yet, so for up to <paramref name="waitMs"/> this tries again every 100 ms. False if no
    /// copy could be reached.
    /// </summary>
    private static bool Signal(string name, int waitMs = 0)
    {
        long until = Environment.TickCount64 + waitMs;
        while (true)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(name);
                ev.Set();
                return true;
            }
            catch (WaitHandleCannotBeOpenedException) when (Environment.TickCount64 < until)
            {
                Thread.Sleep(100);
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// The signals a second start rings, made right after the single-instance check. A signal rung before
    /// <see cref="StartListening"/> is kept until then, so it is not lost while the app starts.
    /// </summary>
    private void CreateSignals()
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
    }

    /// <summary>Answer the signals from now on: the window comes up, or the app exits. Not once it is leaving.</summary>
    private void StartListening()
    {
        var show = _showSignal!;
        var quit = _quitSignal!;
        var exit = _exitSignal!;
        var stop = _stopListening;
        new Thread(() =>
        {
            while (true)
            {
                int which = WaitHandle.WaitAny(new WaitHandle[] { show, quit, exit, stop });
                if (which == 0) Dispatcher.BeginInvoke(() => ShowManager());
                // "quit" (--restore, --exit --quiet): the app leaves without a message; --restore says itself what
                // could not be put back. "exit" (--exit): it leaves as its Exit button makes it leave.
                else if (which is 1 or 2) { Dispatcher.BeginInvoke(() => ExitApp(tell: which == 2)); return; }
                // this copy is leaving: a start from now on rings the copy that comes next, not this one
                else return;
            }
        }) { IsBackground = true, Name = "signals" }.Start();
    }

    /// <summary>
    /// The app's window. With a folder ("Folder settings" in its menu): the folders page, that folder's card
    /// marked. With <paramref name="settings"/> ("App settings"): the settings page.
    /// </summary>
    internal void ShowManager(Folder? select = null, bool settings = false)
    {
        if (_exiting) return;   // the app is leaving, its last message may still be up
        if (_manager == null)
        {
            _manager = new ManagerWindow();
            _manager.Closed += (_, _) => ManagerClosed();
            _manager.Select(select, settings);
            _manager.Show();
        }
        else
        {
            if (_manager.WindowState == WindowState.Minimized) _manager.WindowState = WindowState.Normal;
            _manager.Select(select, settings);
        }
        _manager.Activate();
    }

    /// <summary>
    /// The window was closed. With no folder nothing of the app is in the tray, so it would run on unseen:
    /// it exits instead. Not while it is exiting already, nor while Windows ends the session.
    /// </summary>
    internal void ManagerClosed()
    {
        _manager = null;
        if (!_exiting && !_sessionEnding && ExitsWhenWindowCloses(Config)) RequestExit();
    }

    /// <summary>
    /// Closing the window ends the app only when it has nothing to do in the tray: no folder at all, or only
    /// folders that show their single icon itself. Folders that are merely hidden keep it running: an exit would
    /// put their icons back in the tray, the opposite of what hiding asks for.
    /// </summary>
    internal static bool ExitsWhenWindowCloses(AppConfig cfg) => !cfg.HasTrayWork;

    /// <summary>Exit Tray Folders from the window: the same as the entry in a folder icon's menu.</summary>
    internal void RequestExit()
    {
        if (ExitOverride != null)
        {
            ExitOverride();
            return;
        }
        ExitApp(tell: true);
    }

    private long _lookTick;

    private void WindowsLookChanged()
    {
        // Windows reports one change several times over
        long now = Environment.TickCount64;
        if (now - _lookTick < 300) return;
        _lookTick = now;
        Themes.Apply(Config);
        SyncTray();
        _manager?.LookChanged();
    }

    /// <summary>The icons of a folder were put in another order in the pop-up: keep that, and show it everywhere.</summary>
    internal void FolderOrderChanged()
    {
        ConfigChanged();
        _manager?.Reload();
    }

    /// <summary>
    /// Leave the app: the icons go back in the tray (unless the user unticked that) and Windows' ^ arrow is
    /// switched on if the app had it off. What Windows refused is said in a message before the app goes:
    /// with no app running nothing tries again, and the next start says nothing about an exit that went the
    /// normal way. Not when --restore asked (<paramref name="tell"/> false): it says that itself; nor for
    /// --exit --quiet. While that message is read, the folder icons are out of the tray already and the
    /// single-instance mark is let go of: a start then is a new copy, and --exit, which waits for this copy to
    /// let go of the mark, can end.
    /// </summary>
    private void ExitApp(bool tell)
    {
        if (_exiting) return;
        _exiting = true;
        _scan?.Stop();
        _updates?.Stop();
        _stopListening.Set();
        _hoverTimer?.Stop();
        _leaveTimer?.Stop();
        _flyout?.Close();
        _manager?.Close();
        if (Config.RestoreOnExit) RestoreIcons("the app is leaving");
        // without the app there are no folders: whatever stays hidden has to be reachable behind Windows' ^ arrow
        if (Config.HideChevron)
        {
            OverflowSession.ArrowDecided();
            TrayChevron.Set(false, "the app is leaving");
        }
        MarkCleanExit();
        if (tell && LeftBehind() is { } left)
        {
            // all this copy had to do is done
            _host?.Dispose();
            _host = null;
            LetGoOfMark();
            MessageBox.Show(left, "Tray Folders");
        }
        Shutdown();
    }

    /// <summary>The single-instance mark is let go of before the app has gone (see <see cref="ExitApp"/>).</summary>
    private void LetGoOfMark()
    {
        if (!_ownsMutex) return;
        _ownsMutex = false;
        try { _mutex?.ReleaseMutex(); } catch { }
    }

    /// <summary>
    /// What an exit could not put back, in words for the message before the app goes; null when it undid all
    /// it was to undo. With "Put the icons back" unticked the icons stay hidden on purpose.
    /// </summary>
    internal static string? LeftBehind()
    {
        var left = new List<string>();
        if (Config.RestoreOnExit && Config.HiddenKeys.Count > 0) left.Add(TrayProblem ?? "Some icons could not be put back in the tray.");
        if (Config.HideChevron && TrayChevron.Problem is { } arrow) left.Add(arrow);
        return left.Count == 0 ? null
             : "Tray Folders is closing, but not everything is back. " + string.Join(" ", left) + "\n\n" + RefusedAdvice;
    }

    /// <summary>Said after what Windows refused: where to read about it, and the way back by hand.</summary>
    private const string RefusedAdvice =
        "Security software can block these changes: see “Antivirus” on the project's Troubleshooting page. " +
        "You can also switch them on yourself in Windows: Settings → Personalization → Taskbar → Other system tray icons.";

    /// <summary>
    /// What the app found at its start that the user should hear once: the last run did not end the normal
    /// way and left the tray changed. Null when there is nothing to say. The manager window shows it until
    /// the user puts it away.
    /// </summary>
    internal static string? StartNotice { get; set; }

    /// <summary>
    /// The settings carry a mark (<see cref="AppConfig.CleanExit"/>) that is off while the app runs and on once
    /// it left the normal way. Off at the start: the last run was ended some other way (killed, a crash, the
    /// power went), so nothing put its icons back, and Windows' ^ arrow stayed off if the app had it off. That
    /// goes to the log, and to the window if anything was left that way. Then the mark is set for this run.
    /// </summary>
    internal static void NoteLastExit()
    {
        var cfg = Config;
        if (!cfg.CleanExit)
        {
            int icons = cfg.HiddenKeys.Count;
            bool arrow = cfg.HideChevron && TrayChevron.IsHidden;
            string? left = icons > 0 && arrow ? "the grouped icons stayed hidden and Windows' ^ arrow stayed off"
                         : icons > 0 ? "the grouped icons stayed hidden"
                         : arrow ? "Windows' ^ arrow stayed off"
                         : null;
            if (left != null)
                StartNotice = $"Last time Tray Folders did not close properly, so {left}. It runs again now and your folders work as before. " +
                              "To put everything back in the tray instead, press “Put all icons back now” on the Settings page.";
            if (TrayFolders.Log.On)
                TrayFolders.Log.Write($"start: the last run did not end the normal way; it left {icons} icon(s) hidden" +
                                      (arrow ? " and Windows' ^ arrow off" : ""));
        }
        cfg.CleanExit = false;
        cfg.Save();
    }

    /// <summary>The app leaves the normal way: the mark for that goes into the settings (see <see cref="NoteLastExit"/>).</summary>
    internal static void MarkCleanExit()
    {
        Config.CleanExit = true;
        Config.Save();
    }

    /// <summary>
    /// Give back what the app took: every icon it switched to "hidden" is switched to "show in the tray" again.
    /// Windows keeps its own list of where each tray icon sits, and hiding does not change that list, so the
    /// icons return to the places they had. Icons that were in the ^ flyout before the app ran stay there.
    /// The folders themselves are kept, and the next start hides the same icons again.
    /// </summary>
    private static void RestoreIcons(string why)
    {
        var cfg = Config;
        if (cfg.HiddenKeys.Count == 0) return;
        var pass = new Pass();
        foreach (string key in cfg.HiddenKeys.ToList())
        {
            // what Windows refused to put back stays on the list, so the next exit tries it again
            if (pass.PutBack(key)) cfg.HiddenKeys.Remove(key);
        }
        cfg.Save();
        string? refused = pass.Done(someHidden: false);
        if (TrayFolders.Log.On)
            TrayFolders.Log.Write($"exit: {pass.Back} icon(s) set to show in the tray again ({why})" +
                                  (refused != null ? "; " + refused : ""));
    }

    /// <summary>
    /// --restore, and “Put all icons back now” on the Settings page: every icon the app hid is set to show in
    /// the tray again, "Hide grouped icons" is switched off so that they stay, and Windows' ^ arrow is switched
    /// on if the app had it off. Returns what to tell the user: that it is done, or what Windows refused, and
    /// that the settings could not be saved if so. What was refused stays remembered, so a later exit or
    /// --restore tries it again.
    /// </summary>
    internal static string RestoreAll(string why = "--restore")
    {
        Config.HideGrouped = false;
        ApplyHiding();
        bool arrow = Config.HideChevron;
        // if Windows refuses, the setting stays: the arrow is still off because of the app
        if (arrow && (TrayChevron.Set(false, why) || !TrayChevron.IsHidden)) Config.HideChevron = false;
        Config.Save();

        string? icons = TrayProblem, arrowProblem = arrow ? TrayChevron.Problem : null;
        var said = new List<string> { icons ?? "All grouped icons are set to show in the tray again." };
        if (arrow) said.Add(arrowProblem ?? "Windows' ^ arrow is switched on again.");
        return string.Join(" ", said) + "\n\n" +
               (icons == null && arrowProblem == null
                   ? "They normally reappear within a few seconds. If one does not, sign out and in again."
                   : RefusedAdvice) +
               // "Hide grouped icons" off is what keeps them in the tray: a file that still has it on hides them again
               (AppConfig.SaveError is { } notSaved
                   ? "\n\nThe settings could not be saved, so the next start of Tray Folders hides the icons again: " + notSaved
                   : "");
    }

    /// <summary>
    /// The exit code of --restore, for a script that runs it: 0 when everything is back, 1 when Windows refused
    /// something (an icon is still hidden, or the ^ arrow is still off) or the settings could not be saved (the
    /// next start would hide the icons again). The message says what. A copy of the app that is running and
    /// does not close also ends --restore with 1 (OnStartup).
    /// </summary>
    internal static int RestoreExitCode() =>
        Config.HiddenKeys.Count > 0 || TrayProblem != null || TrayChevron.Problem != null || AppConfig.SaveError != null ? 1 : 0;

    /// <summary>
    /// What Windows refused in the last pass over the tray icons, in plain words for the window; null when
    /// every change got through. What was refused is tried again in the next pass (the start is one, and so
    /// is every change made in the window), so this clears by itself. Icons the pass left showing because
    /// the list of what the app hid could not be saved first are said here too.
    /// </summary>
    internal static string? TrayProblem { get; private set; }

    /// <summary>
    /// One pass over the tray icons: the changes it made and the ones Windows refused, with the first error.
    /// A record that is gone meanwhile (its program was removed) counts as neither.
    /// </summary>
    private sealed class Pass
    {
        public int Hidden { get; private set; }
        public int Back { get; private set; }
        private int _notHidden, _notBack;
        private string? _error, _reason;

        /// <summary>Switch one icon to hidden. True if it is hidden now.</summary>
        public bool Hide(string key)
        {
            if (TrayRegistry.SetPromoted(key, false))
            {
                Hidden++;
                return true;
            }
            if (TrayRegistry.Exists(key)) Refused(ref _notHidden);
            return false;
        }

        /// <summary>
        /// Switch one icon to "show in the tray" again. False if Windows refused: the icon is still hidden
        /// then, and has to stay on the list of what the app hid. A record that is gone has nothing left to
        /// put back.
        /// </summary>
        public bool PutBack(string key)
        {
            if (TrayRegistry.SetPromoted(key, true))
            {
                Back++;
                return true;
            }
            if (!TrayRegistry.Exists(key)) return true;
            Refused(ref _notBack);
            return false;
        }

        private void Refused(ref int count)
        {
            count++;
            _error ??= TrayRegistry.LastError;
            _reason ??= TrayRegistry.LastReason;
        }

        /// <summary>
        /// The pass is over: keep what Windows refused in words for the window (<see cref="TrayProblem"/>), or
        /// forget the last problem when every change got through. Returns the same for the log, with the
        /// first error (one line per pass, not one per icon), or null when nothing was refused.
        /// <paramref name="someHidden"/>: at least one grouped icon is hidden all the same.
        /// </summary>
        public string? Done(bool someHidden)
        {
            int refused = _notHidden + _notBack, tried = Hidden + Back + refused;
            if (refused == 0)
            {
                TrayProblem = null;
                return null;
            }
            var effects = new List<string>();
            if (_notHidden > 0) effects.Add(someHidden ? "some grouped icons are not hidden" : "grouped icons are not hidden");
            if (_notBack > 0) effects.Add(Back > 0 ? "some icons could not be put back in the tray" : "icons could not be put back in the tray");
            TrayProblem = $"Windows refused {refused} of {tried} {(tried == 1 ? "change" : "changes")} to the tray icons " +
                          $"({_reason ?? "no reason given"}), so {string.Join(" and ", effects)}.";
            return $"Windows refused {refused} of {tried} change(s) to the tray icons; first error: {_error ?? "none given"}";
        }
    }

    private List<TrayRegEntry> Entries(bool fresh = false)
    {
        long now = Environment.TickCount64;
        if (fresh || _entries == null || now - _entriesTick > 5000)
        {
            _entries = TrayRegistry.ReadAll();
            _entriesTick = now;
            // An app can update while we run. A forced read is already part of drawing the tray.
            if (!fresh && !_exiting && TrayRegistry.Relink(Config, _entries)) ConfigChanged();
        }
        return _entries;
    }

    /// <summary>Folders or options changed: persist, update Explorer's hidden flags, redraw the tray icons.</summary>
    /// <summary>Learn how the grouped icons want to be called, so clicks can go to their apps directly.</summary>
    private static void LearnChannels(IEnumerable<FolderItem>? items = null, long againAfterMs = long.MaxValue) =>
        TrayChannels.LearnAsync(items ?? Config.AllItems, againAfterMs);

    internal void ConfigChanged()
    {
        Config.SettleSingleIcons();   // a folder that got a second icon is an ordinary folder from now on
        Config.Save();
        ApplyHiding();
        Themes.Apply(Config);
        bool wasLive = LiveIcons.On;
        LiveIcons.Set(Config.WantsLiveIcons);
        // just switched on, or the first icon went into a folder in the tray: the grouped icons' apps register them
        // again, so their pictures are known as they are now
        if (!wasLive && LiveIcons.On) TrayChannels.AskForPicturesAsync(Config.AllItems);
        if (_hoverTimer != null) _hoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, Config.HoverDelayMs));
        SyncTray();
        LearnChannels();
        if (_flyout is { IsVisible: true } &&
            (_flyout.Folder == null || !Config.Folders.Contains(_flyout.Folder) || !_flyout.Folder.HasTrayIcon))
            _flyout.CloseFlyout();
    }

    /// <summary>
    /// "Hidden" means Explorer's own per-icon switch (Settings → Taskbar → Other system tray icons → Off):
    /// the icon lives in the ^ overflow instead of the tray. We flip it for grouped icons and remember which
    /// ones we flipped so they can be flipped back. Explorer applies the switch when it (or the icon's app) starts.
    /// Windows can refuse a flip (security software can block the write): <see cref="TrayProblem"/> then says so.
    /// An icon of security software is never hidden, in a folder or not
    /// (<see cref="Categorizer.IsSecuritySoftware(FolderItem)"/>); one that an earlier version hid is put back.
    /// Neither is the icon of a folder that shows its single icon itself (<see cref="Folder.ShowsItsIcon"/>).
    /// </summary>
    internal static void ApplyHiding()
    {
        var cfg = Config;
        var all = TrayRegistry.ReadAll();
        if (TrayRegistry.Relink(cfg, all)) cfg.Save();
        var want = new HashSet<string>();
        if (cfg.HideGrouped)
            foreach (var item in cfg.GroupedItems)
            {
                if (Categorizer.IsSecuritySoftware(item)) continue;
                foreach (var e in TrayRegistry.Siblings(all, item))
                    if (!Categorizer.IsSecuritySoftware(e)) want.Add(e.Key);
            }

        // Record before acting. The icons about to be hidden go on the list of what the app hid, and the list
        // goes into the settings file, before the first switch is flipped: a copy of the app that is killed
        // half-way through has then lost track of nothing. What Windows refuses to hide comes off the list
        // again. If the list cannot be saved, the new icons are left showing: nothing is hidden without a
        // record of it.
        var toHide = all.Where(e => want.Contains(e.Key) && e.IsPromoted == true).Select(e => e.Key).ToList();
        var added = toHide.Where(k => !cfg.HiddenKeys.Contains(k)).ToList();
        int unrecorded = 0;
        if (added.Count > 0)
        {
            cfg.HiddenKeys.AddRange(added);
            cfg.Save();
            if (AppConfig.SaveError != null)
            {
                cfg.HiddenKeys.RemoveAll(added.Contains);
                toHide.RemoveAll(added.Contains);
                unrecorded = added.Count;
                added.Clear();
            }
        }

        bool changed = false;
        var pass = new Pass();
        foreach (string key in toHide)
        {
            if (pass.Hide(key) || !added.Contains(key)) continue;
            cfg.HiddenKeys.Remove(key);   // still showing: not one of the icons the app hid
            changed = true;
        }
        foreach (string key in cfg.HiddenKeys.ToList())
        {
            if (want.Contains(key)) continue;
            // what Windows refused to put back is still hidden: it stays on the list, and the next pass tries again
            if (!pass.PutBack(key)) continue;
            cfg.HiddenKeys.Remove(key);
            changed = true;
        }
        if (changed) cfg.Save();
        string? refused = pass.Done(someHidden: pass.Hidden > 0 || all.Any(e => want.Contains(e.Key) && e.IsPromoted != true));
        if (unrecorded > 0)
        {
            string held = $"{unrecorded} grouped {(unrecorded == 1 ? "icon was" : "icons were")} not hidden, " +
                          "because the list of hidden icons could not be saved first.";
            TrayProblem = TrayProblem == null ? held : TrayProblem + " " + held;
        }
        if (TrayFolders.Log.On && (pass.Hidden > 0 || pass.Back > 0 || refused != null || unrecorded > 0))
            TrayFolders.Log.Write($"tray icons: {pass.Hidden} hidden, {pass.Back} set to show in the tray again" +
                                  (refused != null ? "; " + refused : "") +
                                  (unrecorded > 0 ? $"; {unrecorded} left showing, because the list of hidden icons could not be saved: {AppConfig.SaveError}" : ""));
    }

    /// <summary>The folder icons' host and what the app does with what it reports. (The off-screen tests attach their own.)</summary>
    internal void Attach(TrayHost host)
    {
        _host = host;
        _host.Event += OnTrayEvent;
        _host.TaskbarRecreated += () =>
        {
            _entries = null;
            _flyout?.CloseFlyout();
            _manager?.Reload();
        };
        // Explorer restarted, or the display, its scale or the icon size changed: drawn again at the size wanted now
        _host.RedrawNeeded += SyncTray;
    }

    internal void SyncTray()
    {
        if (_host == null) return;
        var entries = Entries(fresh: true);
        int size = TrayHost.IconSize();
        bool light = Gfx.TaskbarIsLight();
        _host.StandardTooltip = !Config.OpenOnHover;
        // a folder the user hid gets no icon, and what is in it stays grouped; one that shows its single icon
        // itself gets none either, and that icon is in the tray as it is
        _host.Sync(Config.FoldersInTray,
            f => Gfx.FolderIcon(f, f.Items.Select(i => Gfx.PictureFor(i, entries)).ToList(), size, light));
    }

    /// <summary>
    /// Apps gave their icons new pictures (<see cref="LiveIcons"/>): the folders they are in are drawn again, at
    /// most twice a second, since some apps animate their icons.
    /// </summary>
    private void LiveChanged(IReadOnlyCollection<string> paths)
    {
        _liveTouched.UnionWith(paths);
        if (_liveTimer == null)
        {
            _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _liveTimer.Tick += (_, _) => { _liveTimer.Stop(); RedrawLive(); };
        }
        if (!_liveTimer.IsEnabled) _liveTimer.Start();
    }

    private void RedrawLive()
    {
        var paths = new HashSet<string>(_liveTouched, StringComparer.OrdinalIgnoreCase);
        _liveTouched.Clear();
        bool Has(Folder f) => f.Items.Any(i => paths.Contains(i.ExePath));
        var entries = Entries();
        var folders = Config.FoldersInTray.Where(Has).ToList();
        if (_host != null && folders.Count > 0)
        {
            int size = TrayHost.IconSize();
            bool light = Gfx.TaskbarIsLight();
            _host.RedrawFolders(folders, f => Gfx.FolderIcon(f, f.Items.Select(i => Gfx.PictureFor(i, entries)).ToList(), size, light));
        }
        if (_flyout is { IsVisible: true, Folder: { } open } && Has(open)) _flyout.RefreshPictures(entries);
    }

    private bool PointerOnIcon(Folder f)
    {
        if (_host == null || !_host.TryGetRect(f, out var r)) return true;   // unknown: assume yes
        var p = Native.CursorPos();
        return r.Inflate(2).Contains(p.X, p.Y);
    }

    private void OnTrayEvent(Folder folder, TrayEvent ev)
    {
        switch (ev)
        {
            case TrayEvent.Hover:
                if (!Config.OpenOnHover || _menuOpen || ReferenceEquals(_suppressFolder, folder)) return;
                if (_flyout is { IsVisible: true } && ReferenceEquals(_flyout.Folder, folder)) return;
                if (ReferenceEquals(_hoverFolder, folder) && _hoverTimer!.IsEnabled) return;
                _hoverFolder = folder;
                _hoverTimer!.Stop();
                _hoverTimer.Start();
                break;

            case TrayEvent.Click:
                _hoverTimer!.Stop();
                if (_flyout is { IsVisible: true } && ReferenceEquals(_flyout.Folder, folder))
                {
                    if (_flyout.Pinned)
                    {
                        _flyout.CloseFlyout();
                        Suppress(folder);       // don't let the hover reopen it under the pointer
                    }
                    else _flyout.Pinned = true; // opened by hover, the click keeps it open
                }
                else ShowFlyout(folder, pinned: true);
                break;

            case TrayEvent.ContextMenu:
                _hoverTimer!.Stop();
                _flyout?.CloseFlyout();
                ShowContextMenu(folder);
                break;
        }
    }

    private void Suppress(Folder folder)
    {
        _suppressFolder = folder;
        _leaveTimer!.Start();
    }

    private void CheckLeftIcon()
    {
        if (_suppressFolder != null && PointerOnIcon(_suppressFolder) && !_menuOpen) return;
        _suppressFolder = null;
        _leaveTimer!.Stop();
    }

    private void HoverElapsed()
    {
        _hoverTimer!.Stop();
        var folder = _hoverFolder;
        _hoverFolder = null;
        if (folder == null || _menuOpen || !Config.Folders.Contains(folder)) return;
        if (!PointerOnIcon(folder)) return;                 // the pointer only passed over
        ShowFlyout(folder, pinned: false);
    }

    private void ShowFlyout(Folder folder, bool pinned)
    {
        if (_host == null) return;
        Native.RECT? rect = _host.TryGetRect(folder, out var r) ? r : null;
        if (_flyout == null)
        {
            _flyout = new FlyoutWindow();
            _flyout.Reordered += _ => FolderOrderChanged();
        }
        _flyout.ShowFor(folder, rect, pinned, Entries());
        // an app that started after us has not been asked yet; one that stayed silent is asked again now and then
        LearnChannels(folder.Items, againAfterMs: 10 * 60_000);
    }

    private void ShowContextMenu(Folder folder)
    {
        if (_host == null || _menuOpen) return;
        _menuOpen = true;
        int cmd;
        try
        {
            cmd = _host.ShowMenu(new (int, string, bool)[]
            {
                (CmdFolder, Ui.Text("Folder settings…"), false),
                (CmdApp, Ui.Text("App settings…"), false),
                (0, "", false),
                (CmdExit, Ui.Text("Exit Tray Folders"), false),
            });
        }
        finally { _menuOpen = false; }
        if (TrayFolders.Log.On)
            TrayFolders.Log.Write($"folder menu of '{folder.Name}': " +
                                  (cmd == CmdFolder ? "Folder settings" : cmd == CmdApp ? "App settings" :
                                   cmd == CmdExit ? "Exit" : "closed without a choice"));

        switch (cmd)
        {
            case CmdFolder:
                ShowManager(Config.Folders.Contains(folder) ? folder : null);
                break;
            case CmdApp:
                ShowManager(settings: true);
                break;
            case CmdExit:
                ExitApp(tell: true);
                break;
        }
    }
}

/// <summary>
/// What the command line asks for (see "Command line" in docs/guide.md). Upper and lower case do not matter, and
/// an argument the app does not know is left alone. Of --restore, --exit and --show the first in this order
/// counts: --restore closes the app too.
/// </summary>
internal sealed record StartArgs(bool Restore, bool Exit, bool Show, bool Background, bool Quiet)
{
    internal static StartArgs Parse(IEnumerable<string> args)
    {
        var given = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
        bool restore = given.Contains("--restore"), exit = !restore && given.Contains("--exit");
        return new StartArgs(restore, exit, !restore && !exit && given.Contains("--show"),
                             given.Contains("--background"), given.Contains("--quiet"));
    }
}
