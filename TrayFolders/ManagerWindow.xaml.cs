using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace TrayFolders;

internal sealed class IconRow
{
    public required TrayRegEntry Entry { get; init; }
    public bool Excluded { get; init; }
    public string SkipName => Ui.Text("Skip") + " " + Title;
    public string Title => Entry.Title;
    public string Sub { get; init; } = "";
    public ImageSource? Picture { get; init; }
    public string Badge { get; init; } = "";
    public Visibility BadgeVisibility => Badge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>An app with no icon in the tray now: its icon is faded and its name quieter (still readable).</summary>
    public double IconOpacity { get; init; } = 1;
    public bool Faded => IconOpacity < 1;
    /// <summary>The part of the list the row stands in: in the tray at this moment, or not.</summary>
    public string Group { get; init; } = "";
}

internal sealed class Chip
{
    public required Folder Folder { get; init; }
    public required FolderItem Item { get; init; }
    /// <summary>The name on the chip: the user's own for the icon, or the app's.</summary>
    public string Title => Item.ShownName;
    /// <summary>The pencil: give the icon a name of one's own, or change it. The app's own name stays in view here.</summary>
    public string RenameTip => Item.HasOwnName ? $"Rename. The app calls it: {Item.Title}" : "Give it a name of your own";
    public string RenameName => $"Rename {Title}";
    /// <summary>The box the name is typed in, in place of the name.</summary>
    public string NameBoxTip => $"The app calls it: {Item.Title}\nType a name and press Enter; Esc keeps the one it had. Left empty, the app's own name is used.";
    public string NameBoxName => $"Name for {Item.Title}";
    public ImageSource? Picture { get; init; }
    /// <summary>The app is not running: its icon is faded and its name quieter (still readable).</summary>
    public double IconOpacity { get; init; } = 1;
    public bool Faded => IconOpacity < 1;
    public string Tip { get; init; } = "";
    /// <summary>While its app is not running, this icon is left out of the folder (its own switch, or the setting for all).</summary>
    public bool Hides { get; init; }
    /// <summary>The switch on the chip: an eye, crossed out when the icon hides. Not to be pressed while the setting for all is on.</summary>
    public string EyeGlyph => Hides ? "\uED1A" : "\uE7B3";
    public Brush EyeBrush => Themes.Brush(Hides ? "AccentText" : "InkSoft");
    public bool EyeEnabled { get; init; } = true;
    public string EyeTip { get; init; } = "";
    /// <summary>What a screen reader calls the eye: what a press does.</summary>
    public string EyeName => !EyeEnabled ? $"{Title}: left out while closed, as set for all icons"
                           : Hides ? $"Keep {Title} in the folder while it is closed"
                                   : $"Leave {Title} out of the folder while it is closed";
}

internal sealed class FolderCard
{
    public required Folder Folder { get; init; }
    public string Name => Folder.Name;
    public List<Chip> Items { get; init; } = new();
    public ImageSource? Preview { get; init; }
    public string IconTip { get; init; } = "";
    public Visibility EmptyVisibility => Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>What an empty folder's card says. One set to show its single icon itself has no icon in the tray yet.</summary>
    public string EmptyText => Folder.ShowSingleIcon && !Hidden
        ? "Empty, so it has no icon in the tray. Add icons from the list on the left."
        : "Empty. Add icons from the list on the left.";
    // hidden: the folder has no icon in the tray
    public bool Hidden => Folder.Hidden;
    public string EyeGlyph => Hidden ? "\uED1A" : "\uE7B3";
    public Brush EyeBrush => Themes.Brush(Hidden ? "AccentText" : "InkSoft");
    public string EyeTip => Hidden ? "Hidden: this folder has no icon in the tray. Click to show it again."
                          : Folder.ShowsItsIcon ? "No icon of its own in the tray: this folder shows its single icon itself (the box below).\nClick to hide the folder: the icons in it stay out of the tray too."
                          : !Folder.HasTrayIcon ? "Empty, so it has no icon in the tray: an icon put in it shows itself until a second one joins.\nClick to hide this folder."
                                   : "Shown in the tray. Click to hide this folder: no icon for it in the tray,\nand the icons in it stay out of the tray too.";
    /// <summary>What a screen reader calls the eye: what a press does.</summary>
    public string EyeName => Hidden ? $"Show {Name} in the tray again" : $"Hide {Name} from the tray";
    // faded while the folder has no icon of its own in the tray: hidden, or showing its one icon itself
    public double IconOpacity => Folder.HasTrayIcon ? 1 : 0.4;
    public string HiddenNote { get; init; } = "";
    public Visibility HiddenVisibility => Hidden ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>
    /// The box "Show the icon itself": only on a folder that holds a single icon and is not hidden. Ticked, that
    /// icon is in the tray as it is and the folder has no icon of its own.
    /// </summary>
    public bool ShowsSingle => Folder.ShowSingleIcon;
    public Visibility SingleVisibility => Folder.Items.Count == 1 && !Hidden ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>What a screen reader calls the box: which icon and which folder.</summary>
    public string SingleName => $"Show {Folder.Items.FirstOrDefault()?.ShownName ?? "the icon"} itself in the tray, not the folder {Name}";
    public string SingleTip => ShowsSingle
        ? "Ticked: this one icon is in the tray as it is, and the folder has no icon of its own.\nOnce a second icon joins, it is an ordinary folder from then on.\nUntick to show the folder now."
        : "Unticked: the folder is shown in the tray with this one icon in it.\nTick to have the icon itself in the tray until a second one joins.";
    /// <summary>Under the folder's icons, when one of them is security software: it is named, and that it stays in the tray.</summary>
    public string SecurityNote { get; init; } = "";
    public Visibility SecurityVisibility => SecurityNote.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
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
    /// <summary>What a screen reader says after the name: "in use" for the theme in use, as the frame shows it.</summary>
    public string Status { get; init; } = "";
    /// <summary>Only on "Your own": the sign that a click opens the colour picker.</summary>
    public string Glyph { get; init; } = "";
    public Brush GlyphInk { get; init; } = Brushes.White;
}

/// <summary>One highlight colour on the settings page. No <see cref="Hex"/>: the theme's own.</summary>
internal sealed class AccentChoice
{
    public required string Hex { get; init; }
    public string Name { get; init; } = "";
    public Brush Fill { get; init; } = Brushes.Transparent;
    public Brush Ring { get; init; } = Brushes.Transparent;
    /// <summary>What a screen reader says after the name: "in use" for the colour in use, as the ring shows it.</summary>
    public string Status { get; init; } = "";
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
    private List<string> _behindArrow = new();   // icons behind Windows' ^ arrow with no folder icon to reach them by
    private string? _folderNote;                 // the "no folder icon in the tray" note as last worked out (see Changed)
    private string? _folderNotePutAway;          // that note, put away with OK: not said again while it holds
    private string _rowsSignature = "";
    private string _cardsSignature = "";  // everything the folder cards on screen show (see CardsSignature)
    private bool _cardsForce = true;      // a change made in this window: draw the cards anew at the next reload
    private bool _cardsPending;           // the cards are behind, held back while a name was typed
    private TextBox? _editingName;        // the folder name box that has the focus, or an icon's name box while it is open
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
        Ui.Apply(App.Config.Language);
        InitializeComponent();
        ShowSelection();
        SyncOptions();
        ShowIntro();
        VersionText.Text = $"Tray Folders {AppInfo.Version}";
        ShowOnline();
        if (App.Instance.AvailableRelease is string release) ShowUpdate(release);
        SourceInitialized += (_, _) => ShowDetails();
        DpiChanged += (_, _) => ShowDetails();
        ShowDetails();
        ShowCategories();
        _loading = false;
        PreviewNote.Text = Ui.Text(PreviewHint);
        SizeChanged += (_, _) => FitPreview();
        SourceInitialized += (_, _) => ApplyTitleBar();
        Loaded += (_, _) =>
        {
            RecheckTray();
            if (!App.Config.SeenIntro) StartTour();
        };
        Closed += (_, _) => _recheck?.Stop();
        Activated += (_, _) =>
        {
            ShowChevron();   // it can be changed in Windows' settings too
            ShowProblems();  // and what Windows refused about it is settled if the arrow is now as asked
            // apps come and go while we are in the background
            if (Environment.TickCount64 - _lastReload > 4000) Reload();
        };
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The two parts of the list of tray icons.</summary>
    internal const string TrayNow = "In the tray now", NotInTray = "Not in the tray now";

    /// <summary>Said on a folder's card, and in the tooltip of the icon it is about (see <see cref="Categorizer.IsSecuritySoftware(FolderItem)"/>).</summary>
    internal const string SecurityStays = "Security software always stays in the tray.";

    internal static Folder? FolderFor(IEnumerable<TrayRegEntry> group, AppConfig cfg)
    {
        foreach (var e in group)
            foreach (var f in cfg.Folders)
                if (f.Items.Any(i => i.RegKey == e.Key || (Same(i.ExePath, e.ExePath) && Same(i.Title, e.Title))))
                    return f;
        return null;
    }

    // Reading the taskbar takes a few tenths of a second, too long to do after every change made in this
    // window (each one redraws the lists). What it shows is kept for a few seconds.
    private static readonly object VisibleSync = new();
    private static HashSet<string> _visibleKeys = new();
    private static long _visibleAt = long.MinValue / 2;

    private static HashSet<string> VisibleInTray(List<TrayRegEntry> all, HashSet<string> up)
    {
        lock (VisibleSync)
        {
            if (Environment.TickCount64 - _visibleAt < 5000) return _visibleKeys;
            try { _visibleKeys = TrayAutomation.KeysVisibleInTray(all, up, App.Config); }
            catch { _visibleKeys = new(); /* the taskbar could not be read: go by the rest */ }
            _visibleAt = Environment.TickCount64;
            return _visibleKeys;
        }
    }

    internal async void Reload()
    {
        int ver = ++_version;
        _lastReload = Environment.TickCount64;
        ShowProblems();
        ShowNotice();
        ShowIntro();
        var cfg = App.Config;
        List<TrayRegEntry> entries;
        HashSet<string> running;
        HashSet<string> placed;   // the records Explorer has an icon for at this moment
        try
        {
            (entries, running, placed) = await Task.Run(() =>
            {
                var all = TrayRegistry.ReadAll();
                var up = ProcessSnapshot.RunningPaths();
                // Windows keeps a record of every icon an app has ever shown. Which of them are in the tray right
                // now (or behind its ^ arrow) is another matter: a running app need not show its icon (one that
                // runs in the background as a service does not). Explorer and the apps' own word say which are
                // there; what is plainly visible in the tray counts too, found by its place or by its name.
                var there = IconLocator.PresentKeys(all.Where(e => up.Contains(e.ExePath)).ToList());
                there.UnionWith(VisibleInTray(all, up));
                return (all, up, there);
            });
        }
        catch { return; }
        if (ver != _version || !ReferenceEquals(cfg, App.Config)) return;
        if (TrayRegistry.Relink(cfg, entries))
        {
            SaveAndShow();
            return;
        }
        bool first = _entries.Count == 0 && entries.Count > 0;
        _entries = entries;
        if (first) ShowPreview(fade: false);   // the preview's pictures come from these records

        string self = Environment.ProcessPath ?? "";
        bool showAll = ShowAllBox.IsChecked == true;
        string filter = SearchBox.Text.Trim();

        var rows = new List<(IconRow row, int order)>();
        var behind = new List<string>();
        foreach (var g in entries.Where(e => !Same(e.ExePath, self))
                                 .GroupBy(e => e.ExePath.ToLowerInvariant() + "\n" + e.Title.ToLowerInvariant()))
        {
            var rep = g.OrderByDescending(e => e.IconPng?.Length ?? 0).First();
            bool isRunning = running.Contains(rep.ExePath);
            bool hasIcon = g.Any(e => placed.Contains(e.Key));
            Folder? folder = FolderFor(g, cfg);
            // behind Windows' ^ arrow and in no folder, or in one that shows its single icon itself (no folder icon
            // to reach it by): out of reach while that arrow is switched off
            if (hasIcon && (folder == null || folder.ShowsItsIcon) && g.Where(e => placed.Contains(e.Key)).All(e => e.IsPromoted != true))
                behind.Add(Matcher.FirstLine(rep.Title));
            if (!isRunning && !showAll && folder == null) continue;
            if (filter.Length > 0 &&
                !rep.Title.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !rep.ExeName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            rows.Add((new IconRow
            {
                Entry = rep,
                Excluded = AutoGrouping.Excluded(cfg, rep),
                Sub = rep.ExeName + (hasIcon ? "" : "  ·  " + Ui.Text(isRunning ? "running, no icon found" : "not running")),
                Picture = Gfx.Picture(rep),
                Badge = folder?.Name ?? "",
                IconOpacity = hasIcon ? 1 : isRunning ? 0.75 : 0.55,
                Group = Ui.Text(hasIcon ? TrayNow : NotInTray),
            }, (hasIcon ? 0 : 4) + (folder != null ? 2 : 0) + (isRunning ? 0 : 1)));
        }
        _behindArrow = behind.Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        ShowChevron();
        var sorted = rows.OrderBy(r => r.order).ThenBy(r => r.row.Title, StringComparer.CurrentCultureIgnoreCase)
                         .Select(r => r.row).ToList();

        // only swap the list when something changed, so selection and scroll position survive
        string signature = string.Join("|", sorted.Select(r => $"{r.Entry.Key}:{r.Badge}:{r.IconOpacity}:{r.Group}:{r.Excluded}"));
        if (signature != _rowsSignature)
        {
            var selected = IconList.SelectedItems.Cast<IconRow>().Select(r => r.Entry.Key).ToHashSet();
            _rowsSignature = signature;
            var view = new ListCollectionView(sorted);   // in its two parts, each under its heading
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(IconRow.Group)));
            IconList.ItemsSource = view;
            foreach (var r in sorted.Where(r => selected.Contains(r.Entry.Key))) IconList.SelectedItems.Add(r);
        }

        int size = PreviewPixels();
        bool light = Gfx.TaskbarIsLight();   // the previews sit on a backdrop in the taskbar's tone
        bool arrowOff = TrayChevron.IsHidden;
        var cards = cfg.Folders.Select(f =>
        {
            var pics = f.Items.Select(i => Gfx.PictureFor(i, entries)).ToList();
            // security software put in a folder by hand: it can be clicked there, and is never hidden from the tray
            var secure = f.Items.Where(i => Categorizer.IsSecuritySoftware(i)).ToList();
            return new FolderCard
            {
                Folder = f,
                Marked = f.Id == _markedId,
                Preview = Preview(Gfx.FolderIcon(f, pics, size, light)),
                IconTip = IconTip(f, size),
                HiddenNote = "Hidden: no icon for this folder in the tray." +
                             (cfg.HideGrouped ? arrowOff ? " The icons in it stay out of the tray, and with Windows' ^ arrow off they show nowhere."
                                                         : " The icons in it stay out of the tray; Windows keeps them behind its ^ arrow."
                                              : " The icons in it are in the tray as usual (“Hide grouped icons from the tray” is off)."),
                SecurityNote = secure.Count == 0 ? "" : string.Join(", ", secure.Select(i => i.ShownName)) + ": " + SecurityStays,
                Items = f.Items.Select((i, n) =>
                {
                    // open: its icon is in the tray now. An app can run without it (in the background, as a service)
                    bool up = TrayRegistry.Siblings(entries, i).Any(e => placed.Contains(e.Key));
                    bool background = !up && running.Contains(i.ExePath);
                    bool all = App.Config.HideClosedApps, hides = all || i.HideWhenClosed;
                    return new Chip
                    {
                        Folder = f, Item = i, Picture = pics[n],
                        IconOpacity = up ? 1 : 0.55,
                        Tip = (i.HasOwnName ? $"The app calls it: {i.Title}\n" : "") + i.ExePath + (up ? ""
                                           : (background ? "\nRuns in the background, without a tray icon." : "\nNot running.") +
                                             (hides ? " Left out of the folder until its icon is back." : " Clicking it in the folder starts the app.")) +
                              (secure.Contains(i) ? "\n" + SecurityStays : ""),
                        Hides = hides,
                        EyeEnabled = !all,
                        EyeTip = all ? "Left out of the folder while this app is closed:\n“Hide icons of apps that are not running” is on (Settings page)."
                               : hides ? "While this app is closed (no tray icon), its icon is left out of the folder.\nClick to keep it there, faded."
                                       : "While this app is closed (no tray icon), its icon stays in the folder, faded.\nClick to leave it out instead.",
                    };
                }).ToList(),
            };
        }).ToList();
        // Only draw the cards anew when something on them changed: a name being typed keeps its box, the list
        // keeps its place and a tooltip stays open. A change made in this window always redraws (_cardsForce).
        // Anything else waits while a name is typed, and follows once its box is left (_cardsPending).
        string cardsSignature = CardsSignature(cards, entries, size, light, arrowOff);
        bool cardsChanged = cardsSignature != _cardsSignature || !SameObjects(FolderList.ItemsSource as List<FolderCard>, cards);
        if (_cardsForce || (cardsChanged && !EditingName()))
        {
            // the flags first: taking away a box that has the focus can raise its LostFocus during the swap
            _cardsSignature = cardsSignature;
            _cardsForce = _cardsPending = false;
            _editingName = null;
            var keyboard = IsActive ? CardPlace(Keyboard.FocusedElement as DependencyObject) : null;
            FolderList.ItemsSource = cards;
            if (keyboard is { } place) KeyboardBack(place);   // it stays on the same control of the new card
        }
        else _cardsPending = cardsChanged;
        NoFoldersHint.Visibility = cfg.Folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var reveal = _reveal ? (FolderList.ItemsSource as List<FolderCard>)?.FirstOrDefault(c => c.Folder.Id == _markedId) : null;
        _reveal = false;
        BringIntoView(reveal);

        await UpdateBanner(entries, running, ver);
        if (ver == _version) BringIntoView(reveal);   // the banner may just have taken room from the list
    }

    /// <summary>
    /// Everything the folder cards show, in one string: the settings that shape a folder's icon and notes, the
    /// theme's colours a card takes when it is made, and per folder and per icon what is written or drawn.
    /// An icon's picture counts by the size of the snapshots Windows keeps of it, so a new picture counts too, and
    /// so does a new picture its app gave it (live icons).
    /// </summary>
    private static string CardsSignature(List<FolderCard> cards, List<TrayRegEntry> entries, int size, bool light, bool arrowOff)
    {
        var cfg = App.Config;
        var s = new System.Text.StringBuilder();
        s.Append($"{size}|{light}|{arrowOff}|{cfg.HideGrouped}|{cfg.HideClosedApps}");
        s.Append($"|{cfg.FolderIconStyle}|{cfg.FolderIconColor}|{cfg.FolderIconTransparency}|{cfg.FolderIconPadding}");
        foreach (string key in new[] { "Accent", "AccentSoft", "AccentText", "PanelBg", "Edge", "InkSoft" })
            s.Append('|').Append(Themes.Brush(key));
        foreach (var card in cards)
        {
            var f = card.Folder;
            s.Append($"\n{f.Id}|{f.Name}|{f.Hidden}|{f.ShowSingleIcon}|{f.Icon}|{f.SymbolColor}|{card.Marked}|{card.IconTip}|{card.HiddenNote}|{card.SecurityNote}");
            foreach (var chip in card.Items)
            {
                var i = chip.Item;
                s.Append($"\n  {i.RegKey}|{i.ExePath}|{i.Title}|{i.Name}|{chip.IconOpacity}|{chip.Hides}|{chip.EyeEnabled}|{chip.Tip}|")
                 .Append(TrayRegistry.Siblings(entries, i).Sum(e => e.IconPng?.Length ?? 0)).Append('|')
                 .Append(Gfx.LiveFor(i, entries) is { } live ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(live) : 0);
            }
        }
        return s.ToString();
    }

    /// <summary>
    /// The cards on screen stand for these very folders and icons, in this order. Settings read anew hold new
    /// objects: cards made for the old ones would change nothing that is saved when clicked.
    /// </summary>
    private static bool SameObjects(List<FolderCard>? shown, List<FolderCard> cards)
    {
        if (shown == null || shown.Count != cards.Count) return false;
        for (int n = 0; n < cards.Count; n++)
        {
            if (!ReferenceEquals(shown[n].Folder, cards[n].Folder) || shown[n].Items.Count != cards[n].Items.Count) return false;
            for (int k = 0; k < cards[n].Items.Count; k++)
                if (!ReferenceEquals(shown[n].Items[k].Item, cards[n].Items[k].Item)) return false;
        }
        return true;
    }

    /// <summary>
    /// A folder's name is being typed: its box has the focus in the window that is in front, or it holds text
    /// that is not the folder's name yet (the window was left while typing). Or an icon's name box is open.
    /// Drawing the cards anew would take the box away, and the text and the caret with it.
    /// </summary>
    private bool EditingName()
    {
        var box = _editingName;
        if (box == null || !box.IsLoaded) return false;
        if (box.DataContext is Chip) return box.Visibility == Visibility.Visible;
        return (IsActive && box.IsKeyboardFocusWithin) || box.Text.Trim() != (box.DataContext as FolderCard)?.Folder.Name;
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
            App.Instance.TrayRetried = false;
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

        int foldersHidden = FoldersBehindArrow(cfg.Folders, visibleNames);
        // icons that show because Windows refused to hide them are the other strip's to explain: no restart helps.
        // Security software shows on purpose: the folder's card says so. So does the one icon of a folder that
        // shows it itself.
        int itemsShowing = cfg.HideGrouped && App.TrayProblem == null
            ? cfg.GroupedItems.Count(i => !Categorizer.IsSecuritySoftware(i) && TrayRegistry.Siblings(entries, i).Any(e => visibleKeys.Contains(e.Key)))
            : 0;
        // Explorer often applies a change by itself within a few seconds: only speak up once it clearly has not
        bool settling = Environment.TickCount64 - _lastChange < SettleMs;
        if ((foldersHidden == 0 && itemsShowing == 0) || settling)
        {
            if (!settling) App.Instance.TrayRetried = false;
            Banner.Visibility = Visibility.Collapsed;
            return;
        }
        ShowTrayWarning(foldersHidden, itemsShowing, TrayChevron.IsHidden);
    }

    private void ShowTrayWarning(int foldersHidden, int itemsShowing, bool arrowOff)
    {
        bool retried = App.Instance.TrayRetried;
        RestartButton.Content = Ui.Text(retried ? "Restart Explorer…" : "Restart Tray Folders");
        BannerText.Text = retried ? BannerMessage(foldersHidden, itemsShowing, arrowOff)
            : Ui.Text("Windows has not applied the tray changes. Restart Tray Folders to try again. This window will reopen.");
        Banner.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// The folders whose icon should be in the tray and is not among the names the tray shows. A folder the user
    /// hid has no icon on purpose, nor has one that shows its single icon itself. The tray shows a name cut where
    /// the folder icon's tooltip is cut.
    /// </summary>
    internal static int FoldersBehindArrow(IEnumerable<Folder> folders, ICollection<string> visibleNames) =>
        folders.Count(f => f.HasTrayIcon && !visibleNames.Contains(f.Name.Length <= TrayHost.TipMax ? f.Name : f.Name[..TrayHost.TipMax]));

    /// <summary>
    /// What the yellow banner says. Dragging the icons is the gentle way and comes first; restarting Explorer
    /// is offered after it. With Windows' ^ arrow off there is nowhere to drag them, so only the restart helps.
    /// </summary>
    internal static string BannerMessage(int foldersBehind, int itemsShowing, bool arrowOff)
    {
        var parts = new List<string>();
        if (foldersBehind > 0)
            parts.Add(foldersBehind == 1 ? "1 folder icon is still inside the ^ hidden-icons area"
                                         : $"{foldersBehind} folder icons are still inside the ^ hidden-icons area");
        if (itemsShowing > 0)
            parts.Add(itemsShowing == 1 ? "1 grouped icon is still showing in the tray"
                                        : $"{itemsShowing} grouped icons are still showing in the tray");
        return string.Join(" and ", parts) +
               (arrowOff
                   ? ". Windows has not applied the change by itself, and with its ^ arrow off the icons cannot be dragged there: " +
                     "restart Explorer (the button here), or sign out and in again."
                   : ". Windows has not applied the change by itself. You can drag icons in or out of the ^ area yourself; " +
                     "restarting Explorer (the button here) or signing out and in again applies it too.");
    }

    /// <summary>A change made in this window: it is saved and applied, and the folder cards are drawn anew at once.</summary>
    private void Changed()
    {
        _cardsForce = true;
        SaveAndShow();
        // whatever took the last folder icon out of the tray (hiding, the box, a removed, moved or deleted icon or
        // folder, Auto-group), the window says what that means, and takes it back once a folder icon is there
        // again. Another message on the line, such as an error just said, is not covered over. Put away with OK, it
        // is not said again while it holds, and the same note is not said (nor read out) again at each change.
        string? note = NoFolderIconNote();
        bool lineIsNote = _folderNote != null && StatusLine.Text == _folderNote;
        if (note != null && note != _folderNotePutAway && (StatusLine.Text.Length == 0 || lineIsNote))
        {
            if (StatusLine.Text != note) Say(note);
        }
        else if (note == null && lineIsNote) Say(null);
        if (note != _folderNotePutAway) _folderNotePutAway = null;   // another note, or none: it may be said again later
        _folderNote = note;
    }

    /// <summary>
    /// Saves and applies a change, and reads the lists again, now and while Explorer settles. The folder cards
    /// are drawn anew only if something on them differs and no name is being typed (see <see cref="Reload"/>).
    /// </summary>
    private void SaveAndShow()
    {
        App.Instance.ConfigChanged();
        RecheckTray();
    }

    internal void RecheckTray()
    {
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
    }

    /// <summary>
    /// The strip above both pages that says what Windows refused: changes to the tray icons, the switch of its
    /// ^ arrow, or saving the settings. Each of the three is forgotten where it is kept as soon as a later try
    /// works, so the strip goes away by itself.
    /// </summary>
    private void ShowProblems()
    {
        var said = new List<string>();
        if (App.TrayProblem != null) said.Add(App.TrayProblem);
        if (TrayChevron.Problem is { } arrow) said.Add(arrow);
        if (AppConfig.SaveError != null)
            said.Add($"Your folders and settings could not be saved to {AppConfig.FilePath} and will be lost when the app closes: {AppConfig.SaveError}");
        if (said.Count > 0) said.Add("Security software can block these changes: see “Antivirus” on the Troubleshooting page.");
        ProblemText.Text = string.Join("\n", said);
        ProblemStrip.Visibility = said.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ProblemRetry_Click(object sender, RoutedEventArgs e)
    {
        // the arrow is not the way it was asked for, so what was asked for is the opposite of how it is
        if (TrayChevron.Problem != null) SetArrow(!TrayChevron.IsHidden);
        Changed();   // saves the settings and goes over the tray icons once more
    }

    private void ProblemPage_Click(object sender, RoutedEventArgs e) => AppInfo.Open(AppInfo.TroubleshootingUrl);

    /// <summary>
    /// The strip that says what the app found at its start. What happened to the settings file when it was
    /// read (<see cref="AppConfig.LoadNotice"/>): an older version of the app had rewritten it, or it was
    /// damaged or missing. And that the last run did not end the normal way and left icons hidden
    /// (<see cref="App.StartNotice"/>). It is said once: "OK" puts it away for good.
    /// </summary>
    private void ShowNotice()
    {
        var said = new[] { AppConfig.LoadNotice, App.StartNotice }.Where(s => s != null).ToList();
        NoticeText.Text = string.Join("\n", said);
        NoticeStrip.Visibility = said.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NoticeOk_Click(object sender, RoutedEventArgs e)
    {
        KeepKeyboard(NoticeOk);
        AppConfig.LoadNotice = null;
        App.StartNotice = null;
        ShowNotice();
    }

    /// <summary>
    /// The card at the top of the Folders page that says what the app changes in Windows and how to undo it.
    /// Also available from Help and feedback after the first-run tour.
    /// </summary>
    private bool _showChanges;

    private void WindowsChanges_Click(object sender, RoutedEventArgs e)
    {
        _showChanges = true;
        FoldersTab.IsChecked = true;
        ShowIntro();
        IntroOk.Focus();
    }

    private void ShowIntro() => IntroCard.Visibility = (!_showChanges && App.Config.SeenIntro) || Tour.Visibility == Visibility.Visible
        ? Visibility.Collapsed : Visibility.Visible;

    private void IntroOk_Click(object sender, RoutedEventArgs e)
    {
        KeepKeyboard(IntroOk);
        _showChanges = false;
        App.Config.SeenIntro = true;
        App.Config.Save();
        ShowIntro();
        ShowProblems();   // a save that failed is said in the strip
    }

    private static void Tell(TextBlock where, string? text)
    {
        where.Text = text ?? "";
        where.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Says in the line above both pages what came of what was just done, or why it did nothing; null takes it
    /// away. A screen reader reads it out (the line is a live region).
    /// </summary>
    private void Say(string? text)
    {
        StatusLine.Text = text ?? "";
        StatusBar.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        if (!string.IsNullOrEmpty(text) && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(StatusLine)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void StatusOk_Click(object sender, RoutedEventArgs e)
    {
        if (_folderNote != null && StatusLine.Text == _folderNote) _folderNotePutAway = _folderNote;
        KeepKeyboard(StatusOk);
        Say(null);
    }

    /// <summary>
    /// Before the part a button is on goes away (OK on a message, "Got it" on the intro), the keyboard moves on to
    /// the next control, rather than to the window, where it would lose its place.
    /// </summary>
    private static void KeepKeyboard(Button gone)
    {
        if (gone.IsKeyboardFocused) gone.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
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
            bool IsThis(FolderItem i) => i.RegKey == e.Key || (Same(i.ExePath, e.ExePath) && Same(i.Title, e.Title));
            // an icon lives in one folder: take it out of wherever it was, and keep what was set for it there (a
            // name of its own too). The app's name is brought up to date: the icon is found by it.
            var item = cfg.Folders.SelectMany(f => f.Items).FirstOrDefault(IsThis) ?? new FolderItem();
            foreach (var f in cfg.Folders)
                f.Items.RemoveAll(IsThis);
            item.RegKey = e.Key; item.ExePath = e.ExePath; item.Title = e.Title;
            folder.Items.Add(item);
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
        bool keyboard = AutoGroupButton.IsKeyboardFocused;   // the button is switched off meanwhile, which takes the keyboard off it
        AutoGroupButton.IsEnabled = false;
        try
        {
            var cfg = App.Config;
            List<TrayRegEntry> visible;
            try { visible = await Task.Run(() => TrayAutomation.EntriesVisibleInTray(cfg)); }
            catch { visible = new(); }
            if (visible.Count == 0)
            {
                // Auto-group answers in a dialog, as with its preview: the answer to the button, where it is seen.
                // No icon at all is not "all grouped": every icon is behind the arrow (where Windows 11 puts new
                // ones), or the tray could not be read (Explorer starting, or not answering)
                MessageBox.Show(this, "Auto-group found no icons in the tray itself, so it did nothing. It sorts the icons " +
                                      "shown in the tray, not those behind Windows' ^ arrow: drag the ones you want sorted out " +
                                      "of the ^ area first. If there are icons in the tray, Windows did not answer: try again " +
                                      "in a moment.",
                                "Tray Folders – Auto-group", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (cfg != App.Config) return;
            var loose = AutoGrouping.Candidates(cfg, visible);
            var plan = Categorizer.Plan(loose, cfg.Folders);
            if (plan.Folders.Count == 0)
            {
                MessageBox.Show(this, loose.Count == 0
                        ? "All visible icons are already grouped or excluded. Untick Skip to include an icon."
                        : "Auto-group left every ungrouped icon where it is: security software, Windows' own icons and " +
                          "those on the leave-alone list stay in the tray.",
                    "Tray Folders – Auto-group", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(this, PlanPreview(plan), "Tray Folders – Auto-group",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

            // A background scan may have grouped one of these while the confirmation was open.
            if (cfg != App.Config) return;
            foreach (var group in plan.Folders)
                group.Icons.RemoveAll(icon => AutoGrouping.Excluded(cfg, icon) || FolderFor(new[] { icon }, cfg) != null);
            plan.Folders.RemoveAll(group => group.Icons.Count == 0);
            ApplyPlan(plan, cfg);
            Say(null);
            Changed();
        }
        finally
        {
            AutoGroupButton.IsEnabled = true;
            if (keyboard) AutoGroupButton.Focus();
        }
    }

    /// <summary>What Auto-group asks before it changes anything: each folder and what goes in it, and what stays.</summary>
    internal static string PlanPreview(GroupPlan plan)
    {
        int count = plan.Folders.Sum(p => p.Icons.Count);
        var text = new System.Text.StringBuilder();
        text.AppendLine($"Auto-group would put {count} icon{(count == 1 ? "" : "s")} into {plan.Folders.Count} " +
                        $"folder{(plan.Folders.Count == 1 ? "" : "s")}:");
        text.AppendLine();
        foreach (var p in plan.Folders)
        {
            string what = p.Target != null ? " (your existing folder)" : p.Icons.Count == 1 ? " (new, one icon)" : "";
            text.AppendLine($"{p.Folder}{what}:  {string.Join(", ", p.Icons.Select(i => i.Title))}");
        }
        if (plan.Folders.Any(p => p.Target == null && p.Icons.Count == 1))
        {
            text.AppendLine();
            text.AppendLine("A new folder with one icon shows that icon itself in the tray, as it is now, until a second " +
                            "icon joins it. To see it as a folder anyway, untick “Show the icon itself” on its card.");
        }
        if (plan.Left.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"Left in the tray:  {string.Join(", ", plan.Left.Select(i => i.Title))}");
        }
        text.AppendLine();
        text.Append("Go ahead? You can rename the folders, move icons between them or delete them afterwards.");
        return text.ToString();
    }

    /// <summary>
    /// Carry out what Auto-group proposed: the icons go into the user's folders, or into new ones. A new folder
    /// made for a single icon shows that icon itself in the tray (<see cref="Folder.ShowSingleIcon"/>).
    /// </summary>
    internal static void ApplyPlan(GroupPlan plan, AppConfig cfg)
    {
        foreach (var p in plan.Folders)
        {
            var folder = p.Target != null && cfg.Folders.Contains(p.Target) ? p.Target : null;
            if (folder == null)
            {
                folder = cfg.AddFolder(p.Folder);
                folder.ShowSingleIcon = p.Icons.Count == 1;
            }
            foreach (var en in p.Icons)
                folder.Items.Add(new FolderItem { RegKey = en.Key, ExePath = en.ExePath, Title = en.Title });
        }
    }

    /// <summary>
    /// Said when there are folders and none has an icon of its own in the tray any more. With a hidden folder the
    /// app keeps running, and with no icon of it to click, the way back to this window is to start it again.
    /// With only folders that show their single icon itself, it has nothing to do in the tray, and closing the
    /// window closes it (<see cref="App.ExitsWhenWindowCloses"/>). Null while a folder has an icon in the tray.
    /// </summary>
    internal static string? NoFolderIconNote()
    {
        var cfg = App.Config;
        if (cfg.AutoGroupNew && !cfg.Folders.Any(f => f.HasTrayIcon))
            return Ui.Text("Tray Folders will keep checking for new icons. Start it again to reopen this window.");
        if (cfg.Folders.Count == 0 || cfg.Folders.Any(f => f.HasTrayIcon)) return null;
        const string keepsRunning = " It keeps running: start Tray Folders again to get back to this window, or press “Exit Tray Folders” above to stop it.";
        if (cfg.Folders.All(f => f.Hidden)) return "Every folder is hidden now, so nothing of Tray Folders is in the tray." + keepsRunning;
        if (cfg.HasTrayWork) return "No folder has an icon of its own in the tray now, so nothing of Tray Folders is in the tray." + keepsRunning;
        string each = cfg.Folders.Any(f => f.Items.Count == 0) ? "each shows its single icon itself or is empty" : "each shows its single icon itself";
        return $"No folder has an icon of its own in the tray now: {each}. Tray Folders has nothing to do in the tray, " +
               "so closing this window closes it too.";
    }

    private void AddSelected_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FolderCard card)
            AddToFolder(card.Folder, IconList.SelectedItems.Cast<IconRow>().ToList());
    }

    private void IconList_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowSelection();

    /// <summary>The "add" button on every folder says how many icons are selected, and is off while none is.</summary>
    private void ShowSelection()
    {
        int n = IconList.SelectedItems.Count;
        Resources["AddSelText"] = n == 0 ? Ui.Text("Add selected icons") : n == 1 ? Ui.Text("Add the selected icon")
            : string.Format(Ui.Text("Add the {0} selected icons"), n);
        Resources["AddSelOn"] = n > 0;
    }

    /// <summary>The eye on a folder: show its icon in the tray, or not. What is in the folder stays grouped.</summary>
    private void FolderHide_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FolderCard card) return;
        card.Folder.Hidden = !card.Folder.Hidden;
        Say(null);   // Changed() says it if no folder icon is left in the tray
        Changed();
    }

    /// <summary>
    /// The box on a folder that holds a single icon: show that icon itself in the tray, or the folder. It goes by
    /// the box being ticked or not, which a click, the space bar and a screen reader's "toggle" all change
    /// (the last raises no Click). A card drawn with the box already ticked changes nothing.
    /// </summary>
    private void SingleIcon_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox { DataContext: FolderCard card } box) return;
        bool want = box.IsChecked == true;
        if (card.Folder.ShowSingleIcon == want || !App.Config.Folders.Contains(card.Folder)) return;
        card.Folder.ShowSingleIcon = want;
        Say(null);
        Changed();
    }

    /// <summary>The button at the top right: the same as Exit in a folder icon's menu.</summary>
    private void Exit_Click(object sender, RoutedEventArgs e) => App.Instance.RequestExit();

    private void DeleteFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FolderCard card) return;
        if (card.Items.Count > 0 &&
            MessageBox.Show(this, $"Delete “{card.Name}”?\n\n" +
                                  (card.Items.Count == 1 ? "Its icon goes" : $"Its {card.Items.Count} icons go") +
                                  " back to where Windows had " + (card.Items.Count == 1 ? "it" : "them") + " before.",
                "Tray Folders", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        App.Config.Folders.Remove(card.Folder);
        Say(null);
        Changed();
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not Chip chip) return;
        chip.Folder.Items.Remove(chip.Item);
        Say(null);
        Changed();
    }

    /// <summary>The eye on an icon's chip: stay in the folder (faded) or be left out while its app is not running.</summary>
    private void ChipHide_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not Chip chip) return;
        chip.Item.HideWhenClosed = !chip.Item.HideWhenClosed;
        Changed();
    }

    private void CommitName(TextBox box)
    {
        if (box.DataContext is not FolderCard card) return;
        string name = box.Text.Trim();
        if (name.Length == 0) { box.Text = card.Folder.Name; return; }
        if (name == card.Folder.Name) return;
        card.Folder.Name = name;
        // The new name is in its box already, so no redraw is forced: the box of another folder that was
        // clicked to get here keeps what is typed into it. The cards follow as soon as no name is typed.
        SaveAndShow();
    }

    private void FolderName_GotFocus(object sender, RoutedEventArgs e) => _editingName = (TextBox)sender;

    private void FolderName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(_editingName, sender)) _editingName = null;   // not if another name box has the focus already
        CommitName((TextBox)sender);
        if (_cardsPending) Reload();   // what was held back while the name was typed
    }

    // ---- a name of one's own for an icon in a folder ----
    // The pencil on an icon's chip, or a double click on the chip, puts a box where the name is. Enter, or leaving
    // the box, saves what is typed; Esc keeps the name as it was. Empty, or the app's own name, goes back to the
    // app's own. The name belongs to the icon (FolderItem.Name), so it goes along to another folder. Only the
    // window and the pop-up show it: the icon is still found by the app's own name.

    private void ChipRename_Click(object sender, RoutedEventArgs e)
    {
        if (FindParent<Panel>(sender as DependencyObject) is { DataContext: Chip } row) StartRename(row);
    }

    /// <summary>Opens the name box on a chip (<paramref name="row"/> holds the chip's name and its box), with the name in it, selected.</summary>
    private void StartRename(Panel row)
    {
        if (row.DataContext is not Chip chip) return;
        var box = row.Children.OfType<TextBox>().FirstOrDefault();
        var shown = row.Children.OfType<TextBlock>().FirstOrDefault();
        if (box == null || shown == null || box.Visibility == Visibility.Visible) return;
        if (_editingName is { DataContext: Chip } open) EndRename(open, save: true);   // one box at a time
        if (PresentationSource.FromVisual(row) == null) return;   // the cards were drawn anew meanwhile: this one is gone
        box.MaxLength = FolderItem.NameMax;
        box.Text = chip.Title;
        shown.Visibility = Visibility.Collapsed;
        box.Visibility = Visibility.Visible;
        _editingName = box;
        box.SelectAll();
        // the keyboard goes into the box; the window is in front when the pencil or the chip was clicked
        if (IsActive) box.Focus();
    }

    private void ChipName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true;
        EndRename((TextBox)sender, save: e.Key == Key.Enter, keyboard: true);
    }

    private void ChipName_LostFocus(object sender, RoutedEventArgs e) => EndRename((TextBox)sender, save: true);

    /// <summary>A press anywhere but in the open name box saves it, as leaving the box does: not every place takes the keyboard.</summary>
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_editingName is { DataContext: Chip } box && box.Visibility == Visibility.Visible &&
            !ReferenceEquals(FindParent<TextBox>(e.OriginalSource as DependencyObject), box))
            EndRename(box, save: true);
    }

    /// <summary>
    /// Closes an icon's name box: with <paramref name="save"/> what is in it becomes the icon's name, without it
    /// the name stays as it was. Closed with the keyboard, the keyboard goes to the chip's pencil.
    /// </summary>
    private void EndRename(TextBox box, bool save, bool keyboard = false)
    {
        if (box.Visibility != Visibility.Visible || box.DataContext is not Chip chip) return;   // closed already
        if (ReferenceEquals(_editingName, box)) _editingName = null;
        var row = box.Parent as Panel;
        var shown = row?.Children.OfType<TextBlock>().FirstOrDefault();
        var pencil = row?.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, "rename"));
        box.Visibility = Visibility.Collapsed;
        if (shown != null) shown.Visibility = Visibility.Visible;
        if (keyboard && IsActive) pencil?.Focus();
        // left as it was put in the box, the name stays as it was (an app's name can be longer than a name of one's own)
        string name = !save || box.Text == chip.Title ? chip.Item.Name : FolderItem.CleanName(box.Text);
        if (name == chip.Item.Title.Trim()) name = "";   // the app's own name is no name of one's own
        if (name == chip.Item.Name)
        {
            if (_cardsPending) Reload();   // what was held back while the box was open
            return;
        }
        chip.Item.Name = name;
        if (shown != null) BindingOperations.GetBindingExpression(shown, TextBlock.TextProperty)?.UpdateTarget();
        // Not drawn anew by force: the name box of a folder that was clicked to get here keeps what is typed
        // into it. The cards follow as soon as no name is typed, and the keyboard stays where it is (on the
        // pencil after Enter, or wherever Tab took it).
        SaveAndShow();
    }

    /// <summary>
    /// Where <paramref name="on"/> is in the folder cards: the folder or the icon whose control it is, and which of
    /// its controls (see <see cref="ControlsOf"/>). Null when it is not on a card.
    /// </summary>
    private (object Of, int Index)? CardPlace(DependencyObject? on)
    {
        if (on is not Control control || !FolderList.IsAncestorOf(control) || OwnerOf(control) is not { } of) return null;
        int index = ControlsOf(of).IndexOf(control);
        return index < 0 ? null : (of, index);
    }

    /// <summary>The folder or the icon a control on a card belongs to; the cards are drawn anew, these stay.</summary>
    private static object? OwnerOf(FrameworkElement el) => el.DataContext switch
    {
        Chip chip => chip.Item,
        FolderCard card => card.Folder,
        _ => null,
    };

    /// <summary>
    /// The controls of one folder's card (its name box, its buttons) or of one icon's chip, in their order. Only
    /// those of the card itself: not the parts a control is drawn with, which are made only once it is shown.
    /// </summary>
    private List<Control> ControlsOf(object of) =>
        FindAll<Control>(FolderList).Where(c => c.TemplatedParent is not Control && ReferenceEquals(OwnerOf(c), of)).ToList();

    /// <summary>
    /// The cards were drawn anew while the keyboard was on one of them: it goes to the same control of the new
    /// card, so that Tab goes on from there. Not if it went on to another control meanwhile, or the window is
    /// no longer in front.
    /// </summary>
    private void KeyboardBack((object Of, int Index) place)
    {
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (!IsActive) return;
            // on the old card's control (gone now) or on none, it comes back; on any other, it was put there meanwhile
            if (Keyboard.FocusedElement is DependencyObject now && now != this && PresentationSource.FromDependencyObject(now) != null) return;
            var controls = ControlsOf(place.Of);
            if (place.Index < controls.Count && controls[place.Index] is { IsVisible: true, IsEnabled: true } control) control.Focus();
        });
    }

    // ---- a folder's own icon ----

    private void FolderIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FolderCard card } button) return;
        _iconFolder = card.Folder;
        ShowSymbolColour(card.Folder);
        string spec = card.Folder.Icon ?? "";
        var symbol = FolderIcons.BuiltIn(spec);
        bool file = FolderIcons.IsFile(spec);

        IconAutoButton.Background = symbol == null && !file ? ChosenFill : Brushes.Transparent;
        IconAutoPreview.Source = Preview(Gfx.RenderFolderIcon(card.Items.Select(c => c.Picture).ToList(), PreviewPixels(),
                                                               Gfx.TaskbarIsLight(), App.Config));
        IconChoices.ItemsSource = FolderIcons.List
            .Select(i => new IconChoice { Icon = i, Fill = ReferenceEquals(i, symbol) ? ChosenFill : Brushes.Transparent }).ToList();
        IconFileButton.Background = file ? ChosenFill : Brushes.Transparent;
        // the name first: the line is cut short at its end
        IconFileText.Text = !file ? Ui.Text("A picture, an icon (.ico) or a program")
                          : $"{Path.GetFileName(spec)}{(File.Exists(spec) ? "" : " (not found)")}  ·  {Path.GetDirectoryName(spec)}";
        IconFileButton.ToolTip = file ? spec : null;
        OpenNear(IconPopup, button, IconAutoButton);
    }

    /// <summary>
    /// Opens one of the two pickers under <paramref name="near"/>, fading in unless Windows shows no animations.
    /// Opened with the keyboard (Enter or Space on what opens it), the keyboard goes into it at
    /// <paramref name="first"/>; Tab then goes round inside it.
    /// </summary>
    private void OpenNear(System.Windows.Controls.Primitives.Popup popup, UIElement near, UIElement first)
    {
        popup.PlacementTarget = near;
        popup.PopupAnimation = Motion ? System.Windows.Controls.Primitives.PopupAnimation.Fade
                                      : System.Windows.Controls.Primitives.PopupAnimation.None;
        popup.IsOpen = true;
        if (InputManager.Current.MostRecentInputDevice is KeyboardDevice)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => first.Focus());
    }

    /// <summary>Esc closes a picker, and the keyboard goes back to what opened it.</summary>
    private void Picker_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || (sender as FrameworkElement)?.Parent is not System.Windows.Controls.Primitives.Popup popup) return;
        e.Handled = true;
        popup.IsOpen = false;
        (popup.PlacementTarget as UIElement)?.Focus();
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
        _editingName = null;   // clearing the focus below raises no LostFocus
        CommitName((TextBox)sender);
        Keyboard.ClearFocus();
        e.Handled = true;
        if (_cardsPending) Reload();
    }

    // ---- drag icons onto a folder ----

    private void IconList_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(IconList);
        _dragArmed = FindParent<CheckBox>(e.OriginalSource as DependencyObject) == null &&
                     FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) != null;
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

    private static IEnumerable<T> FindAll<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var deeper in FindAll<T>(child)) yield return deeper;
        }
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
        if (FindParent<TextBox>(e.OriginalSource as DependencyObject) != null) return;  // so is the box a name is typed in
        if (e.ClickCount == 2 && sender is Border { Child: Panel row })
        {
            // a double click gives the icon a name of its own, as the pencil does
            _pressed = null;
            (sender as UIElement)?.ReleaseMouseCapture();
            e.Handled = true;
            StartRename(row);
            return;
        }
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
                // back to what it was: the binding's value where there is one.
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
        if (settings)
        {
            ShowCategories();
            ShowPreview(fade: false);
        }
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
            HideClosedBox.IsChecked = cfg.HideClosedApps;
            LiveBox.IsChecked = cfg.ShowLiveIcons;
            AutoGroupNewBox.IsChecked = cfg.AutoGroupNew;
            AutoUpdateBox.IsChecked = cfg.CheckUpdates;
            ShowLanguage();
            try { AutostartBox.IsChecked = Autostart.IsEnabled; } catch { }
            Pick(IconSizeSeg, cfg.IconSize.ToString());
            Pick(ColumnsSeg, cfg.Columns.ToString());
            Pick(IconStyleSeg, cfg.FolderIconStyle);
            Pick(HoverSeg, cfg.HoverDelayMs.ToString());
            HoverSeg.IsEnabled = cfg.OpenOnHover;   // its choices then look switched off (the Seg style)
            ShowThemes();
            ShowFolderBg();
            ShowChevron();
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

    /// <summary>What "pick a colour" looks like before a colour is picked.</summary>
    private static readonly Brush Rainbow = MakeRainbow();

    private static Brush MakeRainbow()
    {
        var stops = new GradientStopCollection();
        string[] hues = { "#F0524F", "#F2A93B", "#F4E04D", "#4CC38A", "#3E9BEF", "#8B5CF6", "#E0559B" };
        for (int i = 0; i < hues.Length; i++) stops.Add(new GradientStop(Themes.Parse(hues[i]), i / (double)(hues.Length - 1)));
        var brush = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>The key of the last highlight colour: not a colour, it opens the picker.</summary>
    private const string PickColor = "pick";
    private const string PickGlyph = "\uE790";
    /// <summary>What a screen reader says of the theme card or the colour that is in use.</summary>
    private static string InUse => Ui.Text("in use");

    private static Brush Opaque(Color c) => Frozen(Color.FromRgb(c.R, c.G, c.B));

    private void ShowThemes()
    {
        var cfg = App.Config;
        bool taskbarLight = Gfx.TaskbarIsLight();

        // ---- this window's theme: the built-in ones, then one made from a colour of the user's own
        string chosen = Themes.IsCustom(cfg.Theme) ? Themes.Custom : (Themes.Find(cfg.Theme) ?? Themes.List[0]).Key;
        ThemeChoice Card(string key, string name, string tip, Theme? look) => new()
        {
            Key = key,
            Name = Ui.Text(name),
            Tip = tip,
            Window = look != null ? Frozen(Themes.Parse(look.Window)) : Rainbow,
            Panel = look != null ? Frozen(Themes.Parse(look.Panel)) : Brushes.Transparent,
            Edge = look != null ? Frozen(Themes.Parse(look.Edge)) : Brushes.Transparent,
            Ink = look != null ? Frozen(Themes.Parse(look.Ink)) : Brushes.Transparent,
            Accent = look != null ? Frozen(Themes.OwnAccent(look)) : Brushes.Transparent,
            Ring = Themes.Brush(key == chosen ? "Accent" : "Edge"),
            Status = key == chosen ? InUse : "",
            Glyph = key == Themes.Custom ? PickGlyph : "",
            GlyphInk = look != null ? Frozen(Themes.Parse(look.Ink)) : Brushes.Black,   // black reads on every colour of the rainbow
        };
        var cards = Themes.List.Select(t => Card(t.Key, t.Name,
            t.Key == Themes.System ? "Light or dark, whichever Windows is set to" : $"The {t.Name} theme",
            Themes.Resolve(t.Key))).ToList();   // "Match Windows" is shown as what it is right now
        cards.Add(Card(Themes.Custom, "Your own", "A theme made from one colour of your choice. Click to pick the colour.",
                       Themes.IsColor(cfg.ThemeColor) ? Themes.FromColor(Themes.Parse(cfg.ThemeColor)) : null));
        ThemeChoices.ItemsSource = cards;

        // ---- the highlight colour: the theme's own, some ready ones, one of the user's own
        Color own = Themes.OwnAccent(Themes.Resolve(cfg.Theme, cfg.ThemeColor));
        bool custom = Themes.IsColor(cfg.Accent);
        Color now = custom ? Themes.Parse(cfg.Accent) : own;
        bool picked = custom && !Themes.Accents.Any(a => Themes.Parse(a.Hex) == now);
        var accents = new List<AccentChoice>
        {
            new()
            {
                Hex = "", Name = "The theme's own", Fill = Frozen(own), Mark = "A",
                MarkInk = Themes.InkOn(own) == Colors.White ? Brushes.White : Brushes.Black,
                Ring = custom ? Brushes.Transparent : Themes.Brush("Ink"),
                Status = custom ? "" : InUse,
            },
        };
        accents.AddRange(Themes.Accents.Select(a => new AccentChoice
        {
            Hex = a.Hex, Name = a.Name, Fill = Frozen(Themes.Parse(a.Hex)),
            Ring = custom && Themes.Parse(a.Hex) == now ? Themes.Brush("Ink") : Brushes.Transparent,
            Status = custom && Themes.Parse(a.Hex) == now ? InUse : "",
        }));
        accents.Add(new AccentChoice
        {
            Hex = PickColor, Name = picked ? $"Your own colour ({Themes.Hex(now)}). Click to change it." : "A colour of your own: click to pick it",
            Fill = picked ? Frozen(now) : Rainbow, Mark = picked ? "" : "+", MarkInk = Brushes.Black,
            Ring = picked ? Themes.Brush("Ink") : Brushes.Transparent,
            Status = picked ? InUse : "",
        });
        AccentChoices.ItemsSource = accents;

        // ---- the pop-up's theme: the window's, any of the themes, or a colour of the user's own. Each card is
        // a small pop-up: its colour, and three icons on what the "icon background" setting puts behind them.
        string flyKey = Themes.IsCustom(cfg.FlyoutTheme) ? Themes.Custom
                      : string.IsNullOrEmpty(cfg.FlyoutTheme) ? "" : Themes.Find(cfg.FlyoutTheme)?.Key ?? "";
        Brush iconInk = Frozen(Themes.Parse(taskbarLight ? "#3A3A3F" : "#F4F4F6"));   // tray icons are drawn for the taskbar
        ThemeChoice Fly(string key, string name, string tip, Color? colour)
        {
            bool light = colour is Color c && Themes.Luma(c) > 0.4;
            Brush behind = colour == null ? Brushes.Transparent : Frozen(Themes.IconBackdrop(cfg, light, taskbarLight));
            return new ThemeChoice
            {
                Key = key, Name = Ui.Text(name), Tip = tip,
                Window = colour is Color fill ? Opaque(fill) : Rainbow,
                Panel = behind,
                Ink = colour == null ? Brushes.Transparent : iconInk,
                Ring = Themes.Brush(key == flyKey ? "Accent" : "Edge"),
                Status = key == flyKey ? InUse : "",
                Glyph = key == Themes.Custom ? PickGlyph : "",
                GlyphInk = colour is Color on && Themes.InkOn(Color.FromRgb(on.R, on.G, on.B)) == Colors.White ? Brushes.White : Brushes.Black,
            };
        }
        var flies = new List<ThemeChoice>
        {
            Fly("", "Same as window", "The pop-up takes its colour from this window's theme",
                Themes.FlyColor(cfg.Theme, "", cfg.ThemeColor)),
        };
        flies.AddRange(Themes.List.Select(t => t.Key == Themes.System
            ? Fly(t.Key, "Match taskbar", "Light or dark, like the taskbar the pop-up sits on", Themes.FlyColor(t.Key, t.Key))
            : Fly(t.Key, t.Name, $"The {t.Name} theme, for the pop-up only", Themes.FlyColor(t.Key, t.Key))));
        flies.Add(Fly(Themes.Custom, "Your own", "The pop-up in a colour of your choice. Click to pick the colour.",
                      Themes.IsColor(cfg.FlyoutColor) ? Themes.Parse(cfg.FlyoutColor) : null));
        FlyThemeChoices.ItemsSource = flies;

        // ---- what is behind each icon in the pop-up
        bool ownBehind = Themes.IsColor(cfg.IconBackground);
        Pick(IconBgSeg, ownBehind ? "color" : cfg.IconBackground == "none" ? "none" : "");
        IconBgFill.Visibility = ownBehind ? Visibility.Visible : Visibility.Collapsed;
        if (ownBehind) IconBgFill.Background = Frozen(Themes.Parse(cfg.IconBackground));
        IconOpacitySlider.IsEnabled = cfg.IconBackground != "none";
        IconOpacitySlider.Value = IconOpacitySlider.IsEnabled ? cfg.IconBackgroundOpacity : 0;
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
        _cardsForce = true;   // the cards take the theme's colours when they are made
        if (IsLoaded) Reload();
        ShowPreview();
    }

    private void LookSettingChanged()
    {
        App.Instance.ConfigChanged();   // saves, and puts the new colours in place
        LookChanged();
        ShowProblems();
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ThemeChoice choice) return;
        var cfg = App.Config;
        if (choice.Key == Themes.Custom)
        {
            // a colour picked earlier is put to use at once; the picker opens to change it
            bool had = Themes.IsColor(cfg.ThemeColor);
            Color start = had ? Themes.Parse(cfg.ThemeColor) : Themes.Parse(Themes.Current.Window);
            if (had && !Themes.IsCustom(cfg.Theme))
            {
                cfg.Theme = Themes.Custom;
                LookSettingChanged();
            }
            OpenPicker(ThemeChoices, "Your own theme: the window's colour", start, c =>
            {
                cfg.ThemeColor = Themes.Hex(c);
                cfg.Theme = Themes.Custom;
                LookSettingChanged();
            });
            return;
        }
        if (cfg.Theme == choice.Key) return;
        cfg.Theme = choice.Key;
        LookSettingChanged();
    }

    private void FlyTheme_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ThemeChoice choice) return;
        var cfg = App.Config;
        if (choice.Key == Themes.Custom)
        {
            bool had = Themes.IsColor(cfg.FlyoutColor);
            Color start = had ? Themes.Parse(cfg.FlyoutColor)
                              : Themes.FlyColor(cfg.Theme, cfg.FlyoutTheme, cfg.ThemeColor, cfg.FlyoutColor);
            if (had && !Themes.IsCustom(cfg.FlyoutTheme))
            {
                cfg.FlyoutTheme = Themes.Custom;
                LookSettingChanged();
                PreviewNote.Text = PreviewHint;
            }
            OpenPicker(FlyThemeChoices, "Your own pop-up colour", Color.FromRgb(start.R, start.G, start.B), c =>
            {
                cfg.FlyoutColor = Themes.Hex(c);
                cfg.FlyoutTheme = Themes.Custom;
                LookSettingChanged();
                PreviewNote.Text = PreviewHint;
            });
            return;
        }
        if (cfg.FlyoutTheme == choice.Key) return;
        cfg.FlyoutTheme = choice.Key;
        LookSettingChanged();
        PreviewNote.Text = PreviewHint;
    }

    private void Accent_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not AccentChoice choice) return;
        var cfg = App.Config;
        if (choice.Hex == PickColor)
        {
            OpenPicker(AccentChoices, "Highlight colour", Themes.AccentColor, c =>
            {
                cfg.Accent = Themes.Hex(c);
                LookSettingChanged();
            });
            return;
        }
        if (cfg.Accent == choice.Hex) return;
        cfg.Accent = choice.Hex;
        LookSettingChanged();
    }

    /// <summary>
    /// "A colour…" behind the icons of the pop-up: a colour is put there at once (the one used last, else a
    /// soft tone that shows on the pop-up), and the picker opens to change it.
    /// </summary>
    private void IconBgColor_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || _syncing) return;
        var cfg = App.Config;
        void Use(Color c)
        {
            cfg.IconBackground = _iconBgColor = Themes.Hex(c);
            LookSettingChanged();
            PreviewNote.Text = "A square in your colour sits behind each icon in the folder.";
        }
        if (!Themes.IsColor(cfg.IconBackground))
            Use(Themes.Parse(_iconBgColor ?? (Themes.FlyoutLight ? "#D9DDE6" : "#3A3E48")));
        OpenPicker((UIElement)sender, "Colour behind each icon", Themes.Parse(cfg.IconBackground), Use);
    }

    private string? _iconBgColor;

    /// <summary>
    /// "A colour…" behind the folder icons in the taskbar: a tile in a colour is put there at once (the one used
    /// last, else the highlight colour), and the picker opens to change it.
    /// </summary>
    private void FolderBgColor_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || _syncing) return;
        var cfg = App.Config;
        void Use(Color c)
        {
            cfg.FolderIconColor = Themes.Hex(c);
            cfg.FolderIconStyle = "color";
            App.Instance.ConfigChanged();   // saves, and draws the folder icons in the tray again
            ShowProblems();
            ShowFolderBg();
            Reload();                       // the folder cards show the icon
            ShowPreview();
            PreviewNote.Text = cfg.FolderIconTransparency == 100
                ? "Lower Transparency to see your colour behind the icons."
                : "The folder's icon in the taskbar sits on a tile in your colour.";
        }
        if (cfg.FolderIconStyle != "color" || !Themes.IsColor(cfg.FolderIconColor))
        {
            Color start = Themes.IsColor(cfg.FolderIconColor) ? Themes.Parse(cfg.FolderIconColor)
                        : TryFindResource("Accent") is SolidColorBrush accent ? Color.FromRgb(accent.Color.R, accent.Color.G, accent.Color.B)
                        : Themes.Parse("#2F6FDE");
            Use(start);
        }
        OpenPicker((UIElement)sender, "Colour behind folder icons", Themes.Parse(cfg.FolderIconColor), Use);
    }

    /// <summary>The choice of what is behind folder icons, and the sample of the colour when it is one.</summary>
    private void ShowFolderBg()
    {
        var cfg = App.Config;
        bool was = _syncing;
        _syncing = true;
        try
        {
            Pick(IconStyleSeg, cfg.FolderIconStyle);
            FolderTransparency.IsEnabled = cfg.FolderIconStyle != "plain";
            FolderTransparency.Value = cfg.FolderIconStyle == "plain" ? 100 : cfg.FolderIconTransparency;
            FolderPaddingBox.IsChecked = cfg.FolderIconPadding;
        }
        finally { _syncing = was; }
        bool own = cfg.FolderIconStyle == "color" && Themes.IsColor(cfg.FolderIconColor);
        FolderBgFill.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        if (own) FolderBgFill.Background = Frozen(Themes.Parse(cfg.FolderIconColor));
    }

    // While dragging, redraw just the example. Save and update Explorer once on release.
    // Keyboard changes and clicks on the track take effect immediately.
    private bool _transparencyPending;

    private void FolderTransparency_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _syncing || App.Config.FolderIconStyle == "plain") return;
        int percent = (int)Math.Round(e.NewValue);
        if (percent == App.Config.FolderIconTransparency) return;
        App.Config.FolderIconTransparency = percent;
        _transparencyPending = true;
        if (PreviewInView) DrawTraySample();
        PreviewNote.Text = percent == 100 ? "Only the icons are visible." : $"The folder background is {percent}% transparent.";
        if (!FolderTransparency.IsMouseCaptureWithin) SaveFolderTransparency();
    }

    private void FolderTransparency_CaptureChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!FolderTransparency.IsMouseCaptureWithin) SaveFolderTransparency();
    }

    private void SaveFolderTransparency()
    {
        if (!_transparencyPending) return;
        _transparencyPending = false;
        SaveFolderAppearance();
    }

    private void FolderPadding_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || _syncing) return;
        App.Config.FolderIconPadding = FolderPaddingBox.IsChecked == true;
        if (PreviewInView) DrawTraySample();
        PreviewNote.Text = App.Config.FolderIconPadding
            ? "A margin surrounds the icons inside the folder."
            : "The icons use the full space inside the folder.";
        SaveFolderAppearance();
    }

    private void SaveFolderAppearance()
    {
        App.Config.Save();
        App.Instance.SyncTray();
        Reload();
    }

    // ---- Windows' ^ arrow ----

    /// <summary>
    /// The box is ticked when the arrow is off in Windows (it can be switched there too) or when this app is
    /// asked to keep it off; the two differ while a click borrows the arrow, or after it was switched on in
    /// Windows' settings. The note under it names the icons that sit behind the arrow with no folder icon to
    /// reach them by (in no folder, or alone in one that shows its single icon itself): those are out of reach
    /// while it is off.
    /// </summary>
    private void ShowChevron()
    {
        bool off = TrayChevron.IsHidden, ours = App.Config.HideChevron;
        ChevronBox.IsChecked = off || ours;
        int n = _behindArrow.Count;
        string names = string.Join(", ", _behindArrow.Take(4)) + (n > 4 ? $" and {n - 4} more" : "");
        string loose = n == 0 ? ""
            : (n == 1 ? " 1 icon behind it has no folder icon to reach it by and " : $" {n} icons behind it have no folder icon to reach them by and ") +
              (off ? "cannot be reached now: " : "could not be reached then: ") + names + ".";
        ChevronNote.Text =
            Ui.Text(off ? ours ? "The arrow is off while Tray Folders runs, and back when it exits."
                        : "The arrow is switched off in Windows. Tray Folders leaves it that way when it exits."
                 : ours ? "The arrow is showing right now: it was switched on in Windows, or a click needed it. Tray Folders " +
                          "switches it off again, at its next start at the latest. Untick to keep it."
                        : "Grouped icons sit behind this arrow while they are hidden. Without it they are reached through their " +
                          "folders only. It comes back when Tray Folders exits.") + loose;
    }

    private void Chevron_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SetArrow(ChevronBox.IsChecked == true);
    }

    /// <summary>
    /// Switch Windows' ^ arrow off or on, as asked for with the box. If Windows refuses, the setting stays as
    /// it was, the box goes back to how the arrow really is, and the strip above the page says what happened.
    /// </summary>
    private void SetArrow(bool hide)
    {
        OverflowSession.ArrowDecided();
        // refused, but the arrow is that way already (switched in Windows' own settings): the setting follows all the same
        if (TrayChevron.Set(hide, "asked for on the Settings page") || TrayChevron.IsHidden == hide)
        {
            App.Config.HideChevron = hide;
            App.Config.Save();
        }
        ShowChevron();
        Reload();        // a hidden folder's card says where its icons are; the strip says what Windows refused
        ShowPreview();
        PreviewNote.Text = TrayChevron.IsHidden ? "Windows' ^ arrow is gone from the tray; hidden icons are reached through their folders."
                                                : "Windows' ^ arrow is in the tray, left of the icons.";
    }

    // ---- the colour picker ----

    private double _hue, _sat = 1, _val = 1;   // hue 0–360, the other two 0–1
    private Action<Color>? _colorUse;
    private Color _colorUsed;

    private static (double H, double S, double V) Hsv(Color c, double hueIfGrey)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? hueIfGrey
                 : max == r ? 60 * (((g - b) / d + 6) % 6)
                 : max == g ? 60 * ((b - r) / d + 2)
                 : 60 * ((r - g) / d + 4);
        return (h, max == 0 ? 0 : d / max, max);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h < 60 ? (c, x, 0.0) : h < 120 ? (x, c, 0.0) : h < 180 ? (0.0, c, x)
                      : h < 240 ? (0.0, x, c) : h < 300 ? (x, 0.0, c) : (c, 0.0, x);
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    /// <summary>
    /// Opens the colour picker under <paramref name="near"/> (something that stays on the page: the cards
    /// themselves are drawn afresh with every change). <paramref name="use"/> gets each colour the user settles on.
    /// </summary>
    private void OpenPicker(UIElement near, string title, Color start, Action<Color> use)
    {
        if (near != FoldersPage)
        {
            ColorPopup.HorizontalOffset = 0;
            ColorPopup.VerticalOffset = 4;
        }
        _colorUse = use;
        _colorUsed = Color.FromRgb(start.R, start.G, start.B);
        ColorTitle.Text = Ui.Text(title);
        (_hue, _sat, _val) = Hsv(_colorUsed, _hue);
        ShowPicked();
        OpenNear(ColorPopup, near, ColorHex);
    }

    private void ColorPopup_Opened(object? sender, EventArgs e) => ShowPicked();   // now that its size is known

    /// <summary>Puts the dots, the square's hue, the sample and the text where the picked colour says.</summary>
    private void ShowPicked()
    {
        Color c = FromHsv(_hue, _sat, _val);
        ColorHueFill.Background = Frozen(FromHsv(_hue, 1, 1));
        ColorNow.Background = Frozen(c);
        double w = ColorField.ActualWidth > 0 ? ColorField.ActualWidth : 228, h = ColorField.ActualHeight > 0 ? ColorField.ActualHeight : 140;
        Canvas.SetLeft(ColorDot, _sat * w - 7);
        Canvas.SetTop(ColorDot, (1 - _val) * h - 7);
        Canvas.SetLeft(HueDot, _hue / 360 * (HueField.ActualWidth > 0 ? HueField.ActualWidth : 228) - 7);
        ColorHex.Text = Themes.Hex(c);
    }

    /// <summary>A place on the square or the strip was chosen (each 0–1; a part left out stays as it is).</summary>
    internal void PickAt(double? hue, double? across, double? down, bool settle)
    {
        if (hue is double t) _hue = Math.Clamp(t, 0, 1) * 360;
        if (across is double x) _sat = Math.Clamp(x, 0, 1);
        if (down is double y) _val = 1 - Math.Clamp(y, 0, 1);
        ShowPicked();
        if (settle) UsePicked();
    }

    private void UsePicked()
    {
        Color c = FromHsv(_hue, _sat, _val);
        if (c == _colorUsed) return;
        _colorUsed = c;
        _colorUse?.Invoke(c);
    }

    private void FieldAt(MouseEventArgs e, bool settle)
    {
        var p = e.GetPosition(ColorField);
        PickAt(null, p.X / Math.Max(1, ColorField.ActualWidth), p.Y / Math.Max(1, ColorField.ActualHeight), settle);
    }

    private void ColorField_Down(object sender, MouseButtonEventArgs e)
    {
        ColorField.CaptureMouse();
        FieldAt(e, settle: false);
    }

    private void ColorField_Move(object sender, MouseEventArgs e)
    {
        if (ColorField.IsMouseCaptured) FieldAt(e, settle: false);
    }

    private void ColorField_Up(object sender, MouseButtonEventArgs e)
    {
        if (!ColorField.IsMouseCaptured) return;
        ColorField.ReleaseMouseCapture();
        FieldAt(e, settle: true);
    }

    private void HueAt(MouseEventArgs e, bool settle) =>
        PickAt(e.GetPosition(HueField).X / Math.Max(1, HueField.ActualWidth), null, null, settle);

    private void HueField_Down(object sender, MouseButtonEventArgs e)
    {
        HueField.CaptureMouse();
        HueAt(e, settle: false);
    }

    private void HueField_Move(object sender, MouseEventArgs e)
    {
        if (HueField.IsMouseCaptured) HueAt(e, settle: false);
    }

    private void HueField_Up(object sender, MouseButtonEventArgs e)
    {
        if (!HueField.IsMouseCaptured) return;
        HueField.ReleaseMouseCapture();
        HueAt(e, settle: true);
    }

    /// <summary>A colour typed as #RRGGBB (the # may be left out), then Enter.</summary>
    internal void UseTypedColor()
    {
        string text = ColorHex.Text.Trim();
        if (text.Length > 0 && !Themes.IsColor(text)) text = "#" + text.TrimStart('#');
        if (!Themes.IsColor(text))
        {
            ShowPicked();   // not a colour: back to the one that is picked
            return;
        }
        Color c = Themes.Parse(text);
        (_hue, _sat, _val) = Hsv(Color.FromRgb(c.R, c.G, c.B), _hue);
        ShowPicked();
        UsePicked();
    }

    private void ColorHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        UseTypedColor();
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
            case "IconBg" when value != "color": cfg.IconBackground = value; break;   // "A colour…" has its own handler
            default: return;
        }
        App.Instance.ConfigChanged();
        if (choice.GroupName == "IconStyle")
        {
            ShowFolderBg();
            Reload();   // the folder cards show the icon
        }
        ShowProblems();
        if (choice.GroupName == "Hover") PlayDemo("open");
        else
        {
            if (choice.GroupName == "IconBg")
            {
                _syncing = true;
                try { ShowThemes(); }   // the pop-up's cards show what is behind the icons; the colour sample goes
                finally { _syncing = false; }
            }
            ShowPreview();
            PreviewNote.Text = choice.GroupName == "IconStyle"
                    ? value == "plain" || cfg.FolderIconTransparency == 100 ? "Nothing is behind the folder's icon in the taskbar."
                                       : "The app icons sit on a soft blue tile in the taskbar."
                : choice.GroupName != "IconBg" ? PreviewHint
                : value == "none" ? "Nothing is behind the icons in the folder."
                : "The app decides: a soft square behind each icon only where they would be hard to see.";
        }
    }

    // ---- app categories, about ----

    /// <summary>
    /// The buttons that go online, and those that open a page in the browser, say what they fetch or open and
    /// from where. Scheduled release checks use the same endpoint as the manual button.
    /// </summary>
    private void ShowOnline()
    {
        CategoryUpdateButton.ToolTip = "Downloads one file, the shared list of app categories, from GitHub:\n" + AppInfo.CategoriesUrl +
                                       "\nNothing about your PC or your apps is sent.";
        CategoryPageButton.ToolTip = "Opens the shared list in your browser, where apps can be suggested for everybody:\n" + AppInfo.CategoriesPage;
        UpdateButton.ToolTip = _updateFound
            ? "Opens the page of the newest release in your browser:\n" + AppInfo.ReleasesUrl
            : "Asks GitHub for the number of the newest release:\n" + AppInfo.LatestReleaseApi +
              "\nNothing is downloaded or installed, and nothing about your PC is sent.";
        ProjectPageButton.ToolTip = "Opens the project's page in your browser:\n" + AppInfo.RepoUrl;
        ReportButton.ToolTip = Ui.Text("Open a bug report form on GitHub");
    }

    private void ShowCategories()
    {
        var table = Categories.Reload();
        var names = table.Rules.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        CategoryInfo.Text =
            $"{names.Count} categories, {table.Names} app names. The list is from {table.Updated}" +
            (table.Downloaded ? ", fetched from GitHub." : ", as built into this version.") +
            (table.OwnProblem != null ? $" Your own list can't be read ({table.OwnProblem}), so it is not used."
             : table.OwnNames > 0 ? $" Your own list adds {table.OwnNames}." : "");
        if (Ui.Translated && table.OwnProblem == null)
            CategoryInfo.Text = string.Format(Ui.Text("{0} categories, {1} app names · {2}"), names.Count, table.Names, table.Updated);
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
    private void ReportProblem_Click(object sender, RoutedEventArgs e) => OpenReport(false);
    private void Feedback_Click(object sender, RoutedEventArgs e) => OpenReport(true);

    internal void ShowUpdate(string message)
    {
        _updateFound = true;
        UpdateButton.Content = Ui.Text("Open the download page");
        ReleaseLink.Visibility = Visibility.Visible;
        Tell(UpdateStatus, message);
        ShowOnline();
    }

    private async void UpdateCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_updateFound) { AppInfo.Open(AppInfo.ReleasesUrl); return; }
        UpdateButton.IsEnabled = false;
        Tell(UpdateStatus, "Asking GitHub…");
        try
        {
            var (text, newer) = await App.Instance.CheckRelease();
            if (newer) ShowUpdate(text);
            else Tell(UpdateStatus, text);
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
        cfg.HideClosedApps = HideClosedBox.IsChecked == true;
        cfg.ShowLiveIcons = LiveBox.IsChecked == true;
        HoverSeg.IsEnabled = cfg.OpenOnHover;
        const string autostartFailed = "Couldn't change the “Start with Windows” setting.";
        try
        {
            bool want = AutostartBox.IsChecked == true;
            if (Autostart.IsEnabled != want) Autostart.Set(want);
            if (StatusLine.Text == autostartFailed) Say(null);   // a later try worked
        }
        catch { Say(autostartFailed); }
        Changed();

        // show what the setting just changed does
        if (ReferenceEquals(sender, HoverBox)) PlayDemo("open");
        else if (ReferenceEquals(sender, CloseBox)) PlayDemo("click");
        else if (!ReferenceEquals(sender, RestoreBox) && !ReferenceEquals(sender, AutostartBox))
        {
            ShowPreview();
            PreviewNote.Text =
                ReferenceEquals(sender, HideClosedBox)
                    ? "In this example the last app is not running: " + (cfg.HideClosedApps ? "its icon is left out of the folder." : "its icon stays in the folder, faded.")
                : ReferenceEquals(sender, HideBox)
                    ? cfg.HideGrouped ? "Only the folder shows in the tray; the icons in it are tucked away."
                                      : "The grouped icons stay in the tray, next to their folder."
                : PreviewHint;
        }
    }

    /// <summary>
    /// "Put all icons back now": what --restore does, without leaving the app. Every icon the app hid shows in
    /// the tray again, "Hide grouped icons" is unticked so that they stay, and Windows' ^ arrow is switched on
    /// if the app had it off. The folders stay as they are. The line under the button says what was done or
    /// what Windows refused; the strip above the page says the second too.
    /// </summary>
    private void PutBack_Click(object sender, RoutedEventArgs e)
    {
        if (App.Config.HideChevron) OverflowSession.ArrowDecided();   // a click still under way must not switch the arrow off again
        string said = App.RestoreAll("Put all icons back now, on the Settings page");
        SyncOptions();   // the boxes for hiding and for the arrow follow
        Changed();       // the lists are read again, now and once Explorer has moved the icons; the strip says what Windows refused
        ShowPreview();
        PreviewNote.Text = "The grouped icons stay in the tray, next to their folder.";
        Tell(PutBackStatus, said.Replace("\n\n", " ") + " “Hide grouped icons from the tray” is unticked now" +
                            (App.TrayProblem == null && AppConfig.SaveError == null ? ", so they stay there. Tick it to hide them again."
                                                     : ". “Try again” in the strip at the top tries once more."));
    }

    // ---- your settings in a file ----

    private const string SettingsFilter = "Tray Folders settings (*.json)|*.json|All files|*.*";

    /// <summary>"Save settings to a file…": the folders and the options, without what belongs to this PC (<see cref="SettingsTransfer"/>).</summary>
    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save settings to a file",
            Filter = SettingsFilter,
            DefaultExt = ".json",
            AddExtension = true,
            FileName = $"Tray Folders settings {DateTime.Now:yyyy-MM-dd}.json",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            SettingsTransfer.ExportTo(App.Config, dialog.FileName);
            Tell(TransferStatus, $"Your {SettingsTransfer.Folders(App.Config.Folders.Count)} and options are saved in “{Path.GetFileName(dialog.FileName)}”.");
        }
        catch (Exception ex) { Tell(TransferStatus, SettingsTransfer.Failed(ex, saving: true)); }
    }

    /// <summary>
    /// "Load settings from a file…": the file is read and checked first, then the window asks, then the settings
    /// of the file are put to use (<see cref="UseSettings"/>). A file that is refused changes nothing.
    /// </summary>
    private void LoadSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Load settings from a file", Filter = SettingsFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        var loaded = SettingsTransfer.ImportFrom(dialog.FileName, App.Config, SettingsTransfer.TakenIds());
        if (loaded.Config == null)
        {
            Tell(TransferStatus, loaded.Text);
            return;
        }
        if (MessageBox.Show(this, loaded.Text, "Tray Folders", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            Tell(TransferStatus, "Nothing was changed.");
            return;
        }
        UseSettings(loaded, Path.GetFileName(dialog.FileName));
    }

    /// <summary>
    /// The settings of a file take the place of the ones in use, and are saved and applied as any change made
    /// here: the folder icons in the tray follow, grouped icons are hidden or put back as the new folders and
    /// options say, the look changes, and Windows' ^ arrow is switched as the arrow's box switches it.
    /// </summary>
    internal void UseSettings(SettingsTransfer.Loaded loaded, string from)
    {
        if (loaded.Config is not { } cfg) return;
        SettingsTransfer.KeepThisPc(cfg, App.Config);   // as it is now, after the question
        App.UseConfig(cfg);
        App.Instance.BackgroundOptionsChanged();
        _iconFolder = null;
        IconPopup.IsOpen = false;
        Changed();
        SyncOptions();
        LookChanged();
        if (loaded.HideArrow != cfg.HideChevron) SetArrow(loaded.HideArrow);
        ShowProblems();
        Tell(TransferStatus, $"The {SettingsTransfer.Folders(cfg.Folders.Count)} and options from “{from}” are in use now.");
    }

    // ---- the preview on the settings page ----
    // The corner of the taskbar with a folder open above it, drawn with the settings as they are. The folder is a
    // picture of the real pop-up, so what shows here is what opens in the tray. A change of look fades from the
    // old picture to the new one; the settings about behaviour are acted out by a pointer.

    private const string PreviewHint = "Click the picture to see a folder open.";
    private Point _prevFirstIcon;   // the middle of the first icon, in the pop-up's picture
    private int _prevFade;          // counts the fades: only the latest one tidies up after itself
    private int _demo;              // counts the demonstrations: a new one ends the one that is running

    /// <summary>Is the preview there to be seen? Not while its page or the pane itself is hidden.</summary>
    private bool PreviewInView =>
        IsLoaded && SettingsPage.Visibility == Visibility.Visible && PreviewPane.Visibility == Visibility.Visible;

    /// <summary>Off when Windows is set to show no animations: then nothing moves here either.</summary>
    private static bool Motion => Themes.Motion;

    /// <summary>The preview needs room beside the settings; in a narrow window it steps aside.</summary>
    private void FitPreview()
    {
        bool room = ActualWidth >= 960;
        if (room == (PreviewPane.Visibility == Visibility.Visible)) return;
        PreviewPane.Visibility = room ? Visibility.Visible : Visibility.Collapsed;
        if (room) ShowPreview(fade: false);
    }

    /// <summary>
    /// The example the preview draws: up to six of the user's own grouped icons (the fullest folder first) or,
    /// before there is a folder, icons Windows knows. The last app counts as not running, so that the preview
    /// can show what happens to such an icon.
    /// </summary>
    private (Folder Folder, HashSet<string> Running) PreviewSample()
    {
        var cfg = App.Config;
        string self = Environment.ProcessPath ?? "";
        var source = cfg.Folders.Where(f => f.Items.Count > 0).OrderByDescending(f => Math.Min(f.Items.Count, 6)).FirstOrDefault();
        var items = (source?.Items ?? new List<FolderItem>())
            .Concat(cfg.Folders.Where(f => f != source).SelectMany(f => f.Items))
            .Concat(_entries.Where(e => e.IconPng != null && !Same(e.ExePath, self))
                            .Select(e => new FolderItem { RegKey = e.Key, ExePath = e.ExePath, Title = e.Title }))
            .Where(i => !string.IsNullOrEmpty(i.ExePath))
            .GroupBy(i => i.ExePath, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .Take(6).ToList();
        var folder = new Folder { Name = source?.Name ?? "Folder" };
        folder.Items.AddRange(items.Select(i => new FolderItem { RegKey = i.RegKey, ExePath = i.ExePath, Title = i.Title, Name = i.Name }));
        int stopped = items.Count >= 3 ? 1 : 0;
        return (folder, new HashSet<string>(items.Take(items.Count - stopped).Select(i => i.ExePath), StringComparer.OrdinalIgnoreCase));
    }

    private IReadOnlyList<ImageSource?> _traySample = Array.Empty<ImageSource?>();
    private bool _sampleLight;

    private void DrawTraySample()
    {
        int size = Math.Max(16, (int)Math.Round(16 * VisualTreeHelper.GetDpi(this).DpiScaleX));
        PrevFolderIcon.Source = Preview(Gfx.RenderFolderIcon(_traySample, size, _sampleLight, App.Config));
    }

    /// <summary>Draw the preview anew, with the settings as they are. A change fades in over the old picture.</summary>
    private void ShowPreview(bool fade = true)
    {
        if (!PreviewInView) return;
        try
        {
            EndDemo();
            var cfg = App.Config;
            var dpi = VisualTreeHelper.GetDpi(this);
            var (folder, running) = PreviewSample();
            var pics = folder.Items.Select(i => Gfx.PictureFor(i, _entries)).ToList();

            // the taskbar's corner: the folder's icon, and the grouped icons beside it while those are not hidden
            _sampleLight = Gfx.TaskbarIsLight();
            PrevTaskbar.Background = Frozen(Themes.TaskbarColor(_sampleLight));
            System.Windows.Documents.TextElement.SetForeground(PrevTray, _sampleLight ? Brushes.Black : Brushes.White);
            PrevClock.Text = DateTime.Now.ToString("t");
            PrevDate.Text = DateTime.Now.ToString("d");
            _traySample = pics;
            DrawTraySample();
            PrevChevron.Visibility = TrayChevron.IsHidden ? Visibility.Collapsed : Visibility.Visible;
            PrevLoose.ItemsSource = cfg.HideGrouped ? null : pics.Where(p => p != null).Take(4).ToList();

            // the folder, open above it
            var shot = FlyoutWindow.Picture(folder, _entries, running, dpi);
            if (shot == null) return;
            _prevFirstIcon = shot.Value.FirstIcon;
            bool animate = fade && Motion && PrevPopNew.Source != null;
            int n = ++_prevFade;
            PrevPopOld.BeginAnimation(OpacityProperty, null);
            PrevPopNew.BeginAnimation(OpacityProperty, null);
            if (animate)
            {
                PrevPopOld.Source = PrevPopNew.Source;
                PrevPopNew.Source = shot.Value.Picture;
                var leave = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280));
                leave.Completed += (_, _) => { if (n == _prevFade) PrevPopOld.Source = null; };
                PrevPopOld.BeginAnimation(OpacityProperty, leave);
                PrevPopNew.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)));
            }
            else
            {
                PrevPopOld.Source = null;
                PrevPopNew.Source = shot.Value.Picture;
                PrevPopNew.Opacity = 1;
            }
            PlacePreview(shot.Value.Picture);
        }
        catch { /* a preview that can't be drawn must not get in the way of the settings */ }
    }

    /// <summary>Stand the folder's picture over the folder icon, as the real one opens, as far as the room allows.</summary>
    private void PlacePreview(BitmapSource pic)
    {
        PrevGrid.UpdateLayout();
        double roomW = PrevGrid.ActualWidth - 4, roomH = PrevGrid.ActualHeight - 35;
        if (roomW <= 0 || roomH <= 0) return;
        double w = pic.Width * Math.Min(1, Math.Min(roomW / pic.Width, roomH / pic.Height));
        double icon = PrevFolderIcon.TranslatePoint(new Point(PrevFolderIcon.ActualWidth / 2, 0), PrevGrid).X;
        double right = Math.Clamp(PrevGrid.ActualWidth - icon - w / 2, 2, Math.Max(2, PrevGrid.ActualWidth - w - 2));
        PrevPopBox.Margin = new Thickness(2, 4, right, 31);
    }

    private void Preview_Click(object sender, MouseButtonEventArgs e) => PlayDemo("open");

    /// <summary>Stop a demonstration where it is and put the picture back as it stands: folder open, no pointer.</summary>
    private void EndDemo()
    {
        _demo++;
        PrevPopBox.BeginAnimation(OpacityProperty, null);
        PrevPopBox.Opacity = 1;
        PrevPointer.BeginAnimation(OpacityProperty, null);
        PrevPointer.Opacity = 0;
    }

    /// <summary>Move the pointer (its tip) to a place in the picture, at once or gliding there.</summary>
    private void MovePointer(Point to, int ms)
    {
        if (ms <= 0)
        {
            PrevPointer.BeginAnimation(Canvas.LeftProperty, null);
            PrevPointer.BeginAnimation(Canvas.TopProperty, null);
            Canvas.SetLeft(PrevPointer, to.X);
            Canvas.SetTop(PrevPointer, to.Y);
            return;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var time = TimeSpan.FromMilliseconds(ms);
        PrevPointer.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(to.X, time) { EasingFunction = ease });
        PrevPointer.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(to.Y, time) { EasingFunction = ease });
    }

    /// <summary>A ring that spreads from where the pointer clicks.</summary>
    private void Pulse(Point at)
    {
        Canvas.SetLeft(PrevPulse, at.X - PrevPulse.Width / 2);
        Canvas.SetTop(PrevPulse, at.Y - PrevPulse.Height / 2);
        var time = TimeSpan.FromMilliseconds(380);
        PrevPulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.3, 1.2, time));
        PrevPulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.3, 1.2, time));
        PrevPulse.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, 0, time));
    }

    private static void FadeTo(UIElement what, double to, int ms) =>
        what.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));

    /// <summary>Wait; false if another demonstration began meanwhile (this one then stops where it is).</summary>
    private async Task<bool> Wait(int ms, int run)
    {
        await Task.Delay(ms);
        return run == _demo;
    }

    /// <summary>
    /// Act out a setting about behaviour: "open" (how a folder opens: on hover after the chosen time, or on a
    /// click) or "click" (what a left click on an icon in the folder does to the folder).
    /// </summary>
    private async void PlayDemo(string what)
    {
        var cfg = App.Config;
        PreviewNote.Text = what == "open"
            ? !cfg.OpenOnHover ? "Hover is off: the folder opens on a click."
              : cfg.HoverDelayMs <= 0 ? "The folder opens as soon as the pointer is on its icon."
              : $"The folder opens when the pointer rests on its icon for {(cfg.HoverDelayMs <= 200 ? "a moment" : cfg.HoverDelayMs <= 500 ? "half a second" : "a second")}."
            : cfg.CloseAfterClick ? "A left click on an icon closes the folder." : "The folder stays open after a click on an icon.";
        if (!PreviewInView || !Motion || PrevPopNew.Source == null) return;
        try
        {
            EndDemo();
            int run = _demo;
            PrevGrid.UpdateLayout();
            Point icon = PrevFolderIcon.TranslatePoint(new Point(PrevFolderIcon.ActualWidth / 2, PrevFolderIcon.ActualHeight / 2), PrevCanvas);
            if (what == "open")
            {
                PrevPopBox.Opacity = 0;   // the folder is closed
                MovePointer(new Point(Math.Max(14, icon.X - 150), icon.Y - 80), 0);
                PrevPointer.Opacity = 1;
                MovePointer(icon, 600);
                if (!await Wait(600 + (cfg.OpenOnHover ? Math.Max(60, cfg.HoverDelayMs) : 650), run)) return;
                if (!cfg.OpenOnHover)
                {
                    Pulse(icon);
                    if (!await Wait(170, run)) return;
                }
                FadeTo(PrevPopBox, 1, 130);
                if (!await Wait(1300, run)) return;
            }
            else
            {
                MovePointer(icon, 0);
                PrevPointer.Opacity = 1;
                Point tile = PrevPopNew.TranslatePoint(_prevFirstIcon, PrevCanvas);
                if (!await Wait(250, run)) return;
                MovePointer(tile, 520);
                if (!await Wait(620, run)) return;
                Pulse(tile);
                if (!await Wait(200, run)) return;
                if (cfg.CloseAfterClick)
                {
                    FadeTo(PrevPopBox, 0, 150);
                    if (!await Wait(1100, run)) return;
                    FadeTo(PrevPopBox, 1, 150);
                }
                else if (!await Wait(1100, run)) return;
            }
            FadeTo(PrevPointer, 0, 250);
        }
        catch { }
    }

    private async void RestartExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Instance.TrayRetried)
        {
            if (!App.Instance.RestartForTray())
                Say(Ui.Text("Could not restart Tray Folders. Close and reopen it to try again."));
            return;
        }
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
