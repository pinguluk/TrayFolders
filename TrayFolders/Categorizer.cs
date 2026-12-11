using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TrayFolders;

internal sealed class GroupProposal
{
    public required string Folder { get; init; }
    /// <summary>The folder the icons are added to, when one of the user's folders already fits; null for a new folder.</summary>
    public Folder? Target { get; init; }
    public List<TrayRegEntry> Icons { get; } = new();
}

internal sealed class GroupPlan
{
    public List<GroupProposal> Folders { get; } = new();
    /// <summary>Icons that stay in the tray: nothing to pair them with, or they are controls that belong there.</summary>
    public List<TrayRegEntry> Left { get; } = new();
}

/// <summary>
/// Sorts tray icons into folders by kind of app. Works offline from a table of well-known app names:
/// nothing about the user's apps leaves the machine, and the result is the same every time.
/// </summary>
internal static partial class Categorizer
{
    public const string Other = "Other";

    // Checked in this order, first hit wins. A plain keyword matches at the start of a word ("steam" also finds
    // "steamwebhelper"); "=word" must be a whole word; "*text" may sit anywhere ("*vpn" finds "nordvpn").
    private static readonly (string Name, string[] Keys)[] Rules =
    {
        ("Security", new[] { "bitdefender", "bdagent", "defender", "windows security", "malwarebytes", "kaspersky", "avast",
            "=avg", "=eset", "norton", "mcafee", "sophos", "avira", "1password", "bitwarden", "keepass", "lastpass",
            "dashlane", "nordpass", "proton pass", "yubikey", "authy" }),
        ("AI", new[] { "claude", "anthropic", "chatgpt", "openai", "codex", "ollama", "copilot", "lm studio", "lmstudio",
            "=gemini", "perplexity", "gpt4all", "=msty", "pinokio" }),
        ("Chat", new[] { "whatsapp", "discord", "telegram", "=slack", "=teams", "msteams", "=signal", "skype", "=zoom",
            "messenger", "viber", "=element", "wechat", "thunderbird", "outlook", "mailbird", "mattermost", "guilded",
            "teamspeak", "mumble" }),
        ("Games", new[] { "steam", "=valve", "epic games", "epicgames", "battle.net", "battlenet", "blizzard", "=ea",
            "electronic arts", "eadesktop", "=origin", "ubisoft", "uplay", "gog galaxy", "goggalaxy", "=riot", "riot client",
            "riotclient", "xbox", "rockstar", "playnite", "overwolf", "=medal", "bluestacks", "ldplayer", "noxplayer",
            "memu" }),
        ("Remote access", new[] { "anydesk", "rustdesk", "teamviewer", "parsec", "=apollo", "=sunshine", "moonlight",
            "nomachine", "nxrunner", "remote desktop", "chrome remote", "*vnc", "splashtop", "remotepc", "dwservice",
            "screenconnect" }),
        ("Network", new[] { "cloudflare", "=warp", "tailscale", "zerotier", "*vpn", "wireguard", "mullvad", "surfshark",
            "windscribe", "globalprotect", "glasswire", "netlimiter", "connectify", "hotspot", "qbittorrent", "bittorrent",
            "*torrent", "transmission", "deluge", "download manager", "jdownloader", "netbird", "hamachi", "radmin" }),
        ("Screenshots", new[] { "lightshot", "flameshot", "sharex", "greenshot", "snagit", "screenpresso", "gyazo",
            "screentogif", "screenshot", "snipping", "=obs", "obs studio", "obs64", "screen recorder", "picpick", "monosnap" }),
        ("Cloud", new[] { "onedrive", "dropbox", "google drive", "googledrivefs", "drivefs", "=filen", "megasync", "=mega",
            "nextcloud", "owncloud", "syncthing", "icloud", "pcloud", "backblaze", "creative cloud", "resilio",
            "proton drive", "synology drive" }),
        ("Dev tools", new[] { "docker", "=wsl", "ddev", "github", "gitbutler", "gitkraken", "sourcetree", "jetbrains",
            "xampp", "laragon", "wampserver", "http toolkit", "httptoolkit", "postman", "ngrok", "vmware", "virtualbox",
            "hyper-v", "=expo", "browserstack", "pgadmin", "mysql", "mongodb", "redis", "podman", "rancher",
            "android studio", "visual studio" }),
        ("Media", new[] { "spotify", "=vlc", "itunes", "apple music", "musicbee", "foobar", "=aimp", "=tidal", "deezer",
            "=plex", "jellyfin", "=kodi", "youtube music", "eartrumpet", "soundswitch", "audioswitch" }),
        ("Desktop tools", new[] { "f.lux", "=flux", "wallpaper", "rainmeter", "translucenttb", "powertoys", "big stretch",
            "bigstretch", "displayfusion", "desktopok", "=everything", "voidtools", "=ditto", "clipboard", "autohotkey",
            "compactgui", "windhawk", "startallback", "explorerpatcher", "sharpkeys", "fancyzones", "espanso", "caffeine",
            "nilesoft", "quicklook", "listary", "flow launcher", "launchy" }),
        ("Hardware", new[] { "razer", "synapse", "icue", "corsair", "logitech", "lghub", "g hub", "steelseries", "armoury",
            "asus", "=aura", "gigabyte", "=msi", "afterburner", "rivatuner", "rtss", "nvidia", "geforce", "=amd", "radeon",
            "=intel", "realtek", "nahimic", "dolby", "sound blaster", "battery", "acpower", "ac power", "hwinfo",
            "hwmonitor", "core temp", "coretemp", "cpu-z", "speedfan", "fan control", "fancontrol", "=dell", "lenovo",
            "synaptics", "wacom", "bluetooth", "thunderbolt", "nzxt", "elgato", "stream deck", "streamdeck",
            "voicemeeter", "equalizer apo", "=sonar", "hyperx", "ngenuity", "roccat", "wooting", "displaylink",
            "twinkle tray", "monitorian" }),
    };

    // Icons that are little controls or read-outs in their own right: tucking them into a folder defeats them.
    private static readonly string[] LeaveAlone =
        { "virtual desktop", "virtualdesktop", "trafficmonitor", "netspeedmonitor", "taskbarx" };

    private static readonly Dictionary<string, string> AppText = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")] private static partial Regex CamelBoundary();

    /// <summary>Lower-cased text plus a copy with CamelCase split into words ("AcPowerNotification" → "ac power notification").</summary>
    private static string Hay(string text) =>
        " " + text.ToLowerInvariant() + " " + CamelBoundary().Replace(text, " ").ToLowerInvariant() + " ";

    /// <summary>What the executable says about itself: file name, its two parent folders, description, product, company.</summary>
    private static string IdentityText(string exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return "";
        lock (AppText)
        {
            if (AppText.TryGetValue(exePath, out string? cached)) return cached;
            var parts = new List<string> { Path.GetFileNameWithoutExtension(exePath) };
            try
            {
                string? dir = Path.GetDirectoryName(exePath);
                for (int i = 0; i < 2 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir))
                    parts.Add(Path.GetFileName(dir));
                if (File.Exists(exePath))
                {
                    var v = FileVersionInfo.GetVersionInfo(exePath);
                    parts.Add(v.FileDescription ?? "");
                    parts.Add(v.ProductName ?? "");
                    parts.Add(v.CompanyName ?? "");
                }
            }
            catch { /* unreadable exe: the name alone has to do */ }
            return AppText[exePath] = string.Join(" | ", parts.Where(p => p.Length > 0));
        }
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c);

    private static bool Hit(string hay, string key)
    {
        bool whole = key[0] == '=', anywhere = key[0] == '*';
        string k = whole || anywhere ? key[1..] : key;
        for (int i = hay.IndexOf(k, StringComparison.Ordinal); i >= 0; i = hay.IndexOf(k, i + 1, StringComparison.Ordinal))
        {
            if (anywhere) return true;
            if (i > 0 && IsWordChar(hay[i - 1])) continue;
            if (whole && i + k.Length < hay.Length && IsWordChar(hay[i + k.Length])) continue;
            return true;
        }
        return false;
    }

    private static string? Match(string hay)
    {
        foreach (var (name, keys) in Rules)
            if (keys.Any(k => Hit(hay, k))) return name;
        return null;
    }

    public static bool ShouldLeaveAlone(TrayRegEntry e)
    {
        // icons Explorer itself puts in the tray (eject, system status) have no app of their own to sort by
        if (string.Equals(Path.GetFileName(e.ExePath), "explorer.exe", StringComparison.OrdinalIgnoreCase)) return true;
        string hay = Hay(IdentityText(e.ExePath) + " | " + e.Title);
        return LeaveAlone.Any(k => hay.Contains(k, StringComparison.Ordinal));
    }

    /// <summary>The category for an icon, or null when the app is not one we know.</summary>
    public static string? CategoryOf(TrayRegEntry e) => CategoryOf(e.ExePath, e.Title, e.Tooltip);

    public static string? CategoryOf(string exePath, string title, string tooltip = "") =>
        // what the app says about itself counts first; the tooltip can be chatty ("Everything is up to date")
        Match(Hay(IdentityText(exePath))) ?? Match(Hay(title + " | " + Matcher.FirstLine(tooltip)));

    /// <summary>"Screenshot" and "screenshots" are the same folder name.</summary>
    private static string NameKey(string name)
    {
        string n = name.Trim().ToLowerInvariant();
        return n.Length > 3 && n.EndsWith('s') ? n[..^1] : n;
    }

    /// <summary>The user's own folder for a category, if they have one.</summary>
    private static Folder? HomeFor(string category, IReadOnlyList<Folder> folders)
    {
        // a folder named after the category ...
        var named = folders.FirstOrDefault(f => NameKey(f.Name) == NameKey(category));
        if (named != null || category == Other) return named;
        // ... or one they filled mostly with this kind of app, whatever they called it
        return folders
            .Select(f => (Folder: f, Hits: f.Items.Count(i => CategoryOf(i.ExePath, i.Title) == category)))
            .Where(x => x.Hits * 2 > x.Folder.Items.Count)
            .OrderByDescending(x => x.Hits)
            .Select(x => x.Folder)
            .FirstOrDefault();
    }

    /// <summary>
    /// Propose folders for the given icons. A new folder is only made for two or more icons;
    /// a folder the user already keeps for that kind of app takes any number.
    /// </summary>
    public static GroupPlan Plan(IEnumerable<TrayRegEntry> icons, IReadOnlyList<Folder> folders)
    {
        var plan = new GroupPlan();
        var byCategory = new Dictionary<string, List<TrayRegEntry>>();
        foreach (var e in icons)
        {
            if (ShouldLeaveAlone(e)) { plan.Left.Add(e); continue; }
            string cat = CategoryOf(e) ?? Other;
            if (!byCategory.TryGetValue(cat, out var list)) byCategory[cat] = list = new List<TrayRegEntry>();
            list.Add(e);
        }
        foreach (string cat in Rules.Select(r => r.Name).Append(Other))
        {
            if (!byCategory.TryGetValue(cat, out var list)) continue;
            var home = HomeFor(cat, folders);
            if (home == null && list.Count < 2) { plan.Left.AddRange(list); continue; }
            var p = home == null ? null : plan.Folders.FirstOrDefault(x => x.Target == home);
            if (p == null) plan.Folders.Add(p = new GroupProposal { Folder = home?.Name ?? cat, Target = home });
            p.Icons.AddRange(list);
        }
        return plan;
    }
}
