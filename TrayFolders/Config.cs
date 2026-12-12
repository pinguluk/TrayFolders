using System.Text.Json;
using Microsoft.Win32;

namespace TrayFolders;

internal sealed class FolderItem
{
    /// <summary>Subkey name under HKCU\Control Panel\NotifyIconSettings.</summary>
    public string RegKey { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>
    /// While this icon's app is closed (it has no tray icon: not running, or only in the background): false
    /// keeps the icon in the folder, faded (a click starts the app); true leaves it out until the icon is back.
    /// </summary>
    public bool HideWhenClosed { get; set; }
}

internal sealed class Folder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Folder";
    /// <summary>Stable tray icon id; Explorer keys our own icon's settings by exe path + this id.</summary>
    public uint Uid { get; set; }
    /// <summary>
    /// The folder's tray icon. Empty: made from the icons inside. "builtin:key": a symbol from the built-in
    /// list. Anything else: the path of a picture, icon or program file (see <see cref="FolderIcons"/>).
    /// </summary>
    public string Icon { get; set; } = "";
    /// <summary>
    /// No icon in the tray for this folder. Its icons stay grouped, so they stay tucked away with the rest;
    /// the folder is just not shown.
    /// </summary>
    public bool Hidden { get; set; }
    public List<FolderItem> Items { get; set; } = new();
}

internal sealed class AppConfig
{
    public List<Folder> Folders { get; set; } = new();
    public bool OpenOnHover { get; set; } = true;
    /// <summary>Mark grouped icons as hidden (overflow) in Explorer's settings.</summary>
    public bool HideGrouped { get; set; } = true;
    /// <summary>Leaving the app puts the icons it hid back in the tray; the next start hides them again.</summary>
    public bool RestoreOnExit { get; set; } = true;
    /// <summary>
    /// Windows' ^ arrow (its menu of hidden icons) is kept switched off while the app runs and switched on
    /// again when it leaves. Set only when the user asked for it here; an arrow that was switched off in
    /// Windows' own settings is left as it is.
    /// </summary>
    public bool HideChevron { get; set; }
    public uint NextUid { get; set; } = 100;

    // ---- how it looks ----
    /// <summary>
    /// The settings window's theme: a key from <see cref="Themes.List"/>; "system" follows Windows; "custom" is
    /// made from <see cref="ThemeColor"/>.
    /// </summary>
    public string Theme { get; set; } = Themes.System;
    /// <summary>The colour a theme of the user's own is made from, as "#RRGGBB". Kept when another theme is chosen.</summary>
    public string ThemeColor { get; set; } = "";
    /// <summary>The highlight colour as "#RRGGBB"; empty: the theme's own (Windows' accent for the plain themes).</summary>
    public string Accent { get; set; } = "";
    /// <summary>
    /// The folder pop-up's theme, a key from <see cref="Themes.List"/>; empty: the same as the window; "custom":
    /// the colour in <see cref="FlyoutColor"/>.
    /// </summary>
    public string FlyoutTheme { get; set; } = "";
    /// <summary>The pop-up's colour when its theme is the user's own, as "#RRGGBB".</summary>
    public string FlyoutColor { get; set; } = "";
    /// <summary>
    /// What is behind each icon in the pop-up. Empty: the app decides (a soft square only where the icons
    /// would be hard to see on the pop-up's colour). "none": nothing. Otherwise a colour as "#RRGGBB".
    /// </summary>
    public string IconBackground { get; set; } = "";
    /// <summary>Icon size in the folder pop-up, in device-independent pixels: 16, 20, 24 or 32.</summary>
    public int IconSize { get; set; } = 16;
    /// <summary>Icons per row in the pop-up; 0: as many as make it roughly square, six at most.</summary>
    public int Columns { get; set; }
    /// <summary>Show each icon's name under it in the pop-up.</summary>
    public bool ShowNames { get; set; }
    /// <summary>
    /// What is behind a folder's icon in the tray: "tile" a soft tile in the taskbar's tone (for icons made from
    /// the icons inside), "plain" nothing, "color" a tile in <see cref="FolderIconColor"/> (also behind a symbol).
    /// </summary>
    public string FolderIconStyle { get; set; } = "tile";
    /// <summary>The tile's colour for the style "color", as "#RRGGBB". Kept when another style is chosen.</summary>
    public string FolderIconColor { get; set; } = "";

    // ---- how it behaves ----
    /// <summary>How long the pointer has to rest on a folder icon before it opens (open on hover).</summary>
    public int HoverDelayMs { get; set; } = 170;
    /// <summary>A left click on an icon in a folder closes the folder afterwards.</summary>
    public bool CloseAfterClick { get; set; } = true;
    /// <summary>Leave every icon whose app is closed out of its folder (for single icons: FolderItem.HideWhenClosed).</summary>
    public bool HideClosedApps { get; set; }
    /// <summary>Tooltip patterns seen for a registry key; lets us recognise icons whose tooltip changes.</summary>
    public Dictionary<string, List<string>> LearnedNames { get; set; } = new();
    /// <summary>Registry keys this app switched to "hidden", so they can be switched back.</summary>
    public List<string> HiddenKeys { get; set; } = new();
    /// <summary>
    /// Which click layout (0 = classic, 4 = version 4) a program reacted to, for icons whose layout cannot be
    /// had by asking. Key: program path, message number and icon id (see <see cref="TrayChannels"/>).
    /// </summary>
    public Dictionary<string, uint> ClickLayouts { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly object IoLock = new();

    /// <summary>The off-screen tests point this at a folder of their own, so they never read or write the user's settings.</summary>
    internal static string? DirOverride = null;

    public static string Dir => DirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayFolders");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    /// <summary>Why the last save failed, or null when it worked. Shown in the manager window.</summary>
    public static string? SaveError { get; private set; }

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return (JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new AppConfig()).Tidy();
        }
        catch { /* corrupt config → start fresh, the old file is overwritten on next save */ }
        return new AppConfig();
    }

    /// <summary>A settings file can be edited by hand: bring every value back into what the app can draw.</summary>
    public AppConfig Tidy()
    {
        if (!Themes.IsColor(ThemeColor)) ThemeColor = "";
        if (!Themes.IsColor(FlyoutColor)) FlyoutColor = "";
        if (Themes.IsCustom(Theme)) Theme = ThemeColor == "" ? Themes.System : Themes.Custom;
        else if (Themes.Find(Theme) == null) Theme = Themes.System;
        if (!Themes.IsColor(Accent)) Accent = "";
        if (Themes.IsCustom(FlyoutTheme)) FlyoutTheme = FlyoutColor == "" ? "" : Themes.Custom;
        else if (string.IsNullOrEmpty(FlyoutTheme) || Themes.Find(FlyoutTheme) == null) FlyoutTheme = "";
        if (IconBackground != "none" && !Themes.IsColor(IconBackground)) IconBackground = "";
        IconSize = new[] { 16, 20, 24, 32 }.OrderBy(s => Math.Abs(s - IconSize)).First();
        Columns = Math.Clamp(Columns, 0, 8);
        if (!Themes.IsColor(FolderIconColor)) FolderIconColor = "";
        if (FolderIconStyle == "color" ? FolderIconColor == "" : FolderIconStyle != "plain") FolderIconStyle = "tile";
        HoverDelayMs = Math.Clamp(HoverDelayMs, 0, 2000);
        Folders ??= new();
        LearnedNames ??= new();
        HiddenKeys ??= new();
        ClickLayouts ??= new();
        return this;
    }

    public void Save()
    {
        lock (IoLock)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                string json;
                // both are changed from the threads that pass clicks on
                lock (LearnedNames) lock (ClickLayouts) json = JsonSerializer.Serialize(this, JsonOpts);
                File.WriteAllText(tmp, json);
                File.Move(tmp, FilePath, overwrite: true);
                SaveError = null;
            }
            catch (Exception ex) { SaveError = ex.Message; }
        }
    }

    public Folder AddFolder(string name)
    {
        var f = new Folder { Name = name, Uid = NextUid++ };
        Folders.Add(f);
        return f;
    }

    public Folder? FolderOf(string regKey) => Folders.FirstOrDefault(f => f.Items.Any(i => i.RegKey == regKey));

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<FolderItem> AllItems => Folders.SelectMany(f => f.Items);

    /// <summary>Remember a tooltip pattern for a key. Returns true when something new was learned.</summary>
    public bool Learn(string regKey, string pattern)
    {
        if (pattern.Length == 0) return false;
        lock (LearnedNames)
        {
            if (!LearnedNames.TryGetValue(regKey, out var list)) LearnedNames[regKey] = list = new List<string>();
            if (list.Contains(pattern)) return false;
            list.Add(pattern);
            if (list.Count > 8) list.RemoveAt(0);
            return true;
        }
    }

    public bool Knows(string regKey, string pattern)
    {
        lock (LearnedNames)
            return LearnedNames.TryGetValue(regKey, out var list) && list.Contains(pattern);
    }

    public uint? ClickLayout(string key)
    {
        lock (ClickLayouts) return ClickLayouts.TryGetValue(key, out uint v) ? v : null;
    }

    /// <summary>Remember (or, with null, forget) a click layout. Returns true when that changed something.</summary>
    public bool SetClickLayout(string key, uint? version)
    {
        lock (ClickLayouts)
        {
            if (version == null) return ClickLayouts.Remove(key);
            if (ClickLayouts.TryGetValue(key, out uint v) && v == version) return false;
            ClickLayouts[key] = version.Value;
            return true;
        }
    }
}

internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "TrayFolders";

    public static bool IsEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(ValueName) is string s && s.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (k == null) return;
        if (enabled) k.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --background");
        else k.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
