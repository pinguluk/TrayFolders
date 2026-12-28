using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace TrayFolders;

/// <summary>
/// One look for the app's window and the folder pop-up. Colours are "#RRGGBB" ("#AARRGGBB" for the pop-up,
/// which is slightly see-through). No accent: Windows' own accent colour is used.
/// </summary>
internal sealed record Theme(string Key, string Name, bool Dark, string Window, string Panel, string Sunken, string Edge,
                             string Ink, string InkSoft, string? Accent, string Fly);

/// <summary>
/// The themes, and turning the chosen one into the brushes both windows draw with. The brushes live in the
/// application's resources under fixed names, and the XAML refers to them dynamically, so a change of theme
/// shows at once.
/// </summary>
internal static class Themes
{
    public const string System = "system";
    /// <summary>Not in the list: a theme made from one colour of the user's own (<see cref="FromColor"/>).</summary>
    public const string Custom = "custom";

    public static readonly IReadOnlyList<Theme> List = new Theme[]
    {
        new(System, "Match Windows", false, "", "", "", "", "", "", null, ""),
        new("light", "Light", false, "#F3F3F3", "#FFFFFF", "#F4F4F4", "#E0E0E0", "#1B1B1B", "#606060", null, "#F7F3F3F6"),
        new("dark", "Dark", true, "#202020", "#2B2B2B", "#353535", "#434343", "#F2F2F2", "#A8A8A8", null, "#F5202028"),
        new("black", "Black", true, "#000000", "#0E0E0E", "#191919", "#2A2A2A", "#F2F2F2", "#9A9A9A", null, "#F2000000"),
        new("midnight", "Midnight", true, "#0F1420", "#171E2E", "#1F2840", "#2C3752", "#E6EBF5", "#93A0BA", "#6EA8FF", "#F2101624"),
        new("slate", "Slate", true, "#2A2F3A", "#333A47", "#3D4554", "#4C5567", "#E5E9F0", "#A7B0BF", "#7FC4DE", "#F22A2F3A"),
        new("forest", "Forest", true, "#16201A", "#1E2B23", "#27382D", "#35493C", "#E4EFE6", "#9DB5A3", "#6FCF8E", "#F217221B"),
        new("grape", "Grape", true, "#1C1929", "#262237", "#312C47", "#433C60", "#ECE8F7", "#A9A1C6", "#B48CFF", "#F21D1A2B"),
        new("sand", "Sand", false, "#F4EFE6", "#FFFBF4", "#F2EBDF", "#E0D6C6", "#2B2620", "#6E6557", "#B5651D", "#F7F6F1E8"),
        new("rose", "Rose", false, "#FBF1F3", "#FFFFFF", "#F9EBEE", "#EDD5DA", "#2C1F23", "#74585F", "#C2416B", "#F7FCF3F5"),
    };

    /// <summary>Accent colours offered next to "the theme's own".</summary>
    public static readonly IReadOnlyList<(string Name, string Hex)> Accents = new[]
    {
        ("Blue", "#2F7FE6"), ("Teal", "#149E8E"), ("Green", "#3FA34D"), ("Amber", "#D68A0C"),
        ("Orange", "#E0632B"), ("Red", "#D64545"), ("Pink", "#D6478C"), ("Purple", "#8B5CF6"),
    };

    /// <summary>The theme in use, with "Match Windows" already turned into Light or Dark.</summary>
    public static Theme Current { get; private set; } = List[1];
    public static Color AccentColor { get; private set; } = Parse("#0067C0");
    /// <summary>Is the folder pop-up light? (It can differ from the window: "Match Windows" follows the taskbar.)</summary>
    public static bool FlyoutLight { get; private set; }

    /// <summary>
    /// May things move? Off when Windows is set to show no animations (Settings → Accessibility → Visual effects →
    /// Animation effects): then the pop-up, the pickers and the preview appear and go at once.
    /// </summary>
    public static bool Motion => MotionOverride ?? SystemParameters.ClientAreaAnimation;
    /// <summary>For the off-screen checks: animations on or off whatever Windows says. Null: as Windows says.</summary>
    internal static bool? MotionOverride = null;

    public static Theme? Find(string? key) => List.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

    public static bool IsCustom(string? key) => string.Equals(key, Custom, StringComparison.OrdinalIgnoreCase);

    /// <summary>A colour as "#RRGGBB".</summary>
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color Parse(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return Colors.Gray; }
    }

    public static bool IsColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try { return ColorConverter.ConvertFromString(hex) is Color; }
        catch { return false; }
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// <summary>A see-through colour as it looks on a solid one.</summary>
    private static Color Over(Color top, Color under)
    {
        double a = top.A / 255.0;
        return Color.FromRgb((byte)Math.Round(top.R * a + under.R * (1 - a)), (byte)Math.Round(top.G * a + under.G * (1 - a)),
                             (byte)Math.Round(top.B * a + under.B * (1 - a)));
    }

    /// <summary>A surface as it is, with the pointer on it and pressed: the hover and the pressed tint over it.</summary>
    private static Color[] Touched(Color surface, Color hover, Color press) => new[] { surface, Over(hover, surface), Over(press, surface) };

    /// <summary>Perceived lightness, 0 (black) to 1 (white).</summary>
    public static double Luma(Color c)
    {
        static double Lin(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double la = Luma(a), lb = Luma(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The contrast of a colour with the one of several surfaces it stands out from least.</summary>
    private static double Worst(Color color, IEnumerable<Color> surfaces) => surfaces.Min(s => Contrast(color, s));

    private static bool Setting(string name, bool fallback)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue(name) is int v ? v != 0 : fallback;
        }
        catch { return fallback; }
    }

    /// <summary>Windows' "app mode" (Settings → Personalization → Colours).</summary>
    public static bool WindowsAppsAreLight() => Setting("AppsUseLightTheme", true);

    /// <summary>The colour Windows uses for highlights, as the user set it.</summary>
    public static Color WindowsAccent()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (k?.GetValue("AccentColor") is int abgr)
                return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }
        catch { }
        return Parse("#0067C0");
    }

    /// <summary>
    /// The theme a settings value stands for, "Match Windows" resolved. <paramref name="ownColor"/> is the
    /// colour for "custom".
    /// </summary>
    public static Theme Resolve(string? key, string? ownColor = null)
    {
        if (IsCustom(key) && IsColor(ownColor)) return FromColor(Parse(ownColor!));
        var t = Find(key) ?? List[0];
        return t.Key == System ? List[WindowsAppsAreLight() ? 1 : 2] : t;
    }

    /// <summary>
    /// A whole theme from one colour: the colour is the window's, the rest is made from it the way the built-in
    /// themes are built (panels a little lighter, edges a little stronger, text black or white, whichever
    /// reads better). No highlight colour of its own: Windows' is used.
    /// </summary>
    public static Theme FromColor(Color c)
    {
        c = Color.FromRgb(c.R, c.G, c.B);
        bool dark = Contrast(Colors.White, c) >= Contrast(Colors.Black, c);
        // A colour in the middle tones leaves white and black text alike too little room, the more so under the
        // pointer's tint: it is taken a little darker (or lighter) until its text reads well.
        c = Legible(c, dark ? Colors.White : Colors.Black, !dark, 5.5);
        // On a really dark colour the panels stand out by being lighter, as in the built-in dark themes. On a
        // medium one (a strong red, a full blue) that would cost the white text its contrast: there they are darker.
        bool deep = Luma(c) < 0.06;
        Color panel = !dark ? Mix(c, Colors.White, 0.55) : deep ? Mix(c, Colors.White, 0.06) : Mix(c, Colors.Black, 0.16);
        Color sunken = !dark ? Mix(c, Colors.Black, 0.03) : deep ? Mix(c, Colors.White, 0.11) : Mix(c, Colors.Black, 0.27);
        Color edge = !dark ? Mix(c, Colors.Black, 0.12) : Mix(c, Colors.White, deep ? 0.19 : 0.24);
        Color ink = Legible(Mix(dark ? Colors.White : Colors.Black, c, 0.08), panel, dark, 9);
        Color inkSoft = Legible(Mix(ink, panel, 0.40), panel, dark, 4.5);
        return new Theme(Custom, "Your own", dark, Hex(c), Hex(panel), Hex(sunken), Hex(edge), Hex(ink), Hex(inkSoft), null,
                         (dark ? "#F5" : "#F7") + Hex(c)[1..]);
    }

    /// <summary>The accent a theme gets when the user chose none: its own, or Windows'.</summary>
    public static Color OwnAccent(Theme resolved) => resolved.Accent != null ? Parse(resolved.Accent) : WindowsAccent();

    /// <summary>
    /// A colour has to stand out from the surface it is drawn on, whatever the user or Windows picked: push it
    /// towards white (on a dark surface) or black until it does. 3 is enough for shapes, text needs 4.5.
    /// </summary>
    private static Color Legible(Color color, Color surface, bool dark, double min = 3.0) => Legible(color, new[] { surface }, dark, min);

    /// <summary>The same for a colour that is drawn on several surfaces: until it stands out from each of them.</summary>
    private static Color Legible(Color color, IReadOnlyCollection<Color> surfaces, bool dark, double min = 3.0)
    {
        for (int i = 0; i < 16 && Worst(color, surfaces) < min; i++)
            color = Mix(color, dark ? Colors.White : Colors.Black, 0.18);
        return color;
    }

    /// <summary>Black or white, whichever reads better on a colour.</summary>
    public static Color InkOn(Color surface) =>
        Contrast(Colors.White, surface) >= Contrast(Colors.Black, surface) ? Colors.White : Colors.Black;

    internal static Color IconBackdrop(AppConfig cfg, bool light, bool taskbarLight)
    {
        if (cfg.IconBackground == "none" || cfg.IconBackgroundOpacity == 0) return Colors.Transparent;
        Color background;
        if (IsColor(cfg.IconBackground)) background = Parse(cfg.IconBackground);
        else if (light == taskbarLight) return Colors.Transparent;
        else background = Parse(taskbarLight ? "#E9E9EE" : "#2B2B30");
        return Alpha(background, (byte)Math.Round(cfg.IconBackgroundOpacity * 255.0 / 100));
    }

    internal static Color TaskbarColor(bool light) =>
        light ? Color.FromRgb(0xED, 0xED, 0xF0) : Color.FromRgb(0x1C, 0x1C, 0x1F);

    internal static Color TrayInk(Color? tile, bool light) =>
        InkOn(Over(tile ?? Colors.Transparent, TaskbarColor(light)));

    public static void Apply(AppConfig cfg)
    {
        var theme = Resolve(cfg.Theme, cfg.ThemeColor);
        bool taskbarLight = Gfx.TaskbarIsLight();
        Color window = Parse(theme.Window), panel = Parse(theme.Panel), sunken = Parse(theme.Sunken), edge = Parse(theme.Edge);
        Color ink = Parse(theme.Ink);
        bool dark = theme.Dark;
        Color accent = Legible(IsColor(cfg.Accent) ? Parse(cfg.Accent) : OwnAccent(theme), panel, dark);
        Color accentInk = InkOn(accent);
        Color control = dark ? Mix(panel, ink, 0.07) : panel;
        // Every text has to read at 4.5 to 1 on whatever it sits on, with the pointer on it and pressed too.
        // The pointer's tint is lighter where even the main text would fall short under it.
        byte hoverA = 0x16, pressA = 0x26;
        while (pressA > 0x0E && Worst(ink, new[] { panel, sunken, control }.Select(s => Over(Alpha(ink, pressA), s))) < 4.5)
        {
            pressA -= 4;
            hoverA -= 2;
        }
        Color hover = Alpha(ink, hoverA), press = Alpha(ink, pressA);
        var plain = new List<Color> { window };
        plain.AddRange(Touched(panel, hover, press));
        plain.AddRange(Touched(sunken, hover, press));
        plain.AddRange(Touched(control, hover, press));
        // the quieter text (hints, the names of closed apps, a folder's note) is pulled back as far as it takes
        Color inkSoft = Legible(Parse(theme.InkSoft), plain, dark, 4.5);
        // The selected row and a marked folder are tinted with the accent, but only as far as the text on them
        // stays readable.
        Color Tinted(int percent)
        {
            Color c = Mix(panel, accent, percent / 100.0);
            while (percent > 6 && Math.Min(Worst(ink, Touched(c, hover, press)), Worst(inkSoft, Touched(c, hover, press))) < 4.5)
                c = Mix(panel, accent, (percent -= 2) / 100.0);
            return c;
        }
        Color chosen = Tinted(dark ? 34 : 22);
        Color accentSoft = Tinted(dark ? 20 : 10);
        var all = new List<Color>(plain);
        all.AddRange(Touched(chosen, hover, press));
        all.AddRange(Touched(accentSoft, hover, press));
        inkSoft = Legible(inkSoft, all, dark, 4.5);
        if (Worst(inkSoft, all) < 4.5) inkSoft = ink;
        // the accent as text or as a symbol on the panels (an eye that is switched on)
        var onPanels = new List<Color>(Touched(panel, hover, press));
        onPanels.AddRange(Touched(sunken, hover, press));
        onPanels.AddRange(Touched(accentSoft, hover, press));
        Color accentText = Legible(accent, onPanels, dark, 4.5);
        if (Worst(accentText, onPanels) < 4.5) accentText = ink;
        // an accent button under the pointer and pressed: a little further from its text
        Color awayFromInk = accentInk == Colors.White ? Colors.Black : Colors.White;
        // The ring round a control reached with Tab: the accent, standing out from every surface it can be drawn on
        // as far as a sign has to (3 to 1), the yellow strips' too, under the pointer or not.
        Color warnBg = Parse(dark ? "#40341A" : "#FFF4CE");
        var ringOn = new List<Color>(all) { warnBg };
        Color focusRing = Legible(accent, ringOn, dark);
        if (Worst(focusRing, ringOn) < 3) focusRing = ink;

        Color fly = FlyColor(cfg.Theme, cfg.FlyoutTheme, cfg.ThemeColor, cfg.FlyoutColor);
        bool flyLight = Luma(fly) > 0.4;
        // The pop-up's text is black or white, whichever reads better on its colour. On a mid-tone colour of
        // one's own that can be black while flyLight (it decides the square behind the icons) says dark.
        Color flySolid = Color.FromRgb(fly.R, fly.G, fly.B);
        Color flyInk = InkOn(flySolid);
        bool flyDark = flyInk == Colors.White;
        // The pop-up is a little see-through: its text has to read over a black and over a white desktop alike,
        // also on a tile under the pointer (whose tint is lighter where it would cost the names their contrast).
        var flyOn = new[] { Over(fly, Colors.Black), Over(fly, Colors.White) };
        byte tileA = 0x26;
        while (tileA > 0x0E && Worst(flyInk, flyOn.Select(s => Over(Alpha(flyInk, tileA), s))) < 4.5) tileA -= 4;
        var flyText = flyOn.Concat(flyOn.Select(s => Over(Alpha(flyInk, tileA), s))).ToArray();
        // the quieter text (the header, the names under the icons): a quarter of the way towards the pop-up's
        // colour, pulled back as far as it takes to stay readable
        Color flySoft = Legible(Mix(flyInk, flySolid, 0.25), flyText, flyDark, 4.5);
        if (Worst(flySoft, flyText) < 4.5) flySoft = flyInk;
        Color flyStatus = Legible(Parse(flyDark ? "#FFB36B" : "#A14A00"), flyOn, flyDark, 4.5);
        if (Worst(flyStatus, flyOn) < 4.5) flyStatus = flyInk;
        // Behind each icon in the pop-up. Left to the app: tray icons are drawn for the taskbar, so a light
        // pop-up over a dark taskbar's white icons (or the other way round) gets a soft square behind them.
        Color backdrop = IconBackdrop(cfg, flyLight, taskbarLight);

        Current = theme;
        AccentColor = accent;
        FlyoutLight = flyLight;

        var r = new Dictionary<string, Color>
        {
            ["WinBg"] = window,
            ["PanelBg"] = panel,
            ["SunkenBg"] = sunken,
            ["Edge"] = edge,
            ["Ink"] = ink,
            ["InkSoft"] = inkSoft,
            ["InkFaint"] = Mix(inkSoft, panel, 0.25),
            ["Accent"] = accent,
            ["AccentInk"] = accentInk,
            ["AccentHover"] = Mix(accent, awayFromInk, 0.12),
            ["AccentPress"] = Mix(accent, awayFromInk, 0.24),
            ["AccentText"] = accentText,
            ["FocusRing"] = focusRing,
            ["AccentSoft"] = accentSoft,
            ["AccentSoftInk"] = Legible(Mix(accent, dark ? Colors.White : Colors.Black, 0.30), accentSoft, dark, 4.5),
            ["ChosenFill"] = chosen,
            ["ControlBg"] = control,
            ["ControlEdge"] = Mix(edge, ink, dark ? 0.10 : 0.08),
            ["ControlHover"] = Over(hover, control),
            ["ControlPress"] = Over(press, control),
            ["HoverTint"] = hover,
            ["PressTint"] = press,
            ["ScrollThumb"] = Alpha(ink, 0x55),
            // tray icons are drawn for the taskbar: white ones for a dark taskbar, dark ones for a light one
            ["IconBackdrop"] = Parse(taskbarLight ? "#E9E9EE" : "#2B2B30"),
            ["WarnBg"] = warnBg,
            ["WarnEdge"] = Parse(dark ? "#6A5522" : "#EBD88A"),
            ["WarnInk"] = Parse(dark ? "#F5E7BD" : "#2B2620"),
            ["FlyBg"] = fly,
            ["FlyEdge"] = Alpha(flyInk, 0x33),
            ["FlyInk"] = flyInk,
            ["FlyInkSoft"] = flySoft,
            ["FlyStatus"] = flyStatus,
            ["TileHover"] = Alpha(flyInk, tileA),
            ["TilePressed"] = Alpha(flyInk, Math.Min((byte)0x14, tileA)),
            ["TileBackdrop"] = backdrop,
        };

        var app = Application.Current;
        if (app == null) return;
        foreach (var (key, color) in r)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            app.Resources[key] = brush;
        }
    }

    /// <summary>
    /// The colour of the folder pop-up for a window theme and a pop-up theme (empty: the window's). The pop-up
    /// sits on the taskbar, so "Match Windows" means the taskbar's colour for it, as it always did. The two
    /// colours are the user's own, for a "custom" window theme and a "custom" pop-up.
    /// </summary>
    public static Color FlyColor(string? windowTheme, string? flyTheme, string? windowColor = null, string? flyColor = null)
    {
        if (IsCustom(flyTheme) && IsColor(flyColor)) return Parse(FromColor(Parse(flyColor!)).Fly);
        var choice = string.IsNullOrEmpty(flyTheme) ? null : Find(flyTheme);
        if (choice == null && IsCustom(windowTheme) && IsColor(windowColor)) return Parse(FromColor(Parse(windowColor!)).Fly);
        choice ??= Find(windowTheme) ?? List[0];
        return choice.Key == System ? Parse(Gfx.TaskbarIsLight() ? "#F7F3F3F6" : "#F5202028") : Parse(choice.Fly);
    }

    /// <summary>A brush of the current theme, by its resource name.</summary>
    public static Brush Brush(string key) => Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
}
