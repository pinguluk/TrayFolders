namespace TrayFolders;

/// <summary>Both ways of grouping observe the same exclusions and never move an assigned icon.</summary>
internal static class AutoGrouping
{
    // Match renamed tooltips and versioned install directories. Prefer the app's GUID where available.
    internal static string Identity(TrayRegEntry entry)
    {
        if (Guid.TryParse(entry.IconGuid, out var guid) && guid != Guid.Empty) return guid.ToString("D");
        string path = TrayRegistry.WithoutVersion(entry.ExePath) ?? entry.ExePath;
        return path + "|" + (entry.Uid?.ToString() ?? "key:" + entry.Key);
    }

    internal static bool Excluded(AppConfig cfg, TrayRegEntry entry) =>
        cfg.AutoGroupExcluded.Contains(Identity(entry), StringComparer.OrdinalIgnoreCase);

    internal static void SetExcluded(AppConfig cfg, TrayRegEntry entry, bool exclude)
    {
        string id = Identity(entry);
        cfg.AutoGroupExcluded.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
        if (exclude) cfg.AutoGroupExcluded.Add(id);
    }

    internal static List<TrayRegEntry> Candidates(AppConfig cfg, IEnumerable<TrayRegEntry> entries) =>
        entries.Where(e => !string.IsNullOrEmpty(e.ExePath) &&
                           !string.Equals(e.ExePath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
               .GroupBy(e => e.ExePath + "\n" + e.Title, StringComparer.OrdinalIgnoreCase)
               .Where(g => !g.Any(e => Excluded(cfg, e)) && ManagerWindow.FolderFor(g, cfg) == null)
               .Select(g => g.First()).ToList();

    internal static (List<TrayRegEntry> Entries, HashSet<string> Present) Scan()
    {
        var entries = TrayRegistry.ReadAll();
        var running = ProcessSnapshot.RunningPaths();
        var present = IconLocator.PresentKeys(entries.Where(e => running.Contains(e.ExePath)).ToList());
        return (entries, present);
    }

    // Only the first observation counts. Removing an icon by hand or restarting its app never puts it back.
    internal static (bool Save, bool Regroup) Observe(AppConfig cfg, List<TrayRegEntry> entries, HashSet<string> present)
    {
        if (!cfg.AutoGroupNew) return (false, false);
        bool baseline = cfg.AutoGroupSeen == null;
        var seen = new HashSet<string>(cfg.AutoGroupSeen ?? new(), StringComparer.OrdinalIgnoreCase);
        var fresh = entries.Where(e => present.Contains(e.Key) && seen.Add(Identity(e))).ToList();
        if (!baseline && fresh.Count == 0) return (false, false);
        cfg.AutoGroupSeen = seen.ToList();
        if (baseline) return (true, false);

        bool relinked = TrayRegistry.Relink(cfg, entries);
        var assigned = cfg.AllItems.SelectMany(item => TrayRegistry.Siblings(entries, item))
                                   .Select(e => e.Key).ToHashSet();
        var plan = Categorizer.Plan(Candidates(cfg, fresh.Where(e => !assigned.Contains(e.Key))), cfg.Folders);
        // Do not put an unfamiliar icon in an intentionally hidden folder.
        plan.Folders.RemoveAll(p => p.Target?.Hidden == true);
        if (plan.Folders.Count == 0) return (true, relinked);
        var added = plan.Folders.SelectMany(p => p.Icons).Where(e => e.IsPromoted != true).Select(e => e.Key).ToHashSet();
        ManagerWindow.ApplyPlan(plan, cfg);
        // A newly installed app may already live behind ^. Give it a reachable folder even when alone.
        foreach (var f in cfg.Folders.Where(f => f.ShowsItsIcon))
            if (added.Contains(f.Items[0].RegKey))
                f.ShowSingleIcon = false;
        return (true, true);
    }
}
