using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace TrayFolders;

public partial class App
{
    static App()
    {
        System.Windows.Controls.ToolTipService.InitialShowDelayProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(200));
    }

    private DispatcherTimer? _scan, _updates;
    private Task<(string Text, bool Newer)>? _checking;
    internal string? AvailableRelease { get; private set; }
    internal bool TrayRetried { get; set; }

    internal void BackgroundOptionsChanged()
    {
        if (_exiting || !_ownsMutex) return;
        _updates?.Stop();
        _updates = null;
        if (Config.CheckUpdates)
        {
            _updates = new DispatcherTimer();
            _updates.Tick += CheckAutomatically;
            ScheduleCheck();
        }

        _scan?.Stop();
        _scan = null;
        if (Config.AutoGroupNew)
        {
            _scan = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _scan.Tick += ScanNewIcons;
            ScanNewIcons(_scan, EventArgs.Empty);
        }
    }

    private void ScheduleCheck()
    {
        if (_updates == null) return;
        var delay = Config.LastReleaseCheckUtc.AddHours(24) - DateTime.UtcNow;
        _updates.Interval = delay.TotalSeconds is > 10 and <= 86400 ? delay : TimeSpan.FromSeconds(10);
        _updates.Start();
    }

    private async void CheckAutomatically(object? sender, EventArgs args)
    {
        if (_exiting || !Config.CheckUpdates || sender != _updates) return;
        _updates!.Stop();
        var result = await CheckRelease();
        if (_exiting || !Config.CheckUpdates || sender != _updates) return;
        if (result.Newer) _manager?.ShowUpdate(result.Text);
        ScheduleCheck();
    }

    internal async Task<(string Text, bool Newer)> CheckRelease()
    {
        if (_checking != null) return await _checking;
        var cfg = Config;
        try
        {
            _checking = Categories.CheckForUpdate();
            var result = await _checking;
            if (!_exiting && cfg == Config)
            {
                if (result.Newer) AvailableRelease = result.Text;
                if (_ownsMutex)
                {
                    cfg.LastReleaseCheckUtc = DateTime.UtcNow;
                    cfg.Save();
                }
            }
            return result;
        }
        finally { _checking = null; }
    }

    private async void ScanNewIcons(object? sender, EventArgs args)
    {
        if (_exiting || !Config.AutoGroupNew || sender != _scan) return;
        _scan!.Stop();
        var cfg = Config;
        try
        {
            var (entries, present) = await Task.Run(AutoGrouping.Scan);
            if (_exiting || cfg != Config || sender != _scan || entries.Count == 0) return;
            var (save, regroup) = AutoGrouping.Observe(cfg, entries, present);
            if (regroup)
            {
                ConfigChanged();
                _manager?.RecheckTray();
            }
            else if (save)
            {
                cfg.Save();
                _manager?.Reload();
            }
        }
        catch (Exception ex) { Log(ex); }
        finally { if (!_exiting && sender == _scan) _scan.Start(); }
    }

    // Only the explicit retry button starts another process. The child waits for the single-instance mutex.
    internal bool RestartForTray()
    {
        if (_exiting || !_ownsMutex || Environment.ProcessPath is not string path) return false;
        Config.Save();
        if (AppConfig.SaveError != null) return false;
        try
        {
            var info = new ProcessStartInfo(path) { UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "TrayFolders.dll"));
            info.ArgumentList.Add("--show");
            info.ArgumentList.Add("--tray-retry");
            using var child = Process.Start(info);
            if (child == null) return false;
        }
        catch (Exception ex) { Log(ex); return false; }
        ExitApp(tell: false);
        return true;
    }
}
