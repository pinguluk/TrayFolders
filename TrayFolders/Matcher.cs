using System.Text.RegularExpressions;

namespace TrayFolders;

/// <summary>
/// Pairs live tray buttons (which only expose a tooltip and pixels) with Explorer's registry entries
/// (which carry the identity: exe path, first-seen tooltip, icon snapshot).
/// </summary>
internal static partial class Matcher
{
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex(@"\d+([.,:]\d+)*")] private static partial Regex Digits();
    [GeneratedRegex(@"[\p{L}\p{N}]{4,}")] private static partial Regex Words();

    private static readonly Dictionary<string, byte[]?> SnapshotPixels = new();

    public static string FirstLine(string s)
    {
        foreach (string line in s.Split('\n'))
        {
            string t = line.Trim();
            if (t.Length > 0) return t;
        }
        return "";
    }

    public static string Norm(string s) =>
        Whitespace().Replace(s.Replace('…', ' '), " ").Trim().ToLowerInvariant();

    /// <summary>Tooltip with every number replaced, so "DL 12.3 KB/s" and "DL 0 B/s" compare equal.</summary>
    public static string Pattern(string s) => Digits().Replace(Norm(s), "#");

    private static int NameScore(TrayButton b, TrayRegEntry e, AppConfig cfg)
    {
        string n = Norm(b.Name);
        if (n.Length == 0) return 0;
        string pattern = Pattern(b.Name);
        if (cfg.Knows(e.Key, pattern)) return 95;

        string t = Norm(e.Tooltip);
        string nFirst = Norm(FirstLine(b.Name));
        if (t.Length > 0)
        {
            if (n == t) return 100;
            string tFirst = Norm(FirstLine(e.Tooltip));
            if (nFirst.Length > 0 && nFirst == tFirst) return 92;
            if (pattern == Pattern(e.Tooltip)) return 90;
            if (Math.Min(n.Length, t.Length) >= 4 && (n.StartsWith(t) || t.StartsWith(n))) return 80;
        }

        string exeBase = Path.GetFileNameWithoutExtension(e.ExePath).ToLowerInvariant();
        string desc = TrayRegistry.FileDescription(e.ExePath).ToLowerInvariant();
        if (exeBase.Length >= 4 && n.Contains(exeBase)) return 65;
        if (desc.Length >= 4 && (n.Contains(desc) || (nFirst.Length >= 4 && desc.Contains(nFirst)))) return 65;

        var words = Words().Matches(n).Select(m => m.Value).ToHashSet();
        if (words.Count > 0)
        {
            string hay = t + " " + desc + " " + exeBase;
            if (Words().Matches(hay).Any(m => words.Contains(m.Value))) return 45;
        }
        return 0;
    }

    private static byte[]? EntryPixels(TrayRegEntry e, int size)
    {
        if (e.IconPng == null) return null;
        string key = $"{e.Key}:{e.IconPng.Length}:{size}";
        lock (SnapshotPixels)
        {
            if (SnapshotPixels.TryGetValue(key, out var cached)) return cached;
        }
        var bmp = Gfx.DecodePng(e.IconPng);
        byte[]? px = bmp == null ? null : Gfx.ToBgra(bmp, size);
        lock (SnapshotPixels) SnapshotPixels[key] = px;
        return px;
    }

    /// <summary>Mean absolute colour difference over the snapshot's opaque pixels; -1 when not comparable.</summary>
    private static double PixelDiff(byte[] shot, byte[] snap)
    {
        if (shot.Length != snap.Length) return -1;
        long sum = 0;
        int n = 0;
        for (int i = 0; i < snap.Length; i += 4)
        {
            if (snap[i + 3] < 250) continue;
            sum += Math.Abs(shot[i] - snap[i]) + Math.Abs(shot[i + 1] - snap[i + 1]) + Math.Abs(shot[i + 2] - snap[i + 2]);
            n++;
        }
        return n < 24 ? -1 : sum / (n * 3.0);
    }

    private static int PixelScore(TrayButton b, TrayRegEntry e)
    {
        if (b.Pixels == null) return 0;
        var snap = EntryPixels(e, b.PixSize);
        if (snap == null) return 0;
        double d = PixelDiff(b.Pixels, snap);
        if (d < 0) return 0;
        if (d < 3) return 70;
        if (d < 8) return 55;
        if (d < 15) return 35;
        if (d < 25) return 18;
        if (d < 40) return 6;
        return 0;
    }

    /// <summary>
    /// Pair buttons with registry entries. <paramref name="located"/> is where Explorer says each entry's icon
    /// is (see <see cref="IconLocator"/>); it settles every entry it covers, and names and pixels only have to
    /// decide the rest.
    /// </summary>
    public static TrayMatch Match(
        IReadOnlyList<TrayButton> buttons, IReadOnlyList<TrayRegEntry> entries, AppConfig cfg,
        IReadOnlyDictionary<string, Native.RECT>? located = null)
    {
        var result = new TrayMatch();
        int nb = buttons.Count, ne = entries.Count;
        if (nb == 0 || ne == 0) return result;

        var freeB = Enumerable.Range(0, nb).ToHashSet();
        var freeE = Enumerable.Range(0, ne).ToHashSet();
        bool learned = false;

        // pass 0: an entry Explorer located is the button at that spot, or, when its icon is somewhere else
        // (the ^ flyout, the other row of buttons), none of these buttons at all
        if (located != null)
        {
            var hits = new Dictionary<int, List<int>>();
            for (int e = 0; e < ne; e++)
            {
                if (!located.TryGetValue(entries[e].Key, out var r)) continue;
                freeE.Remove(e);
                int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
                // a button can report a rectangle far wider than its slot, reaching over its neighbours;
                // the button the spot belongs to is then the one that starts last
                int at = -1;
                for (int b = 0; b < nb; b++)
                    if (buttons[b].Bounds.Contains(cx, cy) && (at < 0 || buttons[b].Bounds.Left > buttons[at].Bounds.Left))
                        at = b;
                if (at < 0) continue;
                if (!hits.TryGetValue(at, out var list)) hits[at] = list = new List<int>();
                list.Add(e);
            }
            foreach (var (b, list) in hits)
            {
                freeB.Remove(b);
                // several records can describe one icon; the one that reads like the button goes first
                foreach (int e in list.OrderByDescending(e => NameScore(buttons[b], entries[e], cfg)))
                {
                    result.Pairs.Add((buttons[b], entries[e]));
                    // remember what this icon calls itself, for a day Explorer cannot place it
                    learned |= cfg.Learn(entries[e].Key, Pattern(buttons[b].Name));
                }
            }
        }

        var name = new int[nb, ne];
        var pix = new int[nb, ne];
        foreach (int b in freeB)
            foreach (int e in freeE)
            {
                name[b, e] = NameScore(buttons[b], entries[e], cfg);
                pix[b, e] = PixelScore(buttons[b], entries[e]);
            }

        void Assign(int b, int e)
        {
            result.Pairs.Add((buttons[b], entries[e]));
            freeB.Remove(b);
            freeE.Remove(e);
            if (name[b, e] >= 90 || pix[b, e] >= 55)
                learned |= cfg.Learn(entries[e].Key, Pattern(buttons[b].Name));
        }

        // pass 1: confident pairs, best first
        var pairs = new List<(int b, int e, int score)>();
        for (int b = 0; b < nb; b++)
            for (int e = 0; e < ne; e++)
            {
                int total = name[b, e] + pix[b, e];
                if (total >= 60) pairs.Add((b, e, total));
            }
        foreach (var (b, e, _) in pairs.OrderByDescending(p => p.score))
            if (freeB.Contains(b) && freeE.Contains(e)) Assign(b, e);

        // pass 2: weaker evidence, accepted only when it clearly beats the runner-up in both directions
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (int b in freeB.ToList())
            {
                int best = -1, bestScore = 0, second = 0;
                foreach (int e in freeE)
                {
                    int total = name[b, e] + pix[b, e];
                    if (total > bestScore) { second = bestScore; bestScore = total; best = e; }
                    else if (total > second) second = total;
                }
                if (best < 0 || bestScore < 18 || bestScore - second < 10) continue;
                bool rival = freeB.Any(o => o != b && name[o, best] + pix[o, best] >= bestScore - 9);
                if (rival) continue;
                Assign(b, best);
                changed = true;
            }
        }

        if (learned) cfg.SaveIfInUse();   // a pass in the background may end after other settings were put in use
        return result;
    }

    public static TrayButton? Resolve(FolderItem item, TrayMatch match)
    {
        foreach (var (b, e) in match.Pairs)
            if (e.Key == item.RegKey) return b;
        foreach (var (b, e) in match.Pairs)
            if (string.Equals(e.ExePath, item.ExePath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Title, item.Title, StringComparison.OrdinalIgnoreCase)) return b;
        return null;
    }
}

/// <summary>Which registry entries turned out to be which tray buttons.</summary>
internal sealed class TrayMatch
{
    /// <summary>
    /// A button appears once per registry entry that describes it: Explorer keeps more than one record for
    /// some icons (the same program path written in two spellings, for one).
    /// </summary>
    public List<(TrayButton Button, TrayRegEntry Entry)> Pairs { get; } = new();

    public int Count => Pairs.Count;

    public HashSet<string> Keys() => Pairs.Select(p => p.Entry.Key).ToHashSet();

    /// <summary>One entry per button, left to right.</summary>
    public List<TrayRegEntry> OnePerButton() =>
        Pairs.GroupBy(p => p.Button).OrderBy(g => g.Key.Bounds.Left).Select(g => g.First().Entry).ToList();
}
