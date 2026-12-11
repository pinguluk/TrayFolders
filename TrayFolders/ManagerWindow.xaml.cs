using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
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
    public required Folder Folder { get; init; }
    public string Name => Folder.Name;
    public List<Chip> Items { get; init; } = new();
    public ImageSource? Preview { get; init; }
    public string IconTip { get; init; } = "";
    public Visibility EmptyVisibility => Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>The folder whose "Folder settings" was chosen in the tray.</summary>
    public bool Marked { get; init; }
    public Brush Edge => Themes.Brush(Marked ? "Accent" : "Edge");
    public Brush Fill => Themes.Brush(Marked ? "AccentSoft" : "PanelBg");
}

/// <summary>One theme on the settings page, drawn as a small picture of itself.</summary>
internal sealed class ThemeChoice
{
    public required string Key { get; init; }
    public string Name { get; init; } = "";
    public string Tip { get; init; } = "";
    public Brush Window { get; init; } = Brushes.Transparent;
    public Brush Panel { get; init; } = Brushes.Transparent;
    public Brush Edge { get; init; } = Brushes.Transparent;
    public Brush Ink { get; init; } = Brushes.Transparent;
    public Brush Accent { get; init; } = Brushes.Transparent;
    /// <summary>The frame round the picture: the highlight colour for the theme in use.</summary>
    public Brush Ring { get; init; } = Brushes.Transparent;
}

/// <summary>One highlight colour on the settings page. No <see cref="Hex"/>: the theme's own.</summary>
internal sealed class AccentChoice
{
    public required string Hex { get; init; }
    public string Name { get; init; } = "";
    public Brush Fill { get; init; } = Brushes.Transparent;
    public Brush Ring { get; init; } = Brushes.Transparent;
    public string Mark { get; init; } = "";
    public Brush MarkInk { get; init; } = Brushes.White;
}

/// <summary>One symbol in the icon picker.</summary>
internal sealed class IconChoice
{
    public required BuiltInIcon Icon { get; init; }
    public string Glyph => Icon.Glyph;
    public string Name => Icon.Name;
    public Brush Fill { get; init; } = Brushes.Transparent;
}

/// <summary>The app's window: one page where folders are created and filled, one with the settings.</summary>
internal partial class ManagerWindow : Window
{
    private const string DragFormat = "TrayFolders.IconRows";
    private const string FolderFormat = "TrayFolders.Folder", ChipFormat = "TrayFolders.Chip";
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
    private static Brush ChosenFill => Themes.Brush("ChosenFill");
    private string? _markedId;           // the folder opened with "Folder settings"
    private bool _reveal;                // scroll to it once its card exists
    private Folder? _iconFolder;         // the folder the icon picker is open for
    private bool _syncing;               // the controls are being set from the settings, not by the user
    private object? _pressed;            // the folder card or chip the mouse button went down on (a drag may follow)
    private Point _pressedAt;
    private bool _updateFound;           // "Check for a newer version" found one

    public ManagerWindow()
    {
        InitializeComponent();
        SyncOptions();
        VersionText.Text = $"Tray Folders {AppInfo.Version}";
        ShowCategories();
        _loading = false;
        SourceInitialized += (_, _) => ApplyTitleBar();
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
        bool light = Gfx.TaskbarIsLight();   // the previews sit on a backdrop in the taskbar's tone
        var cards = cfg.Folders.Select(f =>
        {
            var pics = f.Items.Select(i => Gfx.PictureFor(i, entries)).ToList();
            return new FolderCard
            {
                Folder = f,
                Marked = f.Id == _markedId,
                Preview = Preview(Gfx.FolderIcon(f, pics, size, light)),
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
    /// "App settings": the settings page, and no card is marked.
    /// </summary>
    internal void Select(Folder? folder, bool settings = false)
    {
        if (settings) SettingsTab.IsChecked = true;
        else if (folder != null) FoldersTab.IsChecked = true;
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
        ReportSaveProblem();
    }

    private void ReportSaveProblem()
    {
        if (AppConfig.SaveError != null)
            Say($"Your folders and settings could not be saved to {AppConfig.FilePath} and will be lost when the app closes: {AppConfig.SaveError}");
    }

    private static void Tell(TextBlock where, string? text)
    {
        where.Text = text ?? "";
        where.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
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
        IconAutoPreview.Source = Preview(Gfx.RenderFolderIcon(card.Items.Select(c => c.Picture).ToList(), PreviewPixels(),
                                                               Gfx.TaskbarIsLight(), App.Config.FolderIconStyle != "plain"));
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

    // ---- drag a folder, or an icon in a folder, to another place ----
    //
    // A folder is dragged by the handle on its card and lands before or after another folder. An icon is dragged
    // by its chip: onto another chip it lands before or after that one (in the same folder or another), onto a
    // card it goes to the end of that folder. While dragging, the element under the pointer carries "before" or
    // "after" in its Tag, and the XAML draws the mark from that.

    private void Grip_MouseDown(object sender, MouseButtonEventArgs e) => Press(sender, e);

    private void Chip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<Button>(e.OriginalSource as DependencyObject) != null) return;   // the ✕ is a button of its own
        Press(sender, e);
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        _pressed = (sender as FrameworkElement)?.DataContext;
        _pressedAt = e.GetPosition(this);
        (sender as UIElement)?.CaptureMouse();   // so the move that starts the drag is seen even if it leaves the element
    }

    private void Drag_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _pressed = null;
        (sender as UIElement)?.ReleaseMouseCapture();
    }

    private void Grip_MouseMove(object sender, MouseEventArgs e) => MaybeDrag(sender, e, FolderFormat);
    private void Chip_MouseMove(object sender, MouseEventArgs e) => MaybeDrag(sender, e, ChipFormat);

    private void MaybeDrag(object sender, MouseEventArgs e, string format)
    {
        if (_pressed == null || sender is not FrameworkElement element) return;
        if (e.LeftButton != MouseButtonState.Pressed || !ReferenceEquals(_pressed, element.DataContext))
        {
            _pressed = null;
            element.ReleaseMouseCapture();
            return;
        }
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        object item = _pressed;
        _pressed = null;
        element.ReleaseMouseCapture();

        // Like dragging an icon in Windows' tray: the thing stays where it is, faded, and a copy follows the
        // pointer. Where it would land is shown by a bar; nothing moves before the button is let go.
        FrameworkElement? stays = item is FolderCard ? (FindParent<Grid>(element)?.Children[0] as FrameworkElement) : element;
        DragGhost? ghost = null;
        try
        {
            if (item is FolderCard card) ghost = CarryFolder(card);
            else
            {
                var corner = element.TranslatePoint(new Point(0, 0), this);
                ghost = DragGhost.Carry(element, new Point(_pressedAt.X - corner.X, _pressedAt.Y - corner.Y), 0.95);
            }
        }
        catch { }   // then it is dragged without a copy
        GiveFeedbackEventHandler feedback = (_, _) => ghost?.Follow();
        QueryContinueDragEventHandler asked = (_, _) => ghost?.Follow();
        element.GiveFeedback += feedback;
        element.QueryContinueDrag += asked;
        stays?.SetCurrentValue(OpacityProperty, 0.35);
        try
        {
            ghost?.Follow();
            DragDrop.DoDragDrop(element, new DataObject(format, item), DragDropEffects.Move);
        }
        finally
        {
            element.GiveFeedback -= feedback;
            element.QueryContinueDrag -= asked;
            ghost?.Close();
            if (stays != null)
            {
                // back to what it was: the binding's value where there is one (an icon whose app is not running is faded).
                // After a drop the list has been drawn anew and this element is no longer part of it.
                try
                {
                    if (BindingOperations.GetBindingExpression(stays, OpacityProperty) is { } binding) binding.UpdateTarget();
                    else stays.ClearValue(OpacityProperty);
                }
                catch { }
            }
        }
    }

    /// <summary>What is carried for a folder: a small label with its icon and name, not the whole card.</summary>
    private DragGhost? CarryFolder(FolderCard card)
    {
        var name = new TextBlock
        {
            Text = card.Name, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            FontFamily = FontFamily, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Themes.Brush("Ink"),
            MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var picture = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(6), Background = Themes.Brush("IconBackdrop"),
            Child = new Image { Source = card.Preview, Width = 24, Height = 24 },
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(picture);
        row.Children.Add(name);
        var label = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 14, 6), Child = row, UseLayoutRounding = true,
            Background = Themes.Brush("PanelBg"), BorderBrush = Themes.Brush("Accent"), BorderThickness = new Thickness(1),
        };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        label.Arrange(new Rect(label.DesiredSize));
        label.UpdateLayout();
        return DragGhost.Carry(label, new Point(14, label.DesiredSize.Height / 2), 0.95, VisualTreeHelper.GetDpi(this));
    }

    /// <summary>Which half of an element the pointer is over: "before" (top or left) or "after".</summary>
    private static string Side(FrameworkElement over, DragEventArgs e, bool vertical)
    {
        var p = e.GetPosition(over);
        return (vertical ? p.Y < over.ActualHeight / 2 : p.X < over.ActualWidth / 2) ? "before" : "after";
    }

    private void Drop_Leave(object sender, DragEventArgs e) => ((FrameworkElement)sender).Tag = null;

    /// <summary>Dragging near the top or bottom of the folder list scrolls it.</summary>
    private void FolderScroll_DragOver(object sender, DragEventArgs e)
    {
        double y = e.GetPosition(FolderScroll).Y;
        if (y < 36) FolderScroll.ScrollToVerticalOffset(FolderScroll.VerticalOffset - 14);
        else if (y > FolderScroll.ActualHeight - 36) FolderScroll.ScrollToVerticalOffset(FolderScroll.VerticalOffset + 14);
    }

    private void Folder_DragOver(object sender, DragEventArgs e)
    {
        var card = (FrameworkElement)sender;
        e.Handled = true;
        if (e.Data.GetDataPresent(DragFormat)) e.Effects = DragDropEffects.Copy;
        else if (e.Data.GetDataPresent(ChipFormat)) e.Effects = DragDropEffects.Move;
        else if (e.Data.GetData(FolderFormat) is FolderCard dragged && card.DataContext is FolderCard over)
        {
            e.Effects = DragDropEffects.Move;
            card.Tag = ReferenceEquals(dragged.Folder, over.Folder) ? null : Side(card, e, vertical: true);
        }
        else e.Effects = DragDropEffects.None;
    }

    private void Folder_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var element = (FrameworkElement)sender;
        element.Tag = null;
        if (element.DataContext is not FolderCard card) return;
        if (e.Data.GetData(DragFormat) is List<IconRow> rows) AddToFolder(card.Folder, rows);
        else if (e.Data.GetData(ChipFormat) is Chip chip) MoveItem(chip, card.Folder, null, after: true);
        else if (e.Data.GetData(FolderFormat) is FolderCard dragged)
            MoveFolder(dragged.Folder, card.Folder, after: Side(element, e, vertical: true) == "after");
    }

    private void Chip_DragOver(object sender, DragEventArgs e)
    {
        // anything but an icon of a folder is for the card underneath: leave the event to it
        if (e.Data.GetData(ChipFormat) is not Chip dragged || sender is not FrameworkElement { DataContext: Chip over } chip) return;
        e.Handled = true;
        e.Effects = DragDropEffects.Move;
        chip.Tag = ReferenceEquals(dragged.Item, over.Item) ? null : Side(chip, e, vertical: false);
    }

    private void Chip_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(ChipFormat) is not Chip dragged || sender is not FrameworkElement { DataContext: Chip over } chip) return;
        e.Handled = true;
        chip.Tag = null;
        if (!ReferenceEquals(dragged.Item, over.Item))
            MoveItem(dragged, over.Folder, over.Item, after: Side(chip, e, vertical: false) == "after");
    }

    /// <summary>Put a folder's icon next to another icon (or, without one, at the end) of the same or another folder.</summary>
    private void MoveItem(Chip moved, Folder to, FolderItem? next, bool after)
    {
        var folders = App.Config.Folders;
        var from = moved.Folder;
        int was = from.Items.IndexOf(moved.Item);
        if (was < 0 || !folders.Contains(from) || !folders.Contains(to)) return;   // changed while it was dragged
        from.Items.RemoveAt(was);
        int at = next != null ? to.Items.IndexOf(next) : -1;
        at = at < 0 ? to.Items.Count : at + (after ? 1 : 0);
        to.Items.Insert(at, moved.Item);
        if (ReferenceEquals(from, to) && at == was) return;
        Say(null);
        Changed();
    }

    private void MoveFolder(Folder moved, Folder next, bool after)
    {
        var folders = App.Config.Folders;
        int was = folders.IndexOf(moved);
        if (was < 0 || ReferenceEquals(moved, next) || !folders.Contains(next)) return;
        folders.RemoveAt(was);
        int at = folders.IndexOf(next) + (after ? 1 : 0);
        folders.Insert(at, moved);
        if (at == was) return;
        Say(null);
        Changed();
    }

    // ---- options ----

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading && IsLoaded) Reload();
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (FoldersPage == null || SettingsPage == null) return;   // still being built
        bool settings = SettingsTab.IsChecked == true;
        FoldersPage.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        IconPopup.IsOpen = false;
        if (settings) ShowCategories();
    }

    /// <summary>Show the settings as they are (at the start, and when one was changed elsewhere: the tray menu).</summary>
    internal void SyncOptions()
    {
        var cfg = App.Config;
        _syncing = true;
        try
        {
            HoverBox.IsChecked = cfg.OpenOnHover;
            HideBox.IsChecked = cfg.HideGrouped;
            RestoreBox.IsChecked = cfg.RestoreOnExit;
            NamesBox.IsChecked = cfg.ShowNames;
            CloseBox.IsChecked = cfg.CloseAfterClick;
            try { AutostartBox.IsChecked = Autostart.IsEnabled; } catch { }
            Pick(IconSizeSeg, cfg.IconSize.ToString());
            Pick(ColumnsSeg, cfg.Columns.ToString());
            Pick(IconStyleSeg, cfg.FolderIconStyle);
            Pick(HoverSeg, cfg.HoverDelayMs.ToString());
            HoverSeg.IsEnabled = cfg.OpenOnHover;
            HoverSeg.Opacity = cfg.OpenOnHover ? 1 : 0.5;
            ShowThemes();
        }
        finally { _syncing = false; }
    }

    private static void Pick(Panel choices, string value)
    {
        foreach (var b in choices.Children.OfType<RadioButton>()) b.IsChecked = b.Tag as string == value;
    }

    private static Brush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private void ShowThemes()
    {
        var cfg = App.Config;
        string chosen = (Themes.Find(cfg.Theme) ?? Themes.List[0]).Key;
        ThemeChoices.ItemsSource = Themes.List.Select(t =>
        {
            var look = Themes.Resolve(t.Key);   // "Match Windows" is shown as what it is right now
            return new ThemeChoice
            {
                Key = t.Key,
                Name = t.Name,
                Tip = t.Key == Themes.System ? "Light or dark, whichever Windows is set to" : $"The {t.Name} theme",
                Window = Frozen(Themes.Parse(look.Window)),
                Panel = Frozen(Themes.Parse(look.Panel)),
                Edge = Frozen(Themes.Parse(look.Edge)),
                Ink = Frozen(Themes.Parse(look.Ink)),
                Accent = Frozen(Themes.OwnAccent(look)),
                Ring = Themes.Brush(t.Key == chosen ? "Accent" : "Edge"),
            };
        }).ToList();

        Color own = Themes.OwnAccent(Themes.Resolve(cfg.Theme));
        bool custom = Themes.IsColor(cfg.Accent);
        Color now = custom ? Themes.Parse(cfg.Accent) : own;
        var accents = new List<AccentChoice>
        {
            new()
            {
                Hex = "", Name = "The theme's own", Fill = Frozen(own), Mark = "A",
                MarkInk = Themes.Luma(own) > 0.18 ? Brushes.Black : Brushes.White,
                Ring = custom ? Brushes.Transparent : Themes.Brush("Ink"),
            },
        };
        accents.AddRange(Themes.Accents.Select(a => new AccentChoice
        {
            Hex = a.Hex, Name = a.Name, Fill = Frozen(Themes.Parse(a.Hex)),
            Ring = custom && Themes.Parse(a.Hex) == now ? Themes.Brush("Ink") : Brushes.Transparent,
        }));
        AccentChoices.ItemsSource = accents;
        AccentHex.Text = custom ? cfg.Accent : "";
    }

    private void ApplyTitleBar() =>
        Native.DarkTitleBar(new System.Windows.Interop.WindowInteropHelper(this).Handle, Themes.Current.Dark);

    /// <summary>The theme changed (here, or Windows went from light to dark): redraw what was drawn for the old one.</summary>
    internal void LookChanged()
    {
        ApplyTitleBar();
        _syncing = true;
        try { ShowThemes(); }
        finally { _syncing = false; }
        if (IsLoaded) Reload();
    }

    private void LookSettingChanged()
    {
        App.Instance.ConfigChanged();   // saves, and puts the new colours in place
        LookChanged();
        ReportSaveProblem();
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ThemeChoice choice || App.Config.Theme == choice.Key) return;
        App.Config.Theme = choice.Key;
        LookSettingChanged();
    }

    private void Accent_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not AccentChoice choice || App.Config.Accent == choice.Hex) return;
        App.Config.Accent = choice.Hex;
        LookSettingChanged();
    }

    /// <summary>A colour of the user's own, typed as #RRGGBB (the # may be left out). Empty: the theme's own.</summary>
    private void CommitAccentHex()
    {
        if (_syncing) return;
        string text = AccentHex.Text.Trim();
        if (text.Length > 0 && !Themes.IsColor(text)) text = "#" + text.TrimStart('#');
        if (text.Length > 0 && !Themes.IsColor(text)) { AccentHex.Text = App.Config.Accent; return; }   // not a colour: as it was
        if (text == App.Config.Accent) return;
        App.Config.Accent = text;
        LookSettingChanged();
    }

    private void AccentHex_LostFocus(object sender, RoutedEventArgs e) => CommitAccentHex();

    private void AccentHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitAccentHex();
        e.Handled = true;
    }

    /// <summary>One of a row of choices was picked (icon size, icons per row, ...).</summary>
    private void Seg_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || _syncing || sender is not RadioButton { Tag: string value } choice) return;
        var cfg = App.Config;
        switch (choice.GroupName)
        {
            case "IconSize": cfg.IconSize = int.Parse(value); break;
            case "Columns": cfg.Columns = int.Parse(value); break;
            case "Hover": cfg.HoverDelayMs = int.Parse(value); break;
            case "IconStyle": cfg.FolderIconStyle = value; break;
            default: return;
        }
        App.Instance.ConfigChanged();
        if (choice.GroupName == "IconStyle") Reload();   // the folder cards show the icon
        ReportSaveProblem();
    }

    // ---- app categories, about ----

    private void ShowCategories()
    {
        var table = Categories.Reload();
        var names = table.Rules.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        CategoryInfo.Text =
            $"{names.Count} categories, {table.Names} app names. The list is from {table.Updated}" +
            (table.Downloaded ? ", fetched from GitHub." : ", as built into this version.") +
            (table.OwnProblem != null ? $" Your own list can't be read ({table.OwnProblem}), so it is not used."
             : table.OwnNames > 0 ? $" Your own list adds {table.OwnNames}." : "");
        CategoryNames.Text = string.Join("  ·  ", names);
    }

    private async void CategoryUpdate_Click(object sender, RoutedEventArgs e)
    {
        CategoryUpdateButton.IsEnabled = false;
        Tell(CategoryStatus, "Asking GitHub…");
        try { Tell(CategoryStatus, await Categories.UpdateFromGitHub()); }
        finally { CategoryUpdateButton.IsEnabled = true; }
        ShowCategories();
    }

    private void CategoryEdit_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Categories.EnsureOwnFile();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{Categories.OwnPath}\"") { UseShellExecute = true });
            Tell(CategoryStatus, $"Opened {Categories.OwnPath}. Save it, then press Auto-group: the file is read again each time.");
        }
        catch (Exception ex) { Tell(CategoryStatus, $"Couldn't open {Categories.OwnPath}: {ex.Message}"); }
    }

    private void CategoryPage_Click(object sender, RoutedEventArgs e) => AppInfo.Open(AppInfo.CategoriesPage);
    private void ProjectPage_Click(object sender, RoutedEventArgs e) => AppInfo.Open(AppInfo.RepoUrl);
    private void ReportProblem_Click(object sender, RoutedEventArgs e) => AppInfo.Open(AppInfo.IssuesUrl);

    private async void UpdateCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_updateFound) { AppInfo.Open(AppInfo.ReleasesUrl); return; }
        UpdateButton.IsEnabled = false;
        Tell(UpdateStatus, "Asking GitHub…");
        try
        {
            var (text, newer) = await Categories.CheckForUpdate();
            Tell(UpdateStatus, text);
            if (newer)
            {
                _updateFound = true;
                UpdateButton.Content = "Open the download page";
            }
        }
        finally { UpdateButton.IsEnabled = true; }
    }

    private void Option_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = App.Config;
        cfg.OpenOnHover = HoverBox.IsChecked == true;
        cfg.HideGrouped = HideBox.IsChecked == true;
        cfg.RestoreOnExit = RestoreBox.IsChecked == true;
        cfg.ShowNames = NamesBox.IsChecked == true;
        cfg.CloseAfterClick = CloseBox.IsChecked == true;
        HoverSeg.IsEnabled = cfg.OpenOnHover;
        HoverSeg.Opacity = cfg.OpenOnHover ? 1 : 0.5;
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
