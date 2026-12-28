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
/// Sorts tray icons into folders by kind of app. Works from a table of well-known app names that is on this PC:
/// nothing about the user's apps leaves the machine, and the result is the same every time.
/// </summary>
internal static partial class Categorizer
{
    public const string Other = "Other";

    // The table itself is in categories.json (see Categories): checked in order, first hit wins. A plain keyword
    // matches at the start of a word ("steam" also finds "steamwebhelper"); "=word" must be a whole word;
    // "*text" may sit anywhere ("*vpn" finds "nordvpn").
    private static IReadOnlyList<(string Name, string[] Keys)> Rules => Categories.Current.Rules;

    // Icons that are little controls or read-outs in their own right: tucking them into a folder defeats them.
    private static string[] LeaveAlone => Categories.Current.LeaveAlone;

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

    /// <summary>
    /// Antivirus and endpoint protection, by product name. The app keeps its hands off their icons: Auto-group
    /// leaves them in the tray, an icon of theirs that the user puts in a folder is never hidden from the tray,
    /// and their programs are never sent a message (see <see cref="TrayChannels.Askable"/>).
    ///
    /// The names are fixed here on purpose: neither the user's own category list nor a downloaded one can take
    /// one out. The list only says which icons are left alone. The app never looks whether such a program is
    /// installed or running, and does nothing differently when one is.
    ///
    /// Matched like the category keywords: a plain keyword at the start of a word, "=word" as a whole word.
    /// So "eset" does not find "preset", and "=avg" does not find "avgas".
    /// </summary>
    private static readonly string[] SecuritySoftware =
    {
        "bitdefender", "bdagent", "defender", "windows security", "malwarebytes", "kaspersky", "avast", "=avg",
        "=eset", "norton", "mcafee", "sophos", "avira",
    };

    /// <summary>
    /// Is this the icon of security software? Goes by what the program says about itself (file name, its two
    /// parent folders, description, product, company) and by the icon's title.
    /// </summary>
    public static bool IsSecuritySoftware(string exePath, string title = "")
    {
        string hay = Hay(IdentityText(exePath) + " | " + title);
        return SecuritySoftware.Any(k => Hit(hay, k));
    }

    public static bool IsSecuritySoftware(TrayRegEntry e) => IsSecuritySoftware(e.ExePath, e.Title);

    public static bool IsSecuritySoftware(FolderItem item) => IsSecuritySoftware(item.ExePath, item.Title);

    public static bool ShouldLeaveAlone(TrayRegEntry e)
    {
        // icons Explorer itself puts in the tray (eject, system status) have no app of their own to sort by
        if (string.Equals(Path.GetFileName(e.ExePath), "explorer.exe", StringComparison.OrdinalIgnoreCase)) return true;
        // security software stays where it is, whatever the lists say
        if (IsSecuritySoftware(e)) return true;
        string hay = Hay(IdentityText(e.ExePath) + " | " + e.Title);
        // a plain keyword may sit anywhere here; "=word" must be a whole word, as in the categories
        return LeaveAlone.Any(k => k[0] is '=' or '*' ? Hit(hay, k) : hay.Contains(k, StringComparison.Ordinal));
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

    /// <summary>Category names are the same whatever their upper and lower case ("games" and "Games").</summary>
    private static bool SameCategory(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The user's own folder for a category, if they have one.</summary>
    private static Folder? HomeFor(string category, IReadOnlyList<Folder> folders)
    {
        // a folder named after the category ...
        var named = folders.FirstOrDefault(f => NameKey(f.Name) == NameKey(category));
        if (named != null || SameCategory(category, Other)) return named;
        // ... or one they filled mostly with this kind of app, whatever they called it
        return folders
            .Select(f => (Folder: f, Hits: f.Items.Count(i => SameCategory(CategoryOf(i.ExePath, i.Title), category))))
            .Where(x => x.Hits * 2 > x.Folder.Items.Count)
            .OrderByDescending(x => x.Hits)
            .Select(x => x.Folder)
            .FirstOrDefault();
    }

    /// <summary>
    /// Propose folders for the given icons: each kind of app goes into the folder the user already keeps for it,
    /// or else into a new folder named after it, even when it is the only icon of its kind. A new folder for one
    /// icon shows that icon itself in the tray until a second one joins (see <see cref="Folder.ShowSingleIcon"/>).
    /// Icons to leave alone stay where they are.
    /// </summary>
    public static GroupPlan Plan(IEnumerable<TrayRegEntry> icons, IReadOnlyList<Folder> folders)
    {
        Categories.Reload();   // the user may have edited their own list since last time
        var plan = new GroupPlan();
        // "games" in the user's own list and the built-in "Games" are one category; the first spelling is kept
        var byCategory = new Dictionary<string, List<TrayRegEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in icons)
        {
            if (ShouldLeaveAlone(e)) { plan.Left.Add(e); continue; }
            string cat = CategoryOf(e) ?? Other;
            if (!byCategory.TryGetValue(cat, out var list)) byCategory[cat] = list = new List<TrayRegEntry>();
            list.Add(e);
        }
        // the user's own list may name a category the built-in one has too
        foreach (string cat in Rules.Select(r => r.Name).Append(Other).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!byCategory.TryGetValue(cat, out var list)) continue;
            var home = HomeFor(cat, folders);
            var p = home == null ? null : plan.Folders.FirstOrDefault(x => x.Target == home);
            if (p == null) plan.Folders.Add(p = new GroupProposal { Folder = home?.Name ?? cat, Target = home });
            p.Icons.AddRange(list);
        }
        return plan;
    }
}
