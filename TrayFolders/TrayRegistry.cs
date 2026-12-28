using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrayFolders;

/// <summary>One icon known to Explorer, as stored under HKCU\Control Panel\NotifyIconSettings.</summary>
internal sealed class TrayRegEntry
{
    public required string Key { get; init; }
    public string RawExe { get; init; } = "";
    /// <summary>Executable path with the known-folder GUID prefix resolved.</summary>
    public string ExePath { get; init; } = "";
    public string Tooltip { get; init; } = "";
    public uint? Uid { get; init; }
    public string? IconGuid { get; init; }
    /// <summary>true = shown in the tray, false = in the overflow, null = never set (overflow).</summary>
    public bool? IsPromoted { get; init; }
    public byte[]? IconPng { get; init; }

    public string ExeName => Path.GetFileName(ExePath);

    private string? _title;
    /// <summary>Human readable name: first tooltip line, else the exe's file description, else the exe name.</summary>
    public string Title => _title ??= ComputeTitle();

    private string ComputeTitle()
    {
        string first = Matcher.FirstLine(Tooltip).Trim().TrimEnd('…', '.').Trim();
        if (first.Length > 0) return first;
        string desc = TrayRegistry.FileDescription(ExePath);
        if (desc.Length > 0) return desc;
        string name = Path.GetFileNameWithoutExtension(ExePath);
        return name.Length > 0 ? name : "(unknown)";
    }
}

internal static partial class TrayRegistry
{
    /// <summary>Under HKEY_CURRENT_USER. Not a constant: the off-screen tests point it at a key of their own.</summary>
    internal static string Root = @"Control Panel\NotifyIconSettings";
    /// <summary>
    /// Only the off-screen tests set this. It is asked before each write of a tray switch (an icon's here, the
    /// arrow's in <see cref="TrayChevron"/>) with the key's path; an error it returns is thrown in place of
    /// the write, the way a write that Windows refuses throws.
    /// </summary>
    internal static Func<string, Exception?>? RefuseWrite = null;
    // Kept per thread: the folder icons' own switch is set from a background task, and its outcome must not
    // replace the one a pass over the grouped icons is about to read.
    [ThreadStatic] private static string? _lastError, _lastReason;

    /// <summary>
    /// Why the last <see cref="SetPromoted"/> failed: the kind of error and Windows' message, for the log.
    /// Null when it worked, and when the record was simply not there.
    /// </summary>
    public static string? LastError => _lastError;
    /// <summary>The same in a few plain words, for the window.</summary>
    public static string? LastReason => _lastReason;

    private static readonly Dictionary<Guid, string?> KnownFolders = new();
    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.OrdinalIgnoreCase);

    public static List<TrayRegEntry> ReadAll()
    {
        var list = new List<TrayRegEntry>();
        using var root = Registry.CurrentUser.OpenSubKey(Root);
        if (root == null) return list;
        foreach (string name in root.GetSubKeyNames())
        {
            try
            {
                using var k = root.OpenSubKey(name);
                if (k == null) continue;
                string raw = k.GetValue("ExecutablePath") as string ?? "";
                if (raw.Length == 0) continue;
                object? promoted = k.GetValue("IsPromoted");
                object? uid = k.GetValue("UID");
                list.Add(new TrayRegEntry
                {
                    Key = name,
                    RawExe = raw,
                    ExePath = ResolvePath(raw),
                    Tooltip = k.GetValue("InitialTooltip") as string ?? "",
                    Uid = uid is int u ? unchecked((uint)u) : null,
                    IconGuid = k.GetValue("IconGuid") as string,
                    IsPromoted = promoted is int p ? p != 0 : null,
                    IconPng = k.GetValue("IconSnapshot") as byte[],
                });
            }
            catch { /* skip unreadable entries */ }
        }
        return list;
    }

    /// <summary>The id or GUID one record's icon was registered with.</summary>
    public static (uint? Uid, string? Guid) Identity(string key)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + key);
            if (k == null) return (null, null);
            return (k.GetValue("UID") is int u ? unchecked((uint)u) : null, k.GetValue("IconGuid") as string);
        }
        catch { return (null, null); }
    }

    public static bool Exists(string key)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + key);
            return k != null;
        }
        catch { return true; }   // could not look: do not conclude that it is gone
    }

    /// <summary>
    /// Switch one icon to "show in the tray" or to hidden. False if the value could not be written:
    /// <see cref="LastError"/> then says why, unless the record is simply gone.
    /// </summary>
    public static bool SetPromoted(string key, bool promoted)
    {
        _lastError = _lastReason = null;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + key, writable: true);
            if (k == null) return false;
            if (RefuseWrite?.Invoke(Root + "\\" + key) is { } refused) throw refused;
            k.SetValue("IsPromoted", promoted ? 1 : 0, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception ex)
        {
            _lastError = $"{ex.GetType().Name}: {ex.Message}";
            _lastReason = Reason(ex);
            return false;
        }
    }

    /// <summary>A registry write that failed, in a few plain words: "access denied", or Windows' own message.</summary>
    internal static string Reason(Exception ex)
    {
        if (ex is UnauthorizedAccessException or System.Security.SecurityException) return "access denied";
        string said = ex.Message.Trim().TrimEnd('.');
        return said.Length > 0 ? said : ex.GetType().Name;
    }

    /// <summary>"{KNOWNFOLDERID}\rest\app.exe" → full path. Paths without a GUID prefix are returned unchanged.</summary>
    public static string ResolvePath(string raw)
    {
        if (raw.Length < 38 || raw[0] != '{') return raw;
        int close = raw.IndexOf('}');
        if (close < 0 || !Guid.TryParse(raw.AsSpan(0, close + 1), out Guid id)) return raw;
        string? folder;
        lock (KnownFolders)
        {
            if (!KnownFolders.TryGetValue(id, out folder))
            {
                folder = null;
                if (Native.SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out IntPtr p) == 0)
                {
                    folder = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                }
                KnownFolders[id] = folder;
            }
        }
        return folder == null ? raw : folder.TrimEnd('\\') + raw[(close + 1)..];
    }

    public static string FileDescription(string exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return "";
        lock (Descriptions)
        {
            if (Descriptions.TryGetValue(exePath, out string? d)) return d;
            string desc = "";
            try
            {
                if (File.Exists(exePath))
                    desc = (FileVersionInfo.GetVersionInfo(exePath).FileDescription ?? "").Trim();
            }
            catch { }
            Descriptions[exePath] = desc;
            return desc;
        }
    }

    // Ignore only the version. Keep the package name, publisher, install location and path inside the app.
    [GeneratedRegex(@"\\WindowsApps\\[a-z0-9.-]+_(?<version>\d+\.\d+\.\d+\.\d+)_[a-z0-9]+_[^_\\]*_[a-z0-9]+\\" +
                    @"|\\app-(?<version>\d+\.\d+\.\d+(?:\.\d+)?)\\",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VersionFolder();

    internal static string? WithoutVersion(string path)
    {
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || path[1] != ':') return null;
        var version = VersionFolder().Match(path).Groups["version"];
        return version.Success ? path.Remove(version.Index, version.Length) : null;
    }

    /// <summary>Follow an app update before checking presence, hiding icons or learning how to click them.</summary>
    internal static bool Relink(AppConfig cfg, IReadOnlyList<TrayRegEntry> all)
    {
        bool changed = false;
        foreach (var item in cfg.AllItems)
        {
            if (WithoutVersion(item.ExePath) is not string path) continue;
            bool SameApp(TrayRegEntry e) => string.Equals(WithoutVersion(e.ExePath), path, StringComparison.OrdinalIgnoreCase);
            var next = all.FirstOrDefault(e => e.Key == item.RegKey);
            if (next == null || string.Equals(next.ExePath, item.ExePath, StringComparison.OrdinalIgnoreCase))
            {
                // Explorer may keep many old records. Only replace a missing program with one unambiguous icon.
                if (File.Exists(item.ExePath)) continue;
                var matches = all.Where(e => SameApp(e) && File.Exists(e.ExePath) &&
                    string.Equals(e.Title, item.Title, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
                if (matches.Count != 1 || cfg.FolderOf(matches[0].Key) != null) continue;
                next = matches[0];
            }
            else if (!SameApp(next) || !File.Exists(next.ExePath)) continue;

            item.RegKey = next.Key;
            item.ExePath = next.ExePath;
            item.Title = next.Title;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Every record that stands for the item's icon: its own, the ones for the same program with the same
    /// name, and the ones for the same program with the same icon id (Explorer starts a new record when the
    /// program's path is spelled differently, and the tooltip it stored may differ too).
    /// </summary>
    public static IEnumerable<TrayRegEntry> Siblings(IEnumerable<TrayRegEntry> all, FolderItem item)
    {
        var list = all as IReadOnlyCollection<TrayRegEntry> ?? all.ToList();
        var own = list.FirstOrDefault(e => e.Key == item.RegKey);
        return list.Where(e => e.Key == item.RegKey ||
                               (string.Equals(e.ExePath, item.ExePath, StringComparison.OrdinalIgnoreCase) &&
                                (string.Equals(e.Title, item.Title, StringComparison.OrdinalIgnoreCase) ||
                                 (own != null && SameIcon(e, own)))));
    }

    private static bool SameIcon(TrayRegEntry a, TrayRegEntry b)
    {
        bool aGuid = !string.IsNullOrEmpty(a.IconGuid), bGuid = !string.IsNullOrEmpty(b.IconGuid);
        if (aGuid || bGuid) return aGuid && bGuid && string.Equals(a.IconGuid, b.IconGuid, StringComparison.OrdinalIgnoreCase);
        return a.Uid != null && a.Uid == b.Uid;
    }
}

internal static class ProcessSnapshot
{
    /// <summary>Process ids by full image path, for every process whose path can be learned.</summary>
    public static Dictionary<string, List<uint>> PidsByPath()
    {
        var map = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                string? path = Native.ProcessPath((uint)p.Id);
                if (path == null) continue;
                if (!map.TryGetValue(path, out var list)) map[path] = list = new List<uint>();
                list.Add((uint)p.Id);
            }
            catch { }
            finally { p.Dispose(); }
        }
        return map;
    }

    /// <summary>Full image paths of every running process whose path can be learned.</summary>
    public static HashSet<string> RunningPaths() =>
        new(PidsByPath().Keys, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Asks Explorer where a registry entry's icon is right now. An icon is registered as (owner window, id) or by
/// GUID; the registry keeps the id or GUID, and the owner window is one of the app's own windows, so trying the
/// app's windows finds it. This is exact, where tooltips are not: several apps show no tooltip at all, and
/// others show status text ("You are safe", "DL speed: 0 B/s") that names nothing.
/// </summary>
internal static class IconLocator
{
    // the window that answered for an entry last time; an app keeps its icon on one window while it runs
    private static readonly Dictionary<string, IntPtr> Owners = new();

    /// <summary>
    /// The folder items whose icon Explorer has at this moment, in the tray or behind its ^ arrow. An app that is
    /// not running has none, and neither has one that runs in the background without its icon (as a service
    /// does): to the user both are closed.
    /// </summary>
    public static HashSet<FolderItem> Present(IEnumerable<FolderItem> items, IReadOnlyList<TrayRegEntry> all)
    {
        var list = items.ToList();
        var paths = list.Select(i => i.ExePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keys = PresentKeys(all.Where(e => paths.Contains(e.ExePath)).ToList());
        return list.Where(i => TrayRegistry.Siblings(all, i).Any(e => keys.Contains(e.Key))).ToHashSet();
    }

    /// <summary>
    /// The records whose icon exists at this moment, in the tray or behind its ^ arrow. Two ways of knowing are
    /// put together. Explorer answers for the id a record names (<see cref="Locate"/>). That misses an icon
    /// whose id changes with every start of its program, and one on a window that listing the program's
    /// windows does not turn up. For the programs that told us about their icons (TrayChannels),
    /// window and id are known from them. Pass every record of the programs in question.
    /// </summary>
    public static HashSet<string> PresentKeys(IReadOnlyList<TrayRegEntry> entries)
    {
        var keys = Locate(entries).Keys.ToHashSet();
        foreach (var program in entries.Where(e => string.IsNullOrEmpty(e.IconGuid))
                                       .GroupBy(e => e.ExePath, StringComparer.OrdinalIgnoreCase))
        {
            if (program.All(e => keys.Contains(e.Key))) continue;
            foreach (uint id in TrayChannels.IconIds(program.Key))
            {
                // The record with that very id. If no record has it, the id is a new one each time the program
                // starts, and the icon belongs to one of the program's records that are still unaccounted for.
                var named = program.Where(e => e.Uid == id).ToList();
                keys.UnionWith((named.Count > 0 ? named : program.Where(e => !keys.Contains(e.Key)).ToList()).Select(e => e.Key));
            }
        }
        return keys;
    }

    /// <summary>Screen rectangle per registry key, for the entries Explorer has a live icon for.</summary>
    public static Dictionary<string, Native.RECT> Locate(IReadOnlyList<TrayRegEntry> entries)
    {
        var found = new Dictionary<string, Native.RECT>();
        Dictionary<string, List<uint>>? pids = null;
        Dictionary<uint, List<IntPtr>>? windows = null;
        foreach (var e in entries)
        {
            try
            {
                if (!string.IsNullOrEmpty(e.IconGuid))
                {
                    if (Guid.TryParse(e.IconGuid, out Guid g) && Native.IconRect(IntPtr.Zero, 0, g, out var byGuid))
                        found[e.Key] = byGuid;
                    continue;
                }
                if (e.Uid is not uint uid) continue;
                // Explorer's own icons hang on Explorer's hundreds of windows, and nobody groups those
                if (string.Equals(Path.GetFileName(e.ExePath), "explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;

                IntPtr known;
                lock (Owners) Owners.TryGetValue(e.Key, out known);
                if (known != IntPtr.Zero && Native.IsWindow(known) && Native.IconRect(known, uid, Guid.Empty, out var again))
                {
                    found[e.Key] = again;
                    continue;
                }

                pids ??= ProcessSnapshot.PidsByPath();
                if (!pids.TryGetValue(e.ExePath, out var owners)) continue;
                windows ??= Native.WindowsByProcess();
                foreach (uint pid in owners)
                {
                    if (!windows.TryGetValue(pid, out var list)) continue;
                    foreach (IntPtr h in list)
                    {
                        if (!Native.IconRect(h, uid, Guid.Empty, out var rect)) continue;
                        found[e.Key] = rect;
                        lock (Owners) Owners[e.Key] = h;
                        break;
                    }
                    if (found.ContainsKey(e.Key)) break;
                }
            }
            catch { /* one odd entry must not spoil the rest */ }
        }
        return found;
    }
}
