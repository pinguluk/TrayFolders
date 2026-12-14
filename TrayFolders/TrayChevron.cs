using Microsoft.Win32;

namespace TrayFolders;

/// <summary>
/// Windows' own "Hidden icon menu" switch (Settings → Personalization → Taskbar → Other system tray icons):
/// the ^ arrow at the left of the tray, behind which the icons sit that are not shown in the tray. It is one
/// registry value, and Explorer follows a change of it by itself, without a restart.
/// </summary>
internal static class TrayChevron
{
    /// <summary>Under HKEY_CURRENT_USER. Not a constant: the off-screen tests point it at a key of their own.</summary>
    internal static string KeyPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\TrayNotify";
    private const string ValueName = "SystemTrayChevronVisibility";
    // The last switch that Windows refused: what was asked for (Hidden: the arrow off) and why it failed.
    // Null once a later switch worked. One object, so that a reader on another thread never sees half of it.
    private static Refusal? _refused;
    private sealed record Refusal(bool Hidden, string Reason);

    /// <summary>
    /// What the last <see cref="Set"/> could not do, in plain words for the window. Null when it worked, and
    /// when the arrow is meanwhile the way that Set wanted it (switched in Windows' own settings, for one).
    /// </summary>
    public static string? Problem =>
        _refused is { } r && IsHidden != r.Hidden
            ? $"Windows refused to switch its ^ arrow {(r.Hidden ? "off" : "on")} ({r.Reason}), " +
              (r.Hidden ? "so the arrow still shows." : "so the arrow is still hidden.")
            : null;

    /// <summary>True when Windows' ^ arrow is switched off. A missing value means it shows.</summary>
    public static bool IsHidden
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                return key?.GetValue(ValueName) is int v && v == 0;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Switch Windows' ^ arrow off (<paramref name="hidden"/>) or on. False if the value could not be written;
    /// <see cref="Problem"/> then says so until a later switch works. With <paramref name="lent"/> the switch
    /// is for the length of one click (see <see cref="OverflowSession"/>): a failure then is that click's own
    /// and is not kept as a problem.
    /// </summary>
    public static bool Set(bool hidden, string why, bool lent = false)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (key == null) throw new IOException("the registry key could not be opened");
            if (TrayRegistry.RefuseWrite?.Invoke(KeyPath) is { } refused) throw refused;
            key.SetValue(ValueName, hidden ? 0 : 1, RegistryValueKind.DWord);
            if (!lent) _refused = null;
            if (Log.On) Log.Write($"Windows' ^ arrow switched {(hidden ? "off" : "on")} ({why})");
            return true;
        }
        catch (Exception ex)
        {
            if (!lent) _refused = new Refusal(hidden, TrayRegistry.Reason(ex));
            if (Log.On) Log.Write($"Windows' ^ arrow could not be switched {(hidden ? "off" : "on")} ({why}): {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
