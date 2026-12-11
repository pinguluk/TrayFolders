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

    public static Theme? Find(string? key) => List.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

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

    /// <summary>The theme a settings value stands for, "Match Windows" resolved.</summary>
    public static Theme Resolve(string? key)
    {
        var t = Find(key) ?? List[0];
        return t.Key == System ? List[WindowsAppsAreLight() ? 1 : 2] : t;
    }

    /// <summary>The accent a theme gets when the user chose none: its own, or Windows'.</summary>
    public static Color OwnAccent(Theme resolved) => resolved.Accent != null ? Parse(resolved.Accent) : WindowsAccent();

    /// <summary>
    /// A colour has to stand out from the surface it is drawn on, whatever the user or Windows picked: push it
    /// towards white (on a dark surface) or black until it does. 3 is enough for shapes, text needs 4.5.
    /// </summary>
    private static Color Legible(Color color, Color surface, bool dark, double min = 3.0)
    {
        for (int i = 0; i < 16 && Contrast(color, surface) < min; i++)
            color = Mix(color, dark ? Colors.White : Colors.Black, 0.18);
        return color;
    }

    /// <summary>Black or white, whichever reads better on a colour.</summary>
    private static Color InkOn(Color surface) =>
        Contrast(Colors.White, surface) >= Contrast(Colors.Black, surface) ? Colors.White : Colors.Black;

    public static void Apply(AppConfig cfg)
    {
        var theme = Resolve(cfg.Theme);
        bool followsWindows = (Find(cfg.Theme) ?? List[0]).Key == System;
        bool taskbarLight = Gfx.TaskbarIsLight();
        Color window = Parse(theme.Window), panel = Parse(theme.Panel), sunken = Parse(theme.Sunken), edge = Parse(theme.Edge);
        Color ink = Parse(theme.Ink), inkSoft = Parse(theme.InkSoft);
        Color accent = Legible(IsColor(cfg.Accent) ? Parse(cfg.Accent) : OwnAccent(theme), panel, theme.Dark);
        Color accentInk = InkOn(accent);
        Color accentSoft = Mix(panel, accent, theme.Dark ? 0.20 : 0.10);
        // the selected row is tinted with the accent, but only as far as the text on it stays readable
        double tint = theme.Dark ? 0.34 : 0.22;
        Color chosen = Mix(panel, accent, tint);
        while (tint > 0.06 && Contrast(ink, chosen) < 4.5) chosen = Mix(panel, accent, tint -= 0.04);

        // the pop-up sits on the taskbar: with "Match Windows" it follows the taskbar's colour, as it always did
        Color fly = followsWindows ? Parse(taskbarLight ? "#F7F3F3F6" : "#F5202028") : Parse(theme.Fly);
        bool flyLight = Luma(fly) > 0.4;
        Color flyInk = flyLight ? Colors.Black : Colors.White;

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
            ["AccentSoft"] = accentSoft,
            ["AccentSoftInk"] = Legible(Mix(accent, theme.Dark ? Colors.White : Colors.Black, 0.30), accentSoft, theme.Dark, 4.5),
            ["ChosenFill"] = chosen,
            ["ControlBg"] = theme.Dark ? Mix(panel, ink, 0.07) : panel,
            ["ControlEdge"] = Mix(edge, ink, theme.Dark ? 0.10 : 0.08),
            ["HoverTint"] = Alpha(ink, 0x16),
            ["PressTint"] = Alpha(ink, 0x26),
            ["ScrollThumb"] = Alpha(ink, 0x55),
            // tray icons are drawn for the taskbar: white ones for a dark taskbar, dark ones for a light one
            ["IconBackdrop"] = Parse(taskbarLight ? "#E9E9EE" : "#2B2B30"),
            ["WarnBg"] = Parse(theme.Dark ? "#40341A" : "#FFF4CE"),
            ["WarnEdge"] = Parse(theme.Dark ? "#6A5522" : "#EBD88A"),
            ["WarnInk"] = Parse(theme.Dark ? "#F5E7BD" : "#2B2620"),
            ["StatusInk"] = Parse(theme.Dark ? "#FFB36B" : "#A14A00"),
            ["FlyBg"] = fly,
            ["FlyEdge"] = Alpha(flyInk, 0x33),
            ["FlyInk"] = flyInk,
            ["FlyStatus"] = Parse(flyLight ? "#A14A00" : "#FFB36B"),
            ["TileHover"] = Alpha(flyInk, 0x26),
            ["TilePressed"] = Alpha(flyInk, 0x14),
            ["TileDrag"] = Alpha(accent, 0x70),
            // a light pop-up over a dark taskbar's white icons (or the other way round) needs something behind them
            ["TileBackdrop"] = flyLight == taskbarLight ? Colors.Transparent : Parse(taskbarLight ? "#E9E9EE" : "#2B2B30"),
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

    /// <summary>A brush of the current theme, by its resource name.</summary>
    public static Brush Brush(string key) => Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
}
