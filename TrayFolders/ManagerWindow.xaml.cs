using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrayFolders;

internal sealed class IconRow
{
    public required TrayRegEntry Entry { get; init; }
    public string Title => Entry.Title;
    public string Sub { get; init; } = "";
    public ImageSource? Picture { get; init; }
    public string Badge { get; init; } = "";
    public Visibility BadgeVisibility => Badge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public double RowOpacity { get; init; } = 1;
}

internal sealed class Chip
{
    public required Folder Folder { get; init; }
    public required FolderItem Item { get; init; }
    public string Title => Item.Title;
    public ImageSource? Picture { get; init; }
    public double ChipOpacity { get; init; } = 1;
    public string Tip { get; init; } = "";
}

internal sealed class FolderCard
{
    private static readonly Brush PlainEdge = Frozen(0xE0, 0xE0, 0xE0), PlainFill = Brushes.White;
    private static readonly Brush MarkedEdge = Frozen(0x00, 0x67, 0xC0), MarkedFill = Frozen(0xF3, 0xF8, 0xFD);

    public required Folder Folder { get; init; }
    public string Name => Folder.Name;
    public List<Chip> Items { get; init; } = new();
    public ImageSource? Preview { get; init; }
    public string IconTip { get; init; } = "";
    public Visibility EmptyVisibility => Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>The folder whose "Folder settings" was chosen in the tray.</summary>
    public bool Marked { get; init; }
    public Brush Edge => Marked ? MarkedEdge : PlainEdge;
    public Brush Fill => Marked ? MarkedFill : PlainFill;

    internal static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>One symbol in the icon picker.</summary>
internal sealed class IconChoice
{
    public required BuiltInIcon Icon { get; init; }
    public string Glyph => Icon.Glyph;
    public string Name => Icon.Name;
    public Brush Fill { get; init; } = Brushes.Transparent;
}

/// <summary>Where folders are created and filled.</summary>
internal partial class ManagerWindow : Window
{
    private const string DragFormat = "TrayFolders.IconRows";
    private List<TrayRegEntry> _entries = new();
    private string _rowsSignature = "";
    private int _version;
    private readonly bool _loading = true;
    private Point _dragStart;
    private bool _dragArmed;
    private long _lastReload;
    private long _lastChange = -100000;
    private System.Windows.Threading.DispatcherTimer? _recheck;
    private const int SettleMs = 6000;   // how long Explorer may take to move icons in or out of the ^ area
    private const int PreviewSize = 24;  // the folder preview, in device-independent pixels
    private static readonly Brush ChosenFill = FolderCard.Frozen(0xD6, 0xE8, 0xF8);
    private string? _markedId;           // the folder opened with "Folder settings"
    private bool _reveal;                // scroll to it once its card exists
    private Folder? _iconFolder;         // the folder the icon picker is open for

    public ManagerWindow()
    {
        InitializeComponent();
        var cfg = App.Config;
        HoverBox.IsChecked = cfg.OpenOnHover;
        HideBox.IsChecked = cfg.HideGrouped;
        try { AutostartBox.IsChecked = Autostart.IsEnabled; } catch { }
        _loading = false;
        Loaded += (_, _) => Reload();
        Activated += (_, _) =>
        {
            // apps come and go while we are in the background
            if (Environment.TickCount64 - _lastReload > 4000) Reload();
        };
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static Folder? FolderFor(IEnumerable<TrayRegEntry> group, AppConfig cfg)
    {
        foreach (var e in group)
            foreach (var f in cfg.Folders)
                if (f.Items.Any(i => i.RegKey == e.Key || (Same(i.ExePath, e.ExePath) && Same(i.Title, e.Title))))
                    return f;
        return null;
    }

    internal async void Reload()
    {
        int ver = ++_version;
        _lastReload = Environment.TickCount64;
        var cfg = App.Config;
        List<TrayRegEntry> entries;
        HashSet<string> running;
        try
        {
            (entries, running) = await Task.Run(() => (TrayRegistry.ReadAll(), ProcessSnapshot.RunningPaths()));
        }
        catch { return; }
        if (ver != _version) return;
        _entries = entries;

        string self = Environment.ProcessPath ?? "";
        bool showAll = ShowAllBox.IsChecked == true;
        string filter = SearchBox.Text.Trim();

        var rows = new List<(IconRow row, int order)>();
        foreach (var g in entries.Where(e => !Same(e.ExePath, self))
                                 .GroupBy(e => e.ExePath.ToLowerInvariant() + "\n" + e.Title.ToLowerInvariant()))
        {
            var rep = g.OrderByDescending(e => e.IconPng?.Length ?? 0).First();
            bool isRunning = running.Contains(rep.ExePath);
            Folder? folder = FolderFor(g, cfg);
            if (!isRunning && !showAll && folder == null) continue;
            if (filter.Length > 0 &&
                !rep.Title.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !rep.ExeName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            rows.Add((new IconRow
            {
                Entry = rep,
                Sub = rep.ExeName + (isRunning ? "" : "  ·  not running"),
                Picture = Gfx.Picture(rep),
                Badge = folder?.Name ?? "",
                RowOpacity = isRunning ? 1 : 0.55,
            }, (folder != null ? 2 : 0) + (isRunning ? 0 : 1)));
        }
        var sorted = rows.OrderBy(r => r.order).ThenBy(r => r.row.Title, StringComparer.CurrentCultureIgnoreCase)
                         .Select(r => r.row).ToList();

        // only swap the list when something changed, so selection and scroll position survive
        string signature = string.Join("|", sorted.Select(r => $"{r.Entry.Key}:{r.Badge}:{r.RowOpacity}"));
        if (signature != _rowsSignature)
        {
            var selected = IconList.SelectedItems.Cast<IconRow>().Select(r => r.Entry.Key).ToHashSet();
            _rowsSignature = signature;
            IconList.ItemsSource = sorted;
            foreach (var r in sorted.Where(r => selected.Contains(r.Entry.Key))) IconList.SelectedItems.Add(r);
        }

        int size = PreviewPixels();
        var cards = cfg.Folders.Select(f =>
        {
            var pics = f.Items.Select(i => Gfx.PictureFor(i, entries)).ToList();
            return new FolderCard
            {
                Folder = f,
                Marked = f.Id == _markedId,
                Preview = Preview(Gfx.FolderIcon(f, pics, size, lightTaskbar: false)),   // shown on a dark tile, like the taskbar
                IconTip = IconTip(f, size),
                Items = f.Items.Select((i, n) =>
                {
                    bool up = running.Contains(i.ExePath);
                    return new Chip
                    {
                        Folder = f, Item = i, Picture = pics[n],
                        ChipOpacity = up ? 1 : 0.55,
                        Tip = i.ExePath + (up ? "" : "\nNot running. Clicking it in the folder starts the app."),
                    };
                }).ToList(),
            };
        }).ToList();
        FolderList.ItemsSource = cards;
        NoFoldersHint.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var reveal = _reveal ? cards.FirstOrDefault(c => c.Marked) : null;
        _reveal = false;
        BringIntoView(reveal);

        await UpdateBanner(entries, running, ver);
        if (ver == _version) BringIntoView(reveal);   // the banner may just have taken room from the list
    }

    private void BringIntoView(FolderCard? card)
    {
        if (card == null) return;
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            (FolderList.ItemContainerGenerator.ContainerFromItem(card) as FrameworkElement)?.BringIntoView());
    }

    /// <summary>
    /// "Folder settings" in a folder's tray menu: show that folder's card (name, icon, contents), marked.
    /// Without a folder ("App settings") no card is marked.
    /// </summary>
    internal void Select(Folder? folder)
    {
        if (folder == null && _markedId == null) return;
        _markedId = folder?.Id;
        _reveal = folder != null;
        if (IsLoaded) Reload();
    }

    /// <summary>The preview is drawn at the screen's real pixel size, so it is as sharp as the icon in the tray.</summary>
    private int PreviewPixels() => Math.Max(16, (int)Math.Round(PreviewSize * VisualTreeHelper.GetDpi(this).DpiScaleX));

    private static string IconTip(Folder f, int size)
    {
        string what;
        if (FolderIcons.BuiltIn(f.Icon) is { } symbol) what = $"the “{symbol.Name}” symbol";
        else if (!FolderIcons.IsFile(f.Icon)) what = "made from the icons inside";
        else if (FolderIcons.Own(f.Icon, size, false) != null) what = f.Icon;
        else what = $"{f.Icon} can't be read, so it is made from the icons inside";
        return $"Folder icon: {what}.\nClick to change it.";
    }

    /// <summary>Takes over the icon handle and turns it into a picture.</summary>
    private static ImageSource? Preview(IntPtr icon)
    {
        if (icon == IntPtr.Zero) return null;
        try
        {
            var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally { Native.DestroyIcon(icon); }
    }

    /// <summary>
    /// Windows decides where an icon sits (tray or ^ overflow). Sometimes it acts on a change within seconds,
    /// sometimes only when Explorer next starts; in the second case a new folder icon is still inside the
    /// overflow and freshly grouped icons are still in the tray: say so, and offer the restart.
    /// </summary>
    private async Task UpdateBanner(List<TrayRegEntry> entries, HashSet<string> running, int ver)
    {
        var cfg = App.Config;
        if (cfg.Folders.Count == 0)
        {
            Banner.Visibility = Visibility.Collapsed;
            return;
        }
        HashSet<string> visibleKeys, visibleNames;
        try
        {
            (visibleKeys, visibleNames) = await Task.Run(() =>
                (TrayAutomation.KeysVisibleInTray(entries, running, cfg), TrayAutomation.NamesVisibleInTray()));
        }
        catch { return; }
        if (ver != _version) return;

        int foldersHidden = cfg.Folders.Count(f => !visibleNames.Contains(f.Name));
        int itemsShowing = cfg.HideGrouped
            ? cfg.AllItems.Count(i => TrayRegistry.Siblings(entries, i).Any(e => visibleKeys.Contains(e.Key)))
            : 0;
        // Explorer often applies a change by itself within a few seconds: only speak up once it clearly has not
        bool settling = Environment.TickCount64 - _lastChange < SettleMs;
        if ((foldersHidden == 0 && itemsShowing == 0) || settling)
        {
            Banner.Visibility = Visibility.Collapsed;
            return;
        }
        var parts = new List<string>();
        if (foldersHidden > 0)
            parts.Add(foldersHidden == 1 ? "1 folder icon is still inside the ^ hidden-icons area"
                                         : $"{foldersHidden} folder icons are still inside the ^ hidden-icons area");
        if (itemsShowing > 0)
            parts.Add(itemsShowing == 1 ? "1 grouped icon is still showing in the tray"
                                        : $"{itemsShowing} grouped icons are still showing in the tray");
        BannerText.Text = string.Join(" and ", parts) +
                          ". Windows has not applied the change by itself: restart Explorer (or sign out / reboot) " +
                          "to apply it. You can also drag icons in or out of the ^ area yourself.";
        Banner.Visibility = Visibility.Visible;
    }

    private void Changed()
    {
        App.Instance.ConfigChanged();
        _lastChange = Environment.TickCount64;
        Reload();
        // look again while Explorer settles, and once more after, so the banner reflects what really happened
        _recheck?.Stop();
        int ticks = 0;
        _recheck = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SettleMs / 2 + 300) };
        _recheck.Tick += (_, _) =>
        {
            if (++ticks >= 2) _recheck?.Stop();
            Reload();
        };
        _recheck.Start();
        if (AppConfig.SaveError != null)
            Say($"Your folders could not be saved to {AppConfig.FilePath} and will be lost when the app closes: {AppConfig.SaveError}");
    }

    private void Say(string? text)
    {
        StatusLine.Text = text ?? "";
        StatusLine.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddToFolder(Folder folder, IReadOnlyList<IconRow> rows)
    {
        if (rows.Count == 0)
        {
            Say("Select one or more icons in the list on the left first.");
            return;
        }
        Say(null);
        var cfg = App.Config;
        foreach (var row in rows)
        {
            var e = row.Entry;
            // an icon lives in one folder: take it out of wherever it was
            foreach (var f in cfg.Folders)
                f.Items.RemoveAll(i => i.RegKey == e.Key || (Same(i.ExePath, e.ExePath) && Same(i.Title, e.Title)));
            folder.Items.Add(new FolderItem { RegKey = e.Key, ExePath = e.ExePath, Title = e.Title });
        }
        IconList.SelectedItems.Clear();
        Changed();
    }

    // ---- folders ----

    private void NewFolder_Click(object sender, RoutedEventArgs e)
    {
        var cfg = App.Config;
        int n = 1;
        while (cfg.Folders.Any(f => Same(f.Name, $"Folder {n}"))) n++;
        var folder = cfg.AddFolder($"Folder {n}");
        var rows = IconList.SelectedItems.Cast<IconRow>().ToList();
        if (rows.Count > 0) AddToFolder(folder, rows);
        else { Say(null); Changed(); }
    }

    /// <summary>Sort the ungrouped icons that are visible in the tray into folders by kind of app, after a preview.</summary>
    private async void AutoGroup_Click(object sender, RoutedEventArgs e)
    {
        AutoGroupButton.IsEnabled = false;
        try
        {
            var cfg = App.Config;
            string self = Environment.ProcessPath ?? "";
            List<TrayRegEntry> visible;
            try { visible = await Task.Run(() => TrayAutomation.EntriesVisibleInTray(cfg)); }
            catch
            {
                Say("Couldn't read the tray. Try again in a moment.");
                return;
            }
            var loose = visible.Where(en => !Same(en.ExePath, self) && FolderFor(new[] { en }, cfg) == null)
                               .GroupBy(en => en.ExePath.ToLowerInvariant() + "\n" + en.Title.ToLowerInvariant())
                               .Select(g => g.First()).ToList();
            var plan = Categorizer.Plan(loose, cfg.Folders);
            if (plan.Folders.Count == 0)
            {
                Say(loose.Count == 0
                    ? "Auto-group found no ungrouped icons in the tray."
                    : "Auto-group found nothing to combine: no two ungrouped icons are the same kind of app.");
                return;
            }

            int count = plan.Folders.Sum(p => p.Icons.Count);
            var text = new System.Text.StringBuilder();
            text.AppendLine($"Auto-group would put {count} icons into {plan.Folders.Count} folder{(plan.Folders.Count == 1 ? "" : "s")}:");
            text.AppendLine();
            foreach (var p in plan.Folders)
                text.AppendLine($"{p.Folder}{(p.Target != null ? " (your existing folder)" : "")}:  {string.Join(", ", p.Icons.Select(i => i.Title))}");
            if (plan.Left.Count > 0)
            {
                text.AppendLine();
                text.AppendLine($"Left in the tray:  {string.Join(", ", plan.Left.Select(i => i.Title))}");
            }
            text.AppendLine();
            text.Append("Go ahead? You can rename the folders, move icons between them or delete them afterwards.");
            if (MessageBox.Show(this, text.ToString(), "Tray Folders – Auto-group",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

            foreach (var p in plan.Folders)
            {
                var folder = p.Target != null && cfg.Folders.Contains(p.Target) ? p.Target : cfg.AddFolder(p.Folder);
                foreach (var en in p.Icons)
                    folder.Items.Add(new FolderItem { RegKey = en.Key, ExePath = en.ExePath, Title = en.Title });
            }
            Say(null);
            Changed();
        }
        finally { AutoGroupButton.IsEnabled = true; }
    }

    private void AddSelected_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FolderCard card)
            AddToFolder(card.Folder, IconList.SelectedItems.Cast<IconRow>().ToList());
    }

    private void DeleteFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FolderCard card) return;
        if (card.Items.Count > 0 &&
            MessageBox.Show(this, $"Delete “{card.Name}”?\n\n" +
                                  (card.Items.Count == 1 ? "Its icon goes" : $"Its {card.Items.Count} icons go") +
                                  " back to where Windows had " + (card.Items.Count == 1 ? "it" : "them") + " before.",
                "Tray Folders", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        App.Config.Folders.Remove(card.Folder);
        Changed();
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not Chip chip) return;
        chip.Folder.Items.Remove(chip.Item);
        Changed();
    }

    private void CommitName(TextBox box)
    {
        if (box.DataContext is not FolderCard card) return;
        string name = box.Text.Trim();
        if (name.Length == 0) { box.Text = card.Folder.Name; return; }
        if (name == card.Folder.Name) return;
        card.Folder.Name = name;
        Changed();
    }

    private void FolderName_LostFocus(object sender, RoutedEventArgs e) => CommitName((TextBox)sender);

    // ---- a folder's own icon ----

    private void FolderIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FolderCard card } button) return;
        _iconFolder = card.Folder;
        string spec = card.Folder.Icon ?? "";
        var symbol = FolderIcons.BuiltIn(spec);
        bool file = FolderIcons.IsFile(spec);

        IconAutoButton.Background = symbol == null && !file ? ChosenFill : Brushes.Transparent;
        IconAutoPreview.Source = Preview(Gfx.RenderFolderIcon(card.Items.Select(c => c.Picture).ToList(), PreviewPixels(), lightTaskbar: false));
        IconChoices.ItemsSource = FolderIcons.List
            .Select(i => new IconChoice { Icon = i, Fill = ReferenceEquals(i, symbol) ? ChosenFill : Brushes.Transparent }).ToList();
        IconFileButton.Background = file ? ChosenFill : Brushes.Transparent;
        // the name first: the line is cut short at its end
        IconFileText.Text = !file ? "A picture, an icon (.ico) or a program"
                          : $"{Path.GetFileName(spec)}{(File.Exists(spec) ? "" : " (not found)")}  ·  {Path.GetDirectoryName(spec)}";
        IconFileButton.ToolTip = file ? spec : null;
        IconPopup.PlacementTarget = button;
        IconPopup.IsOpen = true;
    }

    private void SetIcon(string spec)
    {
        IconPopup.IsOpen = false;
        var folder = _iconFolder;
        if (folder == null || !App.Config.Folders.Contains(folder) || folder.Icon == spec) return;
        folder.Icon = spec;
        Say(null);
        Changed();
    }

    private void IconAuto_Click(object sender, RoutedEventArgs e) => SetIcon("");

    private void IconChoice_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is IconChoice choice) SetIcon(choice.Icon.Spec);
    }

    private void IconFile_Click(object sender, RoutedEventArgs e)
    {
        IconPopup.IsOpen = false;
        var folder = _iconFolder;
        if (folder == null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Icon for “{folder.Name}”",
            Filter = "Pictures and icons|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp|Programs (their icon)|*.exe|All files|*.*",
            CheckFileExists = true,
        };
        try
        {
            if (FolderIcons.IsFile(folder.Icon) && Path.GetDirectoryName(folder.Icon) is { Length: > 0 } dir && Directory.Exists(dir))
                dialog.InitialDirectory = dir;
        }
        catch { }
        if (dialog.ShowDialog(this) != true) return;
        if (FolderIcons.Own(dialog.FileName, PreviewPixels(), false) == null)
        {
            Say($"“{Path.GetFileName(dialog.FileName)}” can't be read as a picture or an icon. The folder's icon was left as it was.");
            return;
        }
        SetIcon(dialog.FileName);
    }

    private void FolderName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitName((TextBox)sender);
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    // ---- drag icons onto a folder ----

    private void IconList_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(IconList);
        _dragArmed = FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) != null;
    }

    private void IconList_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed) { _dragArmed = false; return; }
        var p = e.GetPosition(IconList);
        if (Math.Abs(p.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragArmed = false;
        var rows = IconList.SelectedItems.Cast<IconRow>().ToList();
        if (rows.Count == 0) return;
        DragDrop.DoDragDrop(IconList, new DataObject(DragFormat, rows), DragDropEffects.Copy);
    }

    private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    private void Folder_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Folder_Drop(object sender, DragEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FolderCard card &&
            e.Data.GetData(DragFormat) is List<IconRow> rows)
            AddToFolder(card.Folder, rows);
        e.Handled = true;
    }

    // ---- options ----

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading && IsLoaded) Reload();
    }

    /// <summary>An option was changed elsewhere (the tray menu): show its new state.</summary>
    internal void SyncOptions()
    {
        HoverBox.IsChecked = App.Config.OpenOnHover;
        HideBox.IsChecked = App.Config.HideGrouped;
    }

    private void Option_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = App.Config;
        cfg.OpenOnHover = HoverBox.IsChecked == true;
        cfg.HideGrouped = HideBox.IsChecked == true;
        try
        {
            bool want = AutostartBox.IsChecked == true;
            if (Autostart.IsEnabled != want) Autostart.Set(want);
        }
        catch { Say("Couldn't change the “Start with Windows” setting."); }
        Changed();
    }

    private async void RestartExplorer_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "Restart Windows Explorer now?\n\n" +
            "The taskbar disappears for a few seconds and open File Explorer windows close. Your apps keep running.\n\n" +
            "Most apps put their tray icon back by themselves. The odd one that doesn't gets it back when you restart that app.",
            "Tray Folders", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK) return;
        RestartButton.IsEnabled = false;
        try
        {
            await Task.Run(ExplorerControl.Restart);
            await Task.Delay(5000);   // give apps time to put their icons back
        }
        finally { RestartButton.IsEnabled = true; }
        Reload();
    }
}
