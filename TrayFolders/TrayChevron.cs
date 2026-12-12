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

    /// <summary>Switch Windows' ^ arrow off (<paramref name="hidden"/>) or on. False if the value could not be written.</summary>
    public static bool Set(bool hidden, string why)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (key == null) return false;
            key.SetValue(ValueName, hidden ? 0 : 1, RegistryValueKind.DWord);
            if (Log.On) Log.Write($"Windows' ^ arrow switched {(hidden ? "off" : "on")} ({why})");
            return true;
        }
        catch (Exception ex)
        {
            if (Log.On) Log.Write($"Windows' ^ arrow could not be switched {(hidden ? "off" : "on")}: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
