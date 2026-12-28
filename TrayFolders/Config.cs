using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace TrayFolders;

internal sealed class FolderItem
{
    /// <summary>Subkey name under HKCU\Control Panel\NotifyIconSettings.</summary>
    public string RegKey { get; set; } = "";
    public string ExePath { get; set; } = "";
    /// <summary>The app's own name for its icon (see <see cref="TrayRegEntry.Title"/>). The icon is found by it.</summary>
    public string Title { get; set; } = "";
    /// <summary>
    /// A name the user gave the icon, shown in the window and in the pop-up instead of <see cref="Title"/>; empty:
    /// the app's own. It is only shown: finding the icon, learning its tooltips and Auto-group go by the app's name.
    /// </summary>
    public string Name { get; set; } = "";
    /// <summary>
    /// While this icon's app is closed (it has no tray icon: not running, or only in the background): false
    /// keeps the icon in the folder, faded (a click starts the app); true leaves it out until the icon is back.
    /// </summary>
    public bool HideWhenClosed { get; set; }
    /// <summary>What a newer version of the app wrote about this icon and this one does not know: kept, and written back.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    /// <summary>The longest name of one's own, in characters.</summary>
    internal const int NameMax = 60;

    /// <summary>What the window and the pop-up call this icon: the user's name for it, or else the app's own.</summary>
    [JsonIgnore]
    public string ShownName => HasOwnName ? Name : Title;

    [JsonIgnore]
    public bool HasOwnName => !string.IsNullOrWhiteSpace(Name);

    /// <summary>A name as typed, or as found in a file edited by hand: on one line, trimmed, at most <see cref="NameMax"/> characters.</summary>
    internal static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        name = System.Text.RegularExpressions.Regex.Replace(name, @"\p{Cc}+", " ").Trim();   // line breaks, tabs
        if (name.Length <= NameMax) return name;
        int cut = char.IsHighSurrogate(name[NameMax - 1]) ? NameMax - 1 : NameMax;   // not half a character
        return name[..cut].TrimEnd();
    }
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
    /// <summary>Built-in symbol only. Empty picks contrasting ink automatically.</summary>
    public string SymbolColor { get; set; } = "";
    /// <summary>
    /// No icon in the tray for this folder. Its icons stay grouped, so they stay tucked away with the rest;
    /// the folder is just not shown.
    /// </summary>
    public bool Hidden { get; set; }
    /// <summary>
    /// While the folder holds a single icon: true shows that icon itself in the tray, as if it were in no folder,
    /// and the folder gets no icon of its own (nor does it while it is empty); false shows the folder. Once a
    /// second icon joins, it is an ordinary folder from then on: <see cref="AppConfig.SettleSingleIcons"/> turns
    /// this off. Auto-group sets it on the folders it makes for one icon.
    /// </summary>
    public bool ShowSingleIcon { get; set; }
    public List<FolderItem> Items { get; set; } = new();
    /// <summary>What a newer version of the app wrote about this folder and this one does not know: kept, and written back.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    /// <summary>
    /// The folder's one icon is shown itself in the tray (see <see cref="ShowSingleIcon"/>). A folder the user hid
    /// shows nothing: hiding keeps what is in it out of the tray too.
    /// </summary>
    [JsonIgnore]
    public bool ShowsItsIcon => ShowSingleIcon && Items.Count == 1 && !Hidden;

    /// <summary>
    /// The folder has an icon of its own in the tray: it is not hidden, and it is not set to show its single icon
    /// itself while it holds one icon or none.
    /// </summary>
    [JsonIgnore]
    public bool HasTrayIcon => !Hidden && !(ShowSingleIcon && Items.Count <= 1);
}

internal sealed class AppConfig
{
    /// <summary>The number this version writes into the settings file (see <see cref="SchemaVersion"/>).</summary>
    internal const int CurrentSchema = 2;

    /// <summary>
    /// Which form the settings file has. 1: version 0.1.0, which wrote no number. 2: this version, which keeps
    /// what it does not know and keeps a backup. A file from a newer version keeps its higher number.
    /// </summary>
    public int SchemaVersion { get; set; } = CurrentSchema;
    public List<Folder> Folders { get; set; } = new();
    public string Language { get; set; } = "en";
    public bool CheckUpdates { get; set; } = true;
    public DateTime LastReleaseCheckUtc { get; set; }
    public bool AutoGroupNew { get; set; }
    public List<string> AutoGroupExcluded { get; set; } = new();
    // Null means the first scan should record a baseline without moving existing icons.
    public List<string>? AutoGroupSeen { get; set; }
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
    public int IconBackgroundOpacity { get; set; } = 100;
    /// <summary>Icon size in the folder pop-up, in device-independent pixels: 16, 20, 24 or 32.</summary>
    public int IconSize { get; set; } = 16;
    /// <summary>Icons per row in the pop-up; 0: as many as make it roughly square, six at most.</summary>
    public int Columns { get; set; }
    /// <summary>Show each icon's name under it in the pop-up.</summary>
    public bool ShowNames { get; set; }
    /// <summary>
    /// What is behind a folder's icon in the tray: "tile" a soft blue tile (for icons made from
    /// the icons inside), "plain" nothing, "color" a tile in <see cref="FolderIconColor"/> (also behind a symbol).
    /// </summary>
    public string FolderIconStyle { get; set; } = "tile";
    /// <summary>The tile's colour for the style "color", as "#RRGGBB". Kept when another style is chosen.</summary>
    public string FolderIconColor { get; set; } = "";
    /// <summary>How much of the taskbar shows through the tile, from 0 (solid) to 100 (invisible).</summary>
    public int FolderIconTransparency { get; set; }
    /// <summary>Leave a margin around the app icons or built-in symbol, independent of the tile.</summary>
    public bool FolderIconPadding { get; set; }

    // ---- how it behaves ----
    /// <summary>How long the pointer has to rest on a folder icon before it opens (open on hover).</summary>
    public int HoverDelayMs { get; set; } = 170;
    /// <summary>A left click on an icon in a folder closes the folder afterwards.</summary>
    public bool CloseAfterClick { get; set; } = true;
    /// <summary>Leave every icon whose app is closed out of its folder (for single icons: FolderItem.HideWhenClosed).</summary>
    public bool HideClosedApps { get; set; }
    /// <summary>
    /// Show icons in folders and on folder icons as their apps draw them now, rather than as Windows saved them
    /// the first time it saw them (<see cref="LiveIcons"/>). On unless the user unticks it; it acts only while a
    /// folder in the tray holds icons (<see cref="WantsLiveIcons"/>).
    /// </summary>
    public bool ShowLiveIcons { get; set; } = true;
    /// <summary>Tooltip patterns seen for a registry key; lets us recognise icons whose tooltip changes.</summary>
    public Dictionary<string, List<string>> LearnedNames { get; set; } = new();
    /// <summary>
    /// Registry keys this app switched to "hidden", so they can be switched back. A key goes on the list, and
    /// the list into the file, before its switch is flipped.
    /// </summary>
    public List<string> HiddenKeys { get; set; } = new();
    /// <summary>
    /// Off while the app runs, on once it left the normal way (Exit, or the end of the Windows session). Off
    /// at a start therefore means the last run was ended some other way (killed, a crash, the power went) and
    /// nothing put its icons back: see <see cref="App.NoteLastExit"/>. A file without it counts as on.
    /// </summary>
    public bool CleanExit { get; set; } = true;
    /// <summary>
    /// The card on the Folders page that says what the app changes in Windows has been put away. Off only in
    /// settings that were made new at a first start; a file without it counts as on.
    /// </summary>
    public bool SeenIntro { get; set; } = true;
    /// <summary>
    /// Which click layout (0 = classic, 4 = version 4) a program reacted to, for icons whose layout cannot be
    /// had by asking. Key: program path, message number and icon id (see <see cref="TrayChannels"/>).
    /// </summary>
    public Dictionary<string, uint> ClickLayouts { get; set; } = new();
    /// <summary>Settings a newer version of the app wrote and this one does not know: kept, and written back.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly object IoLock = new();

    /// <summary>The off-screen tests point this at a folder of their own, so they never read or write the user's settings.</summary>
    internal static string? DirOverride = null;

    public static string Dir => DirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayFolders");
    public static string FilePath => Path.Combine(Dir, "settings.json");
    /// <summary>A second copy of the settings, written after every save that worked.</summary>
    public static string BackupPath => Path.Combine(Dir, "settings.backup.json");

    /// <summary>Why the last save failed, or null when it worked. Shown in the manager window.</summary>
    public static string? SaveError { get; private set; }

    /// <summary>
    /// What happened to the settings file when it was read, in plain words: an older version of the app had
    /// rewritten it, or it was damaged, or it was gone. Null when there is nothing to say. The manager window
    /// shows it until the user puts it away.
    /// </summary>
    public static string? LoadNotice { get; set; }

    /// <summary>A settings file that could neither be read nor moved aside is still in its place: no save may write over it.</summary>
    private static bool _unreadInPlace;

    /// <summary>
    /// Reads the settings. Three things can have happened to the file since this version last saved it, and
    /// none of them may cost the user their folders and options. An older version of the app rewrote it and
    /// left out what it does not know: that is put back from the backup. It is damaged: it is moved aside,
    /// never written over, and the backup is used. It is gone: the backup is used. A backup that is needed
    /// and cannot be read is moved aside too. <see cref="LoadNotice"/> then says which.
    /// </summary>
    public static AppConfig Load()
    {
        lock (IoLock)
        {
            JsonObject? backup = ReadBackup();
            if (!File.Exists(FilePath))
            {
                // the first start, or the file was taken away: a backup that is still there has the folders
                if (backup != null && FromTree(backup) is { } kept)
                {
                    Notice("The settings file was missing. Your folders and options were loaded from the backup.");
                    return kept.Tidy();
                }
                // Neither file: the first start. Settings made new here have not shown the card that says what
                // the app changes in Windows.
                if (!File.Exists(BackupPath)) return new AppConfig { SeenIntro = false, Language = "system" };
                Notice("The settings file was missing, and its backup could not be read, so the app starts with no folders." +
                       BackupAside());
                return new AppConfig().Tidy();
            }
            string text;
            AppConfig cfg;
            try
            {
                text = ReadText(FilePath);
                cfg = JsonSerializer.Deserialize<AppConfig>(text) ?? throw new JsonException("the file holds no settings");
            }
            catch (Exception ex) { return Damaged(ex, backup); }

            // an older version saves only what it knows: its file has a lower number than the backup, or none
            if (backup != null)
            {
                try
                {
                    if (JsonNode.Parse(text) is JsonObject now && Schema(now) < Schema(backup))
                    {
                        PutBack(now, backup);
                        cfg = now.Deserialize<AppConfig>() ?? cfg;
                        Notice("An older version of Tray Folders rewrote the settings. Options it does not know were put back from the backup.");
                    }
                }
                catch { /* the backup is of no use: go by the settings file alone, as without a backup */ }
            }
            return cfg.Tidy();
        }
    }

    /// <summary>
    /// The settings file cannot be read. It is moved aside as settings.broken-yyyyMMdd-HHmmss.json so that no
    /// save writes over it, the backup is loaded if it is good (or moved aside too if it is there and is not),
    /// and the notice says what happened and where the files are.
    /// </summary>
    private static AppConfig Damaged(Exception ex, JsonObject? backup)
    {
        string? aside = MoveAside(FilePath, "settings.broken");
        _unreadInPlace = aside == null;
        var kept = backup != null ? FromTree(backup) : null;
        bool badBackup = kept == null && File.Exists(BackupPath);
        string what = ex is JsonException json
            ? "The settings file is damaged" + (json.LineNumber is { } line ? $" (line {line + 1})" : "") + " and could not be read."
            : $"The settings file could not be read: {ex.Message}";
        Notice(what +
               (kept != null ? " Your folders and options were loaded from the backup."
                : badBackup ? " Its backup could not be read either, so the app starts with no folders."
                : " There is no backup to use, so the app starts with no folders.") +
               (aside != null ? $" The file was kept as {aside}."
                              : " Windows refused to move the file out of the way, so it is left as it is and changes made now are not saved.") +
               (badBackup ? BackupAside() : ""),
               ex);
        return (kept ?? new AppConfig()).Tidy();
    }

    /// <summary>
    /// The backup is needed and cannot be read. It may be the last copy of the folders, and the next save
    /// would write over it: it is moved aside as settings.backup.broken-yyyyMMdd-HHmmss.json. Returns the
    /// words for the notice.
    /// </summary>
    private static string BackupAside() =>
        MoveAside(BackupPath, "settings.backup.broken") is { } to
            ? $" The backup was kept as {to}."
            : " Windows refused to move the backup out of the way, so the next save writes over it.";

    /// <summary>Moves a settings file out of the way under the name given, with the date and time. Null if Windows refused.</summary>
    private static string? MoveAside(string from, string name)
    {
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string to = Path.Combine(Dir, $"{name}-{stamp}.json");
            for (int n = 2; File.Exists(to); n++) to = Path.Combine(Dir, $"{name}-{stamp}-{n}.json");
            File.Move(from, to);
            return to;
        }
        catch { return null; }
    }

    /// <summary>Another program can hold the file for a moment (a scan, a sync): it gets a few tries.</summary>
    private static string ReadText(string path)
    {
        for (int tries = 0; ; tries++)
        {
            try { return File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && tries < 3 && File.Exists(path)) { Thread.Sleep(100); }
        }
    }

    /// <summary>The backup as it is written in the file, or null when there is none or it cannot be read.</summary>
    private static JsonObject? ReadBackup()
    {
        try { return File.Exists(BackupPath) ? JsonNode.Parse(ReadText(BackupPath)) as JsonObject : null; }
        catch { return null; }
    }

    private static AppConfig? FromTree(JsonObject file)
    {
        try { return file.Deserialize<AppConfig>(); }
        catch { return null; }
    }

    /// <summary>The number a settings file carries (see <see cref="SchemaVersion"/>); a file without one counts as 1.</summary>
    private static int Schema(JsonObject file) => file["SchemaVersion"] is JsonValue v && v.TryGetValue(out int n) ? n : 1;

    private static string? Text(JsonObject o, string name) => o[name] is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// <summary>
    /// Puts back what an older version of the app left out when it rewrote the settings. Whatever the file
    /// says stays (the changes made in the older version are real). From the backup come the settings the
    /// file does not have at all and, for every folder and every icon that is in both, the properties missing
    /// there. Folders are matched by their id (by name if they have none), icons by their registry key. The
    /// work is done on the files as written, not on settings objects, where a missing value and a default
    /// one look the same.
    /// </summary>
    private static void PutBack(JsonObject now, JsonObject backup)
    {
        Fill(now, backup);
        if (now["Folders"] is not JsonArray folders || backup["Folders"] is not JsonArray before) return;
        var oldFolders = before.OfType<JsonObject>().ToList();
        // an icon the older version moved to another folder is still the same icon
        var oldItems = oldFolders.SelectMany(ItemsOf).ToList();
        foreach (var folder in folders.OfType<JsonObject>())
        {
            string? id = Text(folder, "Id"), name = Text(folder, "Name");
            var was = oldFolders.FirstOrDefault(o => !string.IsNullOrEmpty(id) ? Text(o, "Id") == id
                                                                               : !string.IsNullOrEmpty(name) && Text(o, "Name") == name);
            if (was != null) Fill(folder, was);
            foreach (var item in ItemsOf(folder))
            {
                string? key = Text(item, "RegKey");
                if (string.IsNullOrEmpty(key)) continue;
                var same = (was != null ? ItemsOf(was) : Enumerable.Empty<JsonObject>()).Concat(oldItems)
                    .FirstOrDefault(o => Text(o, "RegKey") == key);
                if (same != null) Fill(item, same);
            }
        }
    }

    private static IEnumerable<JsonObject> ItemsOf(JsonObject folder) =>
        folder["Items"] is JsonArray items ? items.OfType<JsonObject>() : Enumerable.Empty<JsonObject>();

    /// <summary>Copies every property that <paramref name="into"/> does not have at all.</summary>
    private static void Fill(JsonObject into, JsonObject from)
    {
        foreach (var (name, value) in from)
            if (!into.ContainsKey(name)) into[name] = value?.DeepClone();
    }

    private static void Notice(string text, Exception? ex = null)
    {
        LoadNotice = text;
        if (Log.On) Log.Write("settings: " + text + (ex != null ? $" ({ex.GetType().Name}: {ex.Message})" : ""));
    }

    /// <summary>A settings file can be edited by hand: bring every value back into what the app can draw.</summary>
    public AppConfig Tidy()
    {
        if (SchemaVersion < CurrentSchema) SchemaVersion = CurrentSchema;
        if (!Themes.IsColor(ThemeColor)) ThemeColor = "";
        if (!Themes.IsColor(FlyoutColor)) FlyoutColor = "";
        if (Themes.IsCustom(Theme)) Theme = ThemeColor == "" ? Themes.System : Themes.Custom;
        else if (Themes.Find(Theme) == null) Theme = Themes.System;
        if (!Themes.IsColor(Accent)) Accent = "";
        if (Themes.IsCustom(FlyoutTheme)) FlyoutTheme = FlyoutColor == "" ? "" : Themes.Custom;
        else if (string.IsNullOrEmpty(FlyoutTheme) || Themes.Find(FlyoutTheme) == null) FlyoutTheme = "";
        if (IconBackground != "none" && !Themes.IsColor(IconBackground)) IconBackground = "";
        IconBackgroundOpacity = Math.Clamp(IconBackgroundOpacity, 0, 100);
        AutoGroupExcluded ??= new();
        if (!Ui.Languages.Any(l => l.Code == Language)) Language = "en";
        if (LastReleaseCheckUtc > DateTime.UtcNow) LastReleaseCheckUtc = default;
        if (!AutoGroupNew) AutoGroupSeen = null;
        IconSize = new[] { 16, 20, 24, 32 }.OrderBy(s => Math.Abs(s - IconSize)).First();
        Columns = Math.Clamp(Columns, 0, 8);
        if (!Themes.IsColor(FolderIconColor)) FolderIconColor = "";
        FolderIconTransparency = Math.Clamp(FolderIconTransparency, 0, 100);
        if (FolderIconStyle == "color" ? FolderIconColor == "" : FolderIconStyle != "plain") FolderIconStyle = "tile";
        HoverDelayMs = Math.Clamp(HoverDelayMs, 0, 2000);
        Folders ??= new();
        foreach (var folder in Folders.OfType<Folder>())
            if (!Themes.IsColor(folder.SymbolColor)) folder.SymbolColor = "";
        foreach (var item in Folders.SelectMany(f => f?.Items ?? new()).OfType<FolderItem>())
            item.Name = FolderItem.CleanName(item.Name);
        SettleSingleIcons();
        LearnedNames ??= new();
        HiddenKeys ??= new();
        ClickLayouts ??= new();
        return this;
    }

    public void Save()
    {
        lock (IoLock)
        {
            string json;
            try
            {
                Directory.CreateDirectory(Dir);
                // a file that could not be read at the start is still there: it goes aside first, or nothing is written
                if (_unreadInPlace && File.Exists(FilePath))
                {
                    string aside = MoveAside(FilePath, "settings.broken") ??
                        throw new IOException("the settings file that is there could not be read, and Windows refuses to move it out of the way.");
                    Notice($"The settings file could not be read when the app started. It was kept as {aside}, and changes are saved again.");
                }
                _unreadInPlace = false;
                // both are changed from the threads that pass clicks on
                lock (LearnedNames) lock (ClickLayouts) json = JsonSerializer.Serialize(this, JsonOpts);
                WriteWhole(FilePath, json);
                SaveError = null;
            }
            catch (Exception ex)
            {
                SaveError = ex.Message;
                return;
            }
            // The second copy. It is what brings the options back after an older version of the app rewrote
            // the settings, and what is loaded when the settings file is damaged or gone.
            try { WriteWhole(BackupPath, json); }
            catch (Exception ex)
            {
                if (Log.On) Log.Write($"settings: saved, but the backup could not be written: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Saves these settings only while they are the ones in use (<see cref="App.Config"/>). A pass over the tray
    /// that runs in the background can end after "Load settings from a file…" put other settings in their place,
    /// and must not write the old ones over them. What it learned is in the settings in use all the same (they
    /// share <see cref="LearnedNames"/>) and goes into the file with their next save.
    /// </summary>
    public void SaveIfInUse()
    {
        // under the saves' lock: settings put in place meanwhile are saved after this, never before it
        lock (IoLock)
            if (ReferenceEquals(this, App.Config)) Save();
    }

    /// <summary>
    /// Written next to the file first, flushed to the disk, and then moved over it, so a write that is cut
    /// short (the power goes) leaves the old file whole. Another program can hold either file for a moment
    /// (a scan, a sync): it gets a few tries, as reading does. Also used for a file of settings the user saves.
    /// </summary>
    internal static void WriteWhole(string path, string text)
    {
        string tmp = path + ".tmp";
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        for (int tries = 0; ; tries++)
        {
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes);
                    fs.Flush(flushToDisk: true);
                }
                File.Move(tmp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && tries < 3) { Thread.Sleep(100); }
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

    /// <summary>
    /// The icons that are kept out of the tray while "Hide grouped icons" is on: those of every folder but the
    /// ones that show their single icon itself (<see cref="Folder.ShowsItsIcon"/>).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<FolderItem> GroupedItems => Folders.Where(f => !f.ShowsItsIcon).SelectMany(f => f.Items);

    /// <summary>The folders that get an icon of their own in the tray (<see cref="Folder.HasTrayIcon"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<Folder> FoldersInTray => Folders.Where(f => f.HasTrayIcon).ToList();

    /// <summary>
    /// Live icons (<see cref="ShowLiveIcons"/>) are wanted now: only while a folder in the tray holds icons, since
    /// only its pop-up and its icon show them. Before anything is grouped nothing stands in front of the taskbar.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool WantsLiveIcons => ShowLiveIcons && Folders.Any(f => f.HasTrayIcon && f.Items.Count > 0);

    /// <summary>
    /// The app has something to do in the tray: a folder icon to show, or a hidden folder whose icons it keeps out
    /// of the tray. Without, it is as if there were no folder (see App.OpensWindow and App.ExitsWhenWindowCloses).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasTrayWork => AutoGroupNew || Folders.Any(f => f.HasTrayIcon || f.Hidden);

    /// <summary>
    /// A folder that holds two or more icons is an ordinary folder from then on: the setting to show its single
    /// icon itself ends when a second icon joins, so it does not come back by itself if one leaves again.
    /// </summary>
    public void SettleSingleIcons()
    {
        // a file edited by hand can hold a null folder or a null list of icons: Tidy lets those through
        foreach (var f in Folders)
            if (f?.Items is { Count: > 1 }) f.ShowSingleIcon = false;
    }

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
