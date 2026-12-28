using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrayFolders;

/// <summary>One symbol of the built-in list.</summary>
internal sealed record BuiltInIcon(string Key, string Name, int Code)
{
    public string Glyph => char.ConvertFromUtf32(Code);
    /// <summary>What Folder.Icon holds when this symbol is chosen.</summary>
    public string Spec => FolderIcons.BuiltInPrefix + Key;
}

/// <summary>
/// A folder's own tray icon. Folder.Icon is empty (the icon is made from the icons inside the folder, see
/// Gfx.RenderFolderIcon), "builtin:key" (a symbol from the list below, drawn in the taskbar's text colour like
/// Windows' own tray icons) or the path of a picture, icon or program file.
/// </summary>
internal static class FolderIcons
{
    public const string BuiltInPrefix = "builtin:";

    // Windows' own symbol fonts: the first comes with Windows 11, the second with Windows 10 and 11.
    private static readonly string[] SymbolFonts = { "Segoe Fluent Icons", "Segoe MDL2 Assets" };

    /// <summary>The built-in list, in the order the manager window shows it (rows of eight).</summary>
    public static readonly IReadOnlyList<BuiltInIcon> List = new BuiltInIcon[]
    {
        new("folder", "Folder", 0xE8B7), new("list", "List", 0xE71D), new("grid", "Grid", 0xF0E2), new("star", "Star", 0xE734),
        new("heart", "Heart", 0xEB51), new("pin", "Pin", 0xE718), new("home", "Home", 0xE80F), new("tag", "Tag", 0xE8EC),

        new("games", "Games", 0xE7FC), new("music", "Music", 0xE8D6), new("video", "Video", 0xE714), new("pictures", "Pictures", 0xE8B9),
        new("camera", "Camera", 0xE722), new("microphone", "Microphone", 0xE720), new("headphones", "Headphones", 0xE7F6), new("sound", "Sound", 0xE767),

        new("web", "Web", 0xE774), new("cloud", "Cloud", 0xE753), new("wifi", "Wi-Fi", 0xE701), new("bluetooth", "Bluetooth", 0xE702),
        new("vpn", "VPN", 0xE705), new("downloads", "Downloads", 0xE896), new("sync", "Sync", 0xE895), new("sharing", "Sharing", 0xE72D),

        new("chat", "Chat", 0xE8BD), new("mail", "Mail", 0xE715), new("people", "People", 0xE716), new("phone", "Phone", 0xE8EA),
        new("calendar", "Calendar", 0xE787), new("clock", "Clock", 0xE823), new("work", "Work", 0xE821), new("shopping", "Shopping", 0xE719),

        new("settings", "Settings", 0xE713), new("tools", "Tools", 0xE90F), new("utilities", "Utilities", 0xEC7A), new("code", "Code", 0xE943),
        new("terminal", "Terminal", 0xE756), new("security", "Security", 0xEA18), new("lock", "Lock", 0xE72E), new("keys", "Keys", 0xE8D7),

        new("display", "Display", 0xE7F4), new("laptop", "Laptop", 0xE7F8), new("keyboard", "Keyboard", 0xE765), new("mouse", "Mouse", 0xE962),
        new("drives", "Drives", 0xEDA2), new("hardware", "Hardware", 0xE950), new("battery", "Battery", 0xE83F), new("power", "Power", 0xE945),
    };

    private static readonly Dictionary<int, Typeface?> FontCache = new();
    private static readonly Dictionary<string, BitmapSource?> FileCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The built-in symbol this setting names, or null.</summary>
    public static BuiltInIcon? BuiltIn(string? spec)
    {
        if (spec == null || !spec.StartsWith(BuiltInPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        string key = spec[BuiltInPrefix.Length..];
        return List.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>True when this setting names a file rather than a built-in symbol or nothing.</summary>
    public static bool IsFile(string? spec) =>
        !string.IsNullOrWhiteSpace(spec) && !spec.StartsWith(BuiltInPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The folder's own icon at size×size pixels. Null when it has none, or when the symbol or the file cannot
    /// be had (a file moved away, a Windows without the symbol font): the folder then shows the icons inside.
    /// </summary>
    public static BitmapSource? Own(string? spec, int size, bool lightTaskbar, Color? tile = null, bool padding = false)
        => RenderOwn(spec, size, lightTaskbar, tile, padding, null);

    internal static BitmapSource? RenderOwn(string? spec, int size, bool lightTaskbar, Color? tile, bool padding, Color? ink)
    {
        if (string.IsNullOrWhiteSpace(spec) || size <= 0) return null;
        try
        {
            if (spec.StartsWith(BuiltInPrefix, StringComparison.OrdinalIgnoreCase))
                return BuiltIn(spec) is { } symbol ? DrawSymbol(symbol, size, lightTaskbar, tile, padding, ink) : null;
            return FromFile(spec, size) is { } picture ? Fit(picture, size) : null;
        }
        catch { return null; }
    }

    /// <summary>The first of Windows' symbol fonts that has this symbol.</summary>
    private static Typeface? FontWith(int code)
    {
        lock (FontCache)
        {
            if (FontCache.TryGetValue(code, out var known)) return known;
            Typeface? found = null;
            foreach (string name in SymbolFonts)
            {
                // asking for a font that is not installed quietly gives another one: check that the symbol is really there
                var face = new Typeface(new FontFamily(name), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                if (face.TryGetGlyphTypeface(out var glyphs) && glyphs.CharacterToGlyphMap.ContainsKey(code)) { found = face; break; }
            }
            return FontCache[code] = found;
        }
    }

    /// <summary>
    /// The symbol fills the same space with or without a tile. Choose black or white for the
    /// colour showing through the tile, including the taskbar when the tile is transparent.
    /// </summary>
    private static BitmapSource? DrawSymbol(BuiltInIcon symbol, int size, bool lightTaskbar, Color? tile, bool padding, Color? ink)
    {
        var face = FontWith(symbol.Code);
        if (face == null) return null;
        var brush = new SolidColorBrush(ink ?? Themes.TrayInk(tile, lightTaskbar));
        brush.Freeze();
        double room = padding ? Math.Max(8, Math.Round(size * 0.68)) : size;
        var text = new FormattedText(symbol.Glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, room, brush, 1.0);
        var shape = text.BuildGeometry(new Point(0, 0));
        Rect drawn = shape.Bounds;
        if (drawn.IsEmpty || drawn.Width <= 0 || drawn.Height <= 0) return null;

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (tile is { } back)
            {
                var fill = new SolidColorBrush(back);
                fill.Freeze();
                double radius = size * 0.22;
                dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, size, size), radius, radius);
            }
            // centre what is actually drawn; whole pixels keep the strokes as sharp as the font drew them
            double fit = Math.Min(1, Math.Min(room / drawn.Width, room / drawn.Height));
            if (fit < 1)
            {
                dc.PushTransform(new TranslateTransform((size - drawn.Width * fit) / 2, (size - drawn.Height * fit) / 2));
                dc.PushTransform(new ScaleTransform(fit, fit));
                dc.PushTransform(new TranslateTransform(-drawn.X, -drawn.Y));
            }
            else
                dc.PushTransform(new TranslateTransform(Math.Round((size - drawn.Width) / 2 - drawn.X),
                                                        Math.Round((size - drawn.Height) / 2 - drawn.Y)));
            dc.DrawGeometry(brush, null, shape);
        }
        return Render(dv, size);
    }

    /// <summary>
    /// The picture in a file: a picture or .ico as it is; anything else by the first icon stored in it (a program, a
    /// DLL: <see cref="Gfx.OwnIcon"/>), else by the icon Windows shows for the file's type.
    /// </summary>
    private static BitmapSource? FromFile(string path, int size)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists) return null;
        }
        catch { return null; }

        string key = $"{info.FullName}|{info.LastWriteTimeUtc.Ticks}|{info.Length}|{size}";
        lock (FileCache)
        {
            if (FileCache.TryGetValue(key, out var cached)) return cached;
        }

        BitmapSource? picture = null;
        try
        {
            using var file = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoder = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                                               BitmapCacheOption.OnLoad);
            // an .ico holds several sizes: take the smallest that is big enough, else the biggest, at its best colour depth
            BitmapSource best = decoder.Frames
                .OrderBy(f => f.PixelWidth >= size ? 0 : 1)
                .ThenBy(f => f.PixelWidth >= size ? f.PixelWidth : -f.PixelWidth)
                .ThenByDescending(f => f.Format.BitsPerPixel)
                .First();
            // a photo is far bigger than any tray icon: keep a small copy, not the photo
            int longest = Math.Max(best.PixelWidth, best.PixelHeight);
            if (longest > 256)
            {
                double k = 256.0 / longest;
                best = new CachedBitmap(new TransformedBitmap(best, new ScaleTransform(k, k)),
                                        BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            best.Freeze();
            picture = best;
        }
        catch { /* not a picture: fall through to the icon Windows shows for the file */ }
        picture ??= Gfx.ExeIcon(info.FullName) as BitmapSource;

        lock (FileCache)
        {
            if (FileCache.Count > 64) FileCache.Clear();
            FileCache[key] = picture;
        }
        return picture;
    }

    /// <summary>Scale a picture to fill the icon's square as far as its shape allows, centred.</summary>
    private static BitmapSource Fit(BitmapSource picture, int size)
    {
        double k = Math.Min((double)size / picture.PixelWidth, (double)size / picture.PixelHeight);
        double w = Math.Max(1, Math.Round(picture.PixelWidth * k)), h = Math.Max(1, Math.Round(picture.PixelHeight * k));
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
            dc.DrawImage(picture, new Rect(Math.Round((size - w) / 2), Math.Round((size - h) / 2), w, h));
        return Render(dv, size);
    }

    private static BitmapSource Render(DrawingVisual dv, int size)
    {
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
