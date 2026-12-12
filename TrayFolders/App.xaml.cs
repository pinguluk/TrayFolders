using System.Windows;
using System.Windows.Threading;

namespace TrayFolders;

public partial class App : Application
{
    private const string MutexName = "TrayFolders.SingleInstance";
    private const string ShowEventName = "TrayFolders.ShowManager";
    private const string QuitEventName = "TrayFolders.Quit";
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

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        bool Has(string flag) => e.Args.Contains(flag, StringComparer.OrdinalIgnoreCase);

        Config = AppConfig.Load();
        _mutex = new Mutex(true, MutexName, out _ownsMutex);

        if (Has("--restore"))
        {
            // escape hatch: put every icon we hid back in the tray, without needing the UI
            if (!_ownsMutex)
            {
                Signal(QuitEventName);
                try { _ownsMutex = _mutex.WaitOne(5000); } catch (AbandonedMutexException) { _ownsMutex = true; }
                Config = AppConfig.Load();
            }
            Config.HideGrouped = false;
            ApplyHiding();
            bool arrow = Config.HideChevron;
            if (arrow)
            {
                TrayChevron.Set(false, "--restore");
                Config.HideChevron = false;
            }
            Config.Save();
            if (!Has("--quiet"))
                MessageBox.Show("All grouped icons are set to show in the tray again." +
                                (arrow ? " Windows' ^ arrow is switched on again." : "") + "\n\n" +
                                "They normally reappear within a few seconds. If one does not, sign out and in again.", "Tray Folders");
            Shutdown();
            return;
        }

        if (!_ownsMutex)
        {
            Signal(ShowEventName);      // already running: just bring up its window
            Shutdown();
            return;
        }

        TrayAutomation.ResetOverflowAlpha();
        ApplyHiding();
        // the user wants Windows' ^ arrow off while the app runs; the last exit switched it on again
        if (Config.HideChevron && !TrayChevron.IsHidden) TrayChevron.Set(true, "the app started");
        Themes.Apply(Config);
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

        _host = new TrayHost();
        _host.Event += OnTrayEvent;
        _host.TaskbarRecreated += () =>
        {
            _entries = null;
            _flyout?.CloseFlyout();
            _manager?.Reload();
        };
        SyncTray();
        ListenForSignals();
        LearnChannels();
        if (Has("--background"))
        {
            // started with Windows: other apps are still putting their icons up, so ask the late ones once more
            var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            later.Tick += (_, _) => { later.Stop(); LearnChannels(againAfterMs: 30_000); };
            later.Start();
        }

        if (!Has("--background") || Config.Folders.Count == 0) ShowManager();
    }

    /// <summary>
    /// Windows is shutting down or the user signs out. If the app starts with Windows it will be back before
    /// anyone looks at the tray, so the icons stay as they are; otherwise they would stay hidden with no app
    /// running to show them.
    /// </summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (_ownsMutex && Config.RestoreOnExit && !Autostart.IsEnabled) RestoreIcons("Windows is closing and the app does not start with it");
        if (_ownsMutex && Config.HideChevron && !Autostart.IsEnabled)
        {
            OverflowSession.ArrowDecided();
            TrayChevron.Set(false, "Windows is closing and the app does not start with it");
        }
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

    private static void Signal(string name)
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(name);
            ev.Set();
        }
        catch { }
    }

    private void ListenForSignals()
    {
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        new Thread(() =>
        {
            while (true)
            {
                int which = WaitHandle.WaitAny(new WaitHandle[] { show, quit });
                if (which == 0) Dispatcher.BeginInvoke(() => ShowManager());
                else { Dispatcher.BeginInvoke(ExitApp); return; }
            }
        }) { IsBackground = true, Name = "signals" }.Start();
    }

    /// <summary>
    /// The app's window. With a folder ("Folder settings" in its menu): the folders page, that folder's card
    /// marked. With <paramref name="settings"/> ("App settings"): the settings page.
    /// </summary>
    internal void ShowManager(Folder? select = null, bool settings = false)
    {
        if (_manager == null)
        {
            _manager = new ManagerWindow();
            _manager.Closed += (_, _) => _manager = null;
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

    private void ExitApp()
    {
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
        Shutdown();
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
        int back = 0;
        foreach (string key in cfg.HiddenKeys.ToList())
        {
            // a record that is gone (the program was removed) has nothing left to restore
            if (!TrayRegistry.SetPromoted(key, true) && TrayRegistry.Exists(key)) continue;
            cfg.HiddenKeys.Remove(key);
            back++;
        }
        cfg.Save();
        if (TrayFolders.Log.On)
            TrayFolders.Log.Write($"exit: {back} icon(s) set to show in the tray again ({why})" +
                                  (cfg.HiddenKeys.Count > 0 ? $"; {cfg.HiddenKeys.Count} could not be changed" : ""));
    }

    private List<TrayRegEntry> Entries(bool fresh = false)
    {
        long now = Environment.TickCount64;
        if (fresh || _entries == null || now - _entriesTick > 5000)
        {
            _entries = TrayRegistry.ReadAll();
            _entriesTick = now;
        }
        return _entries;
    }

    /// <summary>Folders or options changed: persist, update Explorer's hidden flags, redraw the tray icons.</summary>
    /// <summary>Learn how the grouped icons want to be called, so clicks can go to their apps directly.</summary>
    private static void LearnChannels(IEnumerable<FolderItem>? items = null, long againAfterMs = long.MaxValue) =>
        TrayChannels.LearnAsync((items ?? Config.AllItems).Select(i => i.ExePath).ToList(), againAfterMs);

    internal void ConfigChanged()
    {
        Config.Save();
        ApplyHiding();
        Themes.Apply(Config);
        if (_hoverTimer != null) _hoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, Config.HoverDelayMs));
        SyncTray();
        LearnChannels();
        if (_flyout is { IsVisible: true } &&
            (_flyout.Folder == null || !Config.Folders.Contains(_flyout.Folder) || _flyout.Folder.Hidden))
            _flyout.CloseFlyout();
    }

    /// <summary>
    /// "Hidden" means Explorer's own per-icon switch (Settings → Taskbar → Other system tray icons → Off):
    /// the icon lives in the ^ overflow instead of the tray. We flip it for grouped icons and remember which
    /// ones we flipped so they can be flipped back. Explorer applies the switch when it (or the icon's app) starts.
    /// </summary>
    internal static void ApplyHiding()
    {
        var cfg = Config;
        var all = TrayRegistry.ReadAll();
        var want = new HashSet<string>();
        if (cfg.HideGrouped)
            foreach (var item in cfg.AllItems)
                foreach (var e in TrayRegistry.Siblings(all, item))
                    want.Add(e.Key);

        bool changed = false;
        foreach (var e in all)
        {
            if (!want.Contains(e.Key) || e.IsPromoted != true) continue;
            if (TrayRegistry.SetPromoted(e.Key, false) && !cfg.HiddenKeys.Contains(e.Key))
            {
                cfg.HiddenKeys.Add(e.Key);
                changed = true;
            }
        }
        foreach (string key in cfg.HiddenKeys.ToList())
        {
            if (want.Contains(key)) continue;
            TrayRegistry.SetPromoted(key, true);
            cfg.HiddenKeys.Remove(key);
            changed = true;
        }
        if (changed) cfg.Save();
    }

    internal void SyncTray()
    {
        if (_host == null) return;
        var entries = Entries(fresh: true);
        int size = TrayHost.IconSize();
        bool light = Gfx.TaskbarIsLight();
        _host.StandardTooltip = !Config.OpenOnHover;
        // a folder the user hid gets no icon; what is in it stays grouped
        _host.Sync(Config.Folders.Where(f => !f.Hidden).ToList(),
            f => Gfx.FolderIcon(f, f.Items.Select(i => Gfx.PictureFor(i, entries)).ToList(), size, light));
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
                (CmdFolder, "Folder settings…", false),
                (CmdApp, "App settings…", false),
                (0, "", false),
                (CmdExit, "Exit Tray Folders", false),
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
                ExitApp();
                break;
        }
    }
}
