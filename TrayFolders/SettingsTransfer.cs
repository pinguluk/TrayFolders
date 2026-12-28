using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrayFolders;

/// <summary>
/// "Save settings to a file…" and "Load settings from a file…" on the Settings page: the folders and the look
/// and behaviour options in a file the user picks, to keep as a copy or to take to another PC. What belongs to
/// this PC is left out of the file, and a file that is loaded never sets it: which icons this copy switched to
/// hidden (it has to put exactly those back), the numbers Explorer knows the folder icons by, what was learned
/// about other programs' icons, and the marks of the last exit and of the card at the first start.
/// </summary>
internal static class SettingsTransfer
{
    /// <summary>The mark a file of settings carries. A file without it is loaded only if it is the app's own settings file.</summary>
    internal const string Kind = "Tray Folders settings";
    private const string KindName = "Kind", SavedByName = "SavedBy";

    /// <summary>
    /// The settings that belong to this PC: never written to the file, and kept as they are here when a file is
    /// loaded (<see cref="KeepThisPc"/> takes each of them from the settings in use).
    /// </summary>
    internal static readonly string[] ThisPc =
    {
        nameof(AppConfig.HiddenKeys), nameof(AppConfig.NextUid), nameof(AppConfig.LearnedNames),
        nameof(AppConfig.ClickLayouts), nameof(AppConfig.CleanExit), nameof(AppConfig.SeenIntro),
        nameof(AppConfig.AutoGroupSeen), nameof(AppConfig.LastReleaseCheckUtc),
    };

    /// <summary>A file larger than this holds no settings: one with a hundred full folders is far smaller.</summary>
    private const long MaxBytes = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>
    /// The folders and the options as a file of settings: the mark first, then what the settings file holds,
    /// without what belongs to this PC. The folders go without their icon's number (<see cref="Folder.Uid"/>):
    /// Explorer knows a folder icon by the app's path and that number, so it means nothing on another PC. What a
    /// newer version wrote about a folder or an icon goes along; its own settings stay here, as they may be
    /// about this PC.
    /// </summary>
    public static string Export(AppConfig cfg)
    {
        JsonObject all;
        // both are changed from the threads that pass clicks on
        lock (cfg.LearnedNames) lock (cfg.ClickLayouts) all = JsonSerializer.SerializeToNode(cfg)!.AsObject();
        foreach (string name in ThisPc) all.Remove(name);
        foreach (string name in cfg.Unknown?.Keys ?? Enumerable.Empty<string>()) all.Remove(name);
        if (all[nameof(AppConfig.Folders)] is JsonArray folders)
            foreach (var folder in folders.OfType<JsonObject>()) folder.Remove(nameof(Folder.Uid));
        var file = new JsonObject { [KindName] = Kind, [SavedByName] = "Tray Folders " + AppInfo.Version };
        foreach (var (name, value) in all.ToList())
        {
            all.Remove(name);
            file[name] = value;
        }
        return file.ToJsonString(Indented);
    }

    /// <summary>Writes <see cref="Export"/> to the file the user chose, whole or not at all.</summary>
    public static void ExportTo(AppConfig cfg, string path) => AppConfig.WriteWhole(path, Export(cfg));

    /// <summary>
    /// A file of settings, read: the settings to put in place of the ones in use, whether Windows' ^ arrow is
    /// to be switched off, and the question to ask first. Or no settings, and why the file was refused.
    /// </summary>
    public sealed record Loaded(AppConfig? Config, bool HideArrow, string Text);

    /// <summary>The file the user chose, read and checked as <see cref="Import"/> does. Nothing is changed.</summary>
    public static Loaded ImportFrom(string path, AppConfig current, ICollection<uint>? taken = null)
    {
        string text;
        try
        {
            if (new FileInfo(path).Length > MaxBytes)
                return Refused("This file is too large to hold Tray Folders settings, so nothing was changed.");
            text = File.ReadAllText(path);
        }
        catch (Exception ex) { return Refused(Failed(ex, saving: false)); }
        return Import(text, current, taken);
    }

    /// <summary>
    /// Reads a file of settings into new settings that can take the place of <paramref name="current"/>. Nothing
    /// is changed here: the window asks first, and then puts them to use as any change. What belongs to this PC
    /// (<see cref="ThisPc"/>, and the switch of Windows' ^ arrow) comes from <paramref name="current"/>, never
    /// from the file. Folder icon numbers: a folder that is here already (the same id) keeps its own; every
    /// other gets a new one from this PC's count, as a new folder does, never one of a folder icon in the tray
    /// now or one Explorer keeps a record of (<paramref name="taken"/>, see <see cref="TakenIds"/>). A file
    /// that is damaged, or holds no Tray Folders settings, is refused with a plain message. The app's own
    /// settings file is taken as well: what in it belongs to the PC it came from is left out as above.
    /// </summary>
    public static Loaded Import(string text, AppConfig current, ICollection<uint>? taken = null)
    {
        JsonObject file;
        try
        {
            if (JsonNode.Parse(text) is not JsonObject o) return Refused(NotOurs);
            file = o;
        }
        catch (JsonException ex) { return Refused(Damaged(ex.LineNumber)); }
        bool marked = file[KindName] is JsonValue mark && mark.TryGetValue(out string? kind) && kind == Kind;
        // The app's own settings file (settings.json, copied from another PC) is read as well. This version writes
        // its number into it. Version 0.1.0 wrote none, but always NextUid and HideGrouped along with the folders.
        // A list of folders alone may be another program's.
        bool settingsFile = file[nameof(AppConfig.Folders)] is JsonArray &&
                            (Holds<int>(file, nameof(AppConfig.SchemaVersion)) ||
                             Holds<uint>(file, nameof(AppConfig.NextUid)) && Holds<bool>(file, nameof(AppConfig.HideGrouped)));
        if (!marked && !settingsFile) return Refused(NotOurs);

        AppConfig got;
        try
        {
            file.Remove(KindName);
            file.Remove(SavedByName);
            got = file.Deserialize<AppConfig>() ?? throw new JsonException("no settings in it");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            return Refused(Damaged(null));   // a value of the wrong kind: there is no line to name
        }

        // the arrow is Windows' own switch: the window switches it as the arrow's box does, and the setting
        // follows only if Windows lets it (KeepThisPc keeps it as it is until then)
        bool hideArrow = got.HideChevron;
        KeepThisPc(got, current);

        // a file edited by hand: no empty places, and every folder an id of its own
        var folders = (got.Folders ?? new()).Where(f => f != null).ToList();
        var ids = new HashSet<string>();
        foreach (var f in folders)
        {
            f.Name ??= "Folder";
            f.Icon ??= "";
            if (string.IsNullOrEmpty(f.Id) || !ids.Add(f.Id))
            {
                f.Id = Guid.NewGuid().ToString("N");
                ids.Add(f.Id);
            }
            f.Items = (f.Items ?? new()).Where(i => i != null).ToList();
            foreach (var i in f.Items)
            {
                i.RegKey ??= "";
                i.ExePath ??= "";
                i.Title ??= "";
                i.Name ??= "";
            }
        }
        got.Folders = folders;

        var here = new Dictionary<string, uint>();
        foreach (var f in current.Folders) here.TryAdd(f.Id, f.Uid);
        var used = new HashSet<uint>(current.Folders.Select(f => f.Uid));
        if (taken != null) used.UnionWith(taken);
        var kept = new HashSet<uint>();
        uint next = current.NextUid;
        foreach (var f in folders)
        {
            if (here.TryGetValue(f.Id, out uint own) && kept.Add(own)) f.Uid = own;
            else
            {
                while (used.Contains(next)) next++;
                f.Uid = next;
                used.Add(next++);
            }
        }
        while (used.Contains(next)) next++;
        got.NextUid = next;

        got.Tidy();
        return new Loaded(got, hideArrow, Question(current.Folders.Count, got.Folders.Count));
    }

    /// <summary>
    /// What belongs to this PC (<see cref="ThisPc"/>), and the switch of Windows' ^ arrow, taken from the settings
    /// in use. When the file is read, and once more when its settings are put to use: while the question was
    /// open, the app may have hidden an icon or put one back, and it has to remember exactly that.
    /// </summary>
    internal static void KeepThisPc(AppConfig got, AppConfig current)
    {
        got.HiddenKeys = new List<string>(current.HiddenKeys);
        got.AutoGroupSeen = got.AutoGroupNew ? current.AutoGroupSeen?.ToList() : null;
        got.LastReleaseCheckUtc = current.LastReleaseCheckUtc;
        got.LearnedNames = current.LearnedNames;
        got.ClickLayouts = current.ClickLayouts;
        got.CleanExit = current.CleanExit;
        got.SeenIntro = current.SeenIntro;
        got.Unknown = current.Unknown;
        got.SchemaVersion = current.SchemaVersion;
        got.HideChevron = current.HideChevron;
        got.NextUid = Math.Max(got.NextUid, current.NextUid);   // a number given out meanwhile is not given out again
    }

    /// <summary>
    /// The numbers of this app's own icons that Explorer keeps a record of (an icon's place and whether it shows
    /// is kept per program path and number). A folder loaded from a file is given none of them.
    /// </summary>
    public static HashSet<uint> TakenIds()
    {
        string self = Environment.ProcessPath ?? "";
        try
        {
            return TrayRegistry.ReadAll().Where(e => e.Uid != null && string.Equals(e.ExePath, self, StringComparison.OrdinalIgnoreCase))
                               .Select(e => e.Uid!.Value).ToHashSet();
        }
        catch { return new(); }
    }

    /// <summary>What the window asks before the settings of a file take the place of the ones in use.</summary>
    internal static string Question(int now, int then)
    {
        string mine = now == 0 ? "your options" : $"your {Folders(now)} and options";
        string theirs = then == 0 ? "the options in this file, which has no folders" : $"the {Folders(then)} in this file";
        return $"Replace {mine} with {theirs}?\n\n" +
               "The tray follows the new folders and options at once. “Start with Windows” stays as it is. " +
               "If you may want yours back, press Cancel and save them to a file first.";
    }

    internal static string Folders(int n) => n == 1 ? "1 folder" : $"{n} folders";

    /// <summary>Does the file hold this setting, as a value of this kind?</summary>
    private static bool Holds<T>(JsonObject file, string name) => file[name] is JsonValue v && v.TryGetValue<T>(out _);

    /// <summary>
    /// Why a file of settings could not be read or saved, in plain words: not the text of the error, which is
    /// in the system's language and names its own causes. The error itself goes to the troubleshooting log,
    /// when that is on.
    /// </summary>
    internal static string Failed(Exception ex, bool saving)
    {
        if (Log.On) Log.Write($"settings in a file: {(saving ? "saving" : "reading")} failed: {ex.GetType().Name}: {ex.Message}");
        int code = ex.HResult & 0xFFFF;   // the Windows error behind an IOException
        if (saving)
            return ex switch
            {
                // a protected folder, or a file of that name that another program holds open
                UnauthorizedAccessException => "The file could not be saved there: Windows did not allow it. Close any program that has it open, or choose another place.",
                DirectoryNotFoundException => "The file could not be saved: its folder is not there any more. Choose another place.",
                IOException when code is 32 or 33 => "The file could not be saved: another program is using it. Close it, or choose another name.",
                IOException when code is 39 or 112 => "The file could not be saved: the disk is full. Choose another place.",
                _ => "The file could not be saved. Choose another place or name.",
            };
        return ex switch
        {
            FileNotFoundException or DirectoryNotFoundException => "The file is not there any more, so nothing was changed.",
            UnauthorizedAccessException => "Windows does not allow this file to be read, so nothing was changed.",
            IOException when code is 32 or 33 => "Another program is using the file, so nothing was changed. Close it and try again.",
            _ => "The file could not be read, so nothing was changed. Try another file.",
        };
    }

    private const string NotOurs =
        "This file does not hold Tray Folders settings, so nothing was changed. Choose a file made with “Save settings to a file…”.";

    private static string Damaged(long? line) =>
        "This file is damaged" + (line is { } n ? $" (line {n + 1})" : "") + " and could not be read, so nothing was changed.";

    private static Loaded Refused(string why) => new(null, false, why);
}
