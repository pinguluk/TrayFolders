using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace TrayFolders;

/// <summary>The shape of categories.json (the built-in list, a downloaded one, and the user's own).</summary>
internal sealed class CategoryFile
{
    public int Version { get; set; } = 1;
    /// <summary>The day the list was last changed, as yyyy-MM-dd. The newer of two lists wins.</summary>
    public string Updated { get; set; } = "";
    public List<CategoryDef> Categories { get; set; } = new();
    public List<string> LeaveAlone { get; set; } = new();
}

internal sealed class CategoryDef
{
    public string Name { get; set; } = "";
    public List<string> Apps { get; set; } = new();
}

/// <summary>
/// Where Auto-group's table of app names comes from. There is one list, categories.json in the project's
/// repository. A copy is built into the app; a newer copy can be fetched from GitHub when the user asks for
/// it. On top of that the user can keep a list of their own, which is checked first.
/// </summary>
internal static class Categories
{
    public sealed record Table(IReadOnlyList<(string Name, string[] Keys)> Rules, string[] LeaveAlone,
                               string Updated, bool Downloaded, int Names, int OwnNames, string? OwnProblem);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly object Gate = new();
    private static Table? _current;

    /// <summary>The copy fetched from GitHub.</summary>
    public static string DownloadedPath => Path.Combine(AppConfig.Dir, "categories.json");
    /// <summary>The user's own additions.</summary>
    public static string OwnPath => Path.Combine(AppConfig.Dir, "my-categories.json");

    public static Table Current
    {
        get { lock (Gate) return _current ??= Load(); }
    }

    /// <summary>Read the files again (the user edited theirs, or a new list was fetched).</summary>
    public static Table Reload()
    {
        lock (Gate) return _current = Load();
    }

    private static CategoryFile? Parse(string json)
    {
        try { return JsonSerializer.Deserialize<CategoryFile>(json, Json); }
        catch { return null; }
    }

    /// <summary>Keywords as the matcher needs them: lower case, at least two characters after the "=" or "*".</summary>
    private static string[] Clean(IEnumerable<string>? keys) =>
        (keys ?? Enumerable.Empty<string>())
            .Select(k => (k ?? "").Trim().ToLowerInvariant())
            .Where(k => k.TrimStart('=', '*').Length >= 2 && (k[0] is not ('=' or '*') || k.Length >= 3))
            .Distinct().ToArray();

    private static List<(string Name, string[] Keys)> Rules(CategoryFile file) =>
        file.Categories.Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .Select(c => (c.Name.Trim(), Clean(c.Apps)))
            .Where(c => c.Item2.Length > 0).ToList();

    /// <summary>Is this a list the app can use? (Checked before a fetched file replaces anything.)</summary>
    private static bool Usable(CategoryFile? file) =>
        file != null && file.Version == 1 && Rules(file) is { Count: >= 3 and <= 200 } rules &&
        rules.Sum(r => r.Keys.Length) is >= 20 and <= 20000 && rules.All(r => r.Name.Length <= 40);

    private static CategoryFile BuiltIn()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("categories.json");
        if (stream == null) return new CategoryFile();
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd()) ?? new CategoryFile();
    }

    private static Table Load()
    {
        var list = BuiltIn();
        bool downloaded = false;
        try
        {
            if (File.Exists(DownloadedPath) && Parse(File.ReadAllText(DownloadedPath)) is { } fetched && Usable(fetched) &&
                string.CompareOrdinal(fetched.Updated, list.Updated) > 0)
            {
                list = fetched;
                downloaded = true;
            }
        }
        catch { /* unreadable: the built-in list is still there */ }

        var rules = Rules(list);
        var leave = Clean(list.LeaveAlone).ToList();
        int names = rules.Sum(r => r.Keys.Length), ownNames = 0;
        string? problem = null;
        try
        {
            if (File.Exists(OwnPath))
            {
                var own = Parse(File.ReadAllText(OwnPath));
                if (own == null) problem = "it is not valid JSON";
                else
                {
                    var mine = Rules(own);
                    ownNames = mine.Sum(r => r.Keys.Length);
                    rules.InsertRange(0, mine);   // first hit wins: the user's own list is asked first
                    leave.AddRange(Clean(own.LeaveAlone));
                }
            }
        }
        catch (Exception ex) { problem = ex.Message; }
        return new Table(rules, leave.Distinct().ToArray(), list.Updated, downloaded, names, ownNames, problem);
    }

    /// <summary>Make the user's own file if there is none yet, with the rules explained in it.</summary>
    public static void EnsureOwnFile()
    {
        if (File.Exists(OwnPath)) return;
        Directory.CreateDirectory(AppConfig.Dir);
        File.WriteAllText(OwnPath, """
            // Your own app categories for Tray Folders' Auto-group. They are checked before the built-in list.
            //
            // A plain keyword matches at the start of a word ("steam" also finds "steamwebhelper"),
            // "=word" must be a whole word, "*text" may sit anywhere ("*vpn" finds "nordvpn").
            // Keywords are compared with what the program says about itself (file name, its two parent folders,
            // description, product, company) and then with the icon's title. Upper and lower case do not matter.
            //
            // A category named like a built-in one ("Games") adds to it; any other name makes a new kind of folder.
            // "leaveAlone" lists icons Auto-group should never put in a folder.
            // Save the file, then press Auto-group: it is read again each time.
            {
              "categories": [
                // { "name": "Games", "apps": ["my game launcher"] },
                // { "name": "Work", "apps": ["=acme", "timesheet"] }
              ],
              "leaveAlone": []
            }

            """.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
    }

    private static readonly HttpClient Http = MakeClient();

    private static HttpClient MakeClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TrayFolders/" + AppInfo.Version);
        return http;
    }

    /// <summary>
    /// Only the off-screen tests set this: what a request to GitHub answers, without going online. The two
    /// buttons that go online (<see cref="UpdateFromGitHub"/>, <see cref="CheckForUpdate"/>) ask through it.
    /// </summary>
    internal static Func<string, Task<string>>? FetchOverride = null;

    private static Task<string> Fetch(string url) => FetchOverride?.Invoke(url) ?? Http.GetStringAsync(url);

    /// <summary>Said when GitHub could not be reached at all: no connection, or no answer in time.</summary>
    internal const string Unreachable = "Could not reach GitHub. Check the connection and try again.";

    /// <summary>
    /// What a request to GitHub that failed is told as: in plain words, not the text of the error. The error
    /// itself goes to the troubleshooting log, when that is on.
    /// </summary>
    internal static string Failed(string what, Exception ex)
    {
        if (Log.On) Log.Write($"{what} failed: {ex.GetType().Name}: {ex.Message}" + (ex.InnerException is { } inner ? $" ({inner.Message})" : ""));
        return ex switch
        {
            HttpRequestException { StatusCode: { } code } =>
                $"GitHub could not answer right now (error {(int)code}). Try again later.",
            HttpRequestException or TaskCanceledException or TimeoutException or IOException => Unreachable,
            _ => "GitHub's answer could not be read. Try again later.",
        };
    }

    /// <summary>
    /// Fetch the list from the project's repository (<see cref="AppInfo.CategoriesUrl"/>). Only the request
    /// for that one file goes out; nothing about this PC or its apps is sent. Returns what to tell the user.
    /// </summary>
    public static async Task<string> UpdateFromGitHub()
    {
        string text;
        try { text = await Fetch(AppInfo.CategoriesUrl); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return "The list was not found on GitHub, so the one you have stays in use.";
        }
        catch (Exception ex) { return Failed("Fetching the category list", ex); }
        if (text.Length > 1_000_000) return "The list on GitHub is unexpectedly large, so it was not used.";
        var fetched = Parse(text);
        if (!Usable(fetched)) return "The list on GitHub could not be read, so the one you have stays in use.";

        var now = Current;
        if (string.CompareOrdinal(fetched!.Updated, now.Updated) <= 0)
            return $"You already have the latest list (from {now.Updated}).";
        try
        {
            Directory.CreateDirectory(AppConfig.Dir);
            File.WriteAllText(DownloadedPath, text);
        }
        catch (Exception ex)
        {
            if (Log.On) Log.Write($"Saving the category list to {DownloadedPath} failed: {ex.GetType().Name}: {ex.Message}");
            return $"The newer list could not be saved in {AppConfig.Dir}, so the one you have stays in use.";
        }
        var table = Reload();
        return $"Updated: the list from {table.Updated} is now in use ({table.Rules.Count} categories, {table.Names} app names).";
    }

    /// <summary>
    /// Ask GitHub for the number of the newest release (<see cref="AppInfo.LatestReleaseApi"/>). Nothing is
    /// downloaded. Returns what to tell the user, and whether there is a newer one.
    /// </summary>
    public static async Task<(string Text, bool Newer)> CheckForUpdate()
    {
        try
        {
            using var doc = JsonDocument.Parse(await Fetch(AppInfo.LatestReleaseApi));
            string tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!System.Version.TryParse(tag.TrimStart('v', 'V').Split('-')[0], out var latest))
                return ($"The newest release is “{tag}”.", false);
            System.Version.TryParse(AppInfo.Version.Split('-')[0], out var mine);
            return mine != null && latest <= mine
                ? ($"You have the newest version ({AppInfo.Version}).", false)
                : ($"Version {latest} is available (you have {AppInfo.Version}).", true);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return ($"No release has been published yet. You have version {AppInfo.Version}.", false);
        }
        catch (Exception ex) { return (Failed("Asking for the newest release", ex), false); }
    }
}

/// <summary>What the app knows about itself.</summary>
internal static class AppInfo
{
    public const string Repo = "pinguluk/TrayFolders";
    public const string RepoUrl = "https://github.com/" + Repo;
    public const string ReleasesUrl = RepoUrl + "/releases/latest";
    public const string IssuesUrl = RepoUrl + "/issues";
    public const string TroubleshootingUrl = RepoUrl + "/blob/main/docs/troubleshooting.md#antivirus";
    public const string CategoriesPage = RepoUrl + "/blob/main/TrayFolders/categories.json";
    public const string CategoriesUrl = "https://raw.githubusercontent.com/" + Repo + "/main/TrayFolders/categories.json";
    public const string LatestReleaseApi = "https://api.github.com/repos/" + Repo + "/releases/latest";

    public static string Version { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0";

    private static string WindowsBuild
    {
        get
        {
            var version = Environment.OSVersion.Version;
            string windows = version.Build >= 22000 ? "Windows 11" : "Windows " + version.Major;
            return $"{windows} (build {version.Build}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})";
        }
    }
    internal static string Details(int scale) => $"Tray Folders {Version} · {WindowsBuild} · {scale}%";

    // Field IDs match the issue forms in .github/ISSUE_TEMPLATE. Never include log contents or tray data.
    internal static string ReportUrl(bool feedback, bool details, int scale)
    {
        string form = feedback ? "feature_request.yml" : "bug_report.yml";
        string url = IssuesUrl + "/new?template=" + form;
        if (!details) return url;
        if (feedback) return url + "&idea=" + Uri.EscapeDataString("\n\n" + Details(scale));
        return url + "&version=" + Uri.EscapeDataString(Version) + "&windows=" + Uri.EscapeDataString(WindowsBuild)
                   + "&display=" + Uri.EscapeDataString($"{scale}%");
    }

    /// <summary>Open a web page or a file with the program Windows uses for it.</summary>
    public static void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch { }
    }
}
