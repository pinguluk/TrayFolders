using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TrayFolders;

/// <summary>Bitmap helpers: icon pictures, pixel grabs for matching, and HICON rendering for the folder icons.</summary>
internal static class Gfx
{
    private static readonly Dictionary<string, ImageSource?> PictureCache = new();
    private static readonly Dictionary<string, ImageSource?> OwnIconCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource?> TypeIconCache = new(StringComparer.OrdinalIgnoreCase);
    // the files OwnIcon found missing: TypeIcon need not ask again (on a network drive that is offline, each ask waits)
    private static readonly HashSet<string> Missing = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? DecodePng(byte[]? png)
    {
        if (png == null || png.Length < 16) return null;
        try
        {
            using var ms = new MemoryStream(png);
            var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource f = dec.Frames[0];
            f.Freeze();
            return f;
        }
        catch { return null; }
    }

    /// <summary>
    /// The icon a program shows for itself: <see cref="OwnIcon"/>, else Windows' icon for the file's type (a program
    /// file that stores no icon gets Windows' plain program icon).
    /// </summary>
    public static ImageSource? ExeIcon(string path) => OwnIcon(path) ?? TypeIcon(path);

    /// <summary>
    /// The first icon stored in the file, whatever the file is called; null when it stores none or cannot be read.
    /// For a program that is the icon File Explorer shows for it. Windows' icon for the file's type would not do: a
    /// tray program whose file does not end in .exe (a .bin, say) gets the blank page Windows shows for an unknown type.
    /// </summary>
    public static ImageSource? OwnIcon(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        lock (OwnIconCache)
        {
            if (OwnIconCache.TryGetValue(path, out var cached)) return cached;
            ImageSource? result = null;
            try
            {
                // the size SHGetFileInfo's large icons have (TypeIcon), so a picture is as sharp as it was
                int size = Native.GetSystemMetrics(Native.SM_CXICON);
                if (!File.Exists(path))
                {
                    lock (Missing) Missing.Add(path);
                }
                else if (Native.SHDefExtractIcon(path, 0, 0, out IntPtr icon, IntPtr.Zero, (uint)(size > 0 ? size : 32)) == 0 &&
                         icon != IntPtr.Zero)
                    result = FromIcon(icon);
            }
            catch { }
            OwnIconCache[path] = result;
            return result;
        }
    }

    /// <summary>Windows' icon for the file as File Explorer would show it: the icon of its type, unless the type's icon is the file's own.</summary>
    public static ImageSource? TypeIcon(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        lock (TypeIconCache)
        {
            if (TypeIconCache.TryGetValue(path, out var cached)) return cached;
            ImageSource? result = null;
            bool missing;
            lock (Missing) missing = Missing.Contains(path);
            try
            {
                if (!missing && File.Exists(path))
                {
                    var info = new Native.SHFILEINFO();
                    IntPtr r = Native.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<Native.SHFILEINFO>(),
                        Native.SHGFI_ICON | Native.SHGFI_LARGEICON);
                    if (r != IntPtr.Zero && info.hIcon != IntPtr.Zero)
                        result = FromIcon(info.hIcon);
                }
            }
            catch { }
            TypeIconCache[path] = result;
            return result;
        }
    }

    /// <summary>A frozen picture of the icon; the icon itself is destroyed.</summary>
    internal static ImageSource? FromIcon(IntPtr icon)
    {
        try
        {
            var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally { Native.DestroyIcon(icon); }
    }

    /// <summary>
    /// Picture for a registry entry: the icon as its app draws it now, when that is known (<see cref="LiveIcons"/>),
    /// else Explorer's own snapshot when it is sharp enough, else the program's own icon. A small snapshot still
    /// beats the icon of the file's type, which shows nothing of the app.
    /// </summary>
    public static ImageSource? Picture(TrayRegEntry e)
    {
        if (LiveIcons.For(e) is { } live) return live;
        string cacheKey = e.Key + ":" + (e.IconPng?.Length ?? 0);
        lock (PictureCache)
        {
            if (PictureCache.TryGetValue(cacheKey, out var cached)) return cached;
        }
        BitmapSource? snap = DecodePng(e.IconPng);
        ImageSource? pic = snap;
        if (snap == null || snap.PixelWidth < 20)
            pic = OwnIcon(e.ExePath) ?? snap ?? TypeIcon(e.ExePath);
        lock (PictureCache) PictureCache[cacheKey] = pic;
        return pic;
    }

    public static ImageSource? PictureFor(FolderItem item, IReadOnlyList<TrayRegEntry> all)
    {
        var entry = all.FirstOrDefault(e => e.Key == item.RegKey) ?? TrayRegistry.Siblings(all, item).FirstOrDefault();
        return LiveFor(item, all) ?? (entry != null ? Picture(entry) : null) ?? ExeIcon(item.ExePath);
    }

    /// <summary>
    /// The icon as its app draws it now (<see cref="LiveIcons"/>), or null: from any record that stands for the
    /// item (Explorer keeps a new one when the program's path is spelled differently), else from its own.
    /// </summary>
    public static BitmapSource? LiveFor(FolderItem item, IReadOnlyList<TrayRegEntry> all)
    {
        if (!LiveIcons.On) return null;
        foreach (var e in TrayRegistry.Siblings(all, item))
            if (LiveIcons.For(e) is { } live) return live;
        var own = all.FirstOrDefault(e => e.Key == item.RegKey) ?? TrayRegistry.Siblings(all, item).FirstOrDefault();
        return own != null ? LiveIcons.For(own, all) : null;
    }

    /// <summary>Straight-alpha BGRA pixels of <paramref name="src"/> scaled to size×size.</summary>
    public static byte[]? ToBgra(BitmapSource src, int size)
    {
        try
        {
            BitmapSource s = src;
            if (s.PixelWidth != size || s.PixelHeight != size)
            {
                var t = new TransformedBitmap(s, new ScaleTransform((double)size / s.PixelWidth, (double)size / s.PixelHeight));
                t.Freeze();
                s = t;
            }
            var conv = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var raw = new byte[w * h * 4];
            conv.CopyPixels(raw, w * 4, 0);
            if (w == size && h == size) return raw;
            // scaling can be off by a pixel; copy the overlap into an exact buffer
            var buf = new byte[size * size * 4];
            int cw = Math.Min(w, size), ch = Math.Min(h, size);
            for (int y = 0; y < ch; y++) Buffer.BlockCopy(raw, y * w * 4, buf, y * size * 4, cw * 4);
            return buf;
        }
        catch { return null; }
    }

    /// <summary>BGRA pixels of a screen rectangle (physical pixels).</summary>
    public static byte[]? CaptureScreen(int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return null;
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        IntPtr mem = Native.CreateCompatibleDC(screen);
        var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr dib = Native.CreateDIBSection(screen, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        try
        {
            if (dib == IntPtr.Zero) return null;
            IntPtr old = Native.SelectObject(mem, dib);
            bool ok = Native.BitBlt(mem, 0, 0, w, h, screen, x, y, Native.SRCCOPY);
            var buf = new byte[w * h * 4];
            if (ok) Marshal.Copy(bits, buf, 0, buf.Length);
            Native.SelectObject(mem, old);
            return ok ? buf : null;
        }
        finally
        {
            if (dib != IntPtr.Zero) Native.DeleteObject(dib);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>BGRA pixels of a whole window via PrintWindow (works for composition/XAML windows).</summary>
    public static byte[]? CaptureWindow(IntPtr hwnd, out int w, out int h)
    {
        w = h = 0;
        if (!Native.GetWindowRect(hwnd, out var r) || r.Width <= 0 || r.Height <= 0) return null;
        w = r.Width; h = r.Height;
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        IntPtr mem = Native.CreateCompatibleDC(screen);
        var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr dib = Native.CreateDIBSection(screen, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        try
        {
            if (dib == IntPtr.Zero) return null;
            IntPtr old = Native.SelectObject(mem, dib);
            bool ok = Native.PrintWindow(hwnd, mem, 2 /* PW_RENDERFULLCONTENT */);
            var buf = new byte[w * h * 4];
            if (ok) Marshal.Copy(bits, buf, 0, buf.Length);
            Native.SelectObject(mem, old);
            return ok ? buf : null;
        }
        finally
        {
            if (dib != IntPtr.Zero) Native.DeleteObject(dib);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Cut a size×size square out of a larger BGRA buffer; null when out of bounds or a flat colour.</summary>
    public static byte[]? Slice(byte[] src, int srcW, int srcH, int x, int y, int size)
    {
        if (x < 0 || y < 0 || x + size > srcW || y + size > srcH) return null;
        var buf = new byte[size * size * 4];
        for (int row = 0; row < size; row++)
            Buffer.BlockCopy(src, ((y + row) * srcW + x) * 4, buf, row * size * 4, size * 4);
        return IsFlat(buf) ? null : buf;
    }

    public static bool IsFlat(byte[] bgra)
    {
        int min = 255, max = 0;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int v = (bgra[i] + bgra[i + 1] + bgra[i + 2]) / 3;
            if (v < min) min = v;
            if (v > max) max = v;
        }
        return max - min < 8;
    }

    public static bool TaskbarIsLight()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("SystemUsesLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// The folder's tray icon: its own (a symbol or a file the user chose) or, when it has none, made from the
    /// icons inside. Caller owns the HICON.
    /// </summary>
    public static IntPtr FolderIcon(Folder folder, IReadOnlyList<ImageSource?> minis, int size, bool lightTaskbar)
    {
        var cfg = App.Config;
        var own = FolderIcons.RenderOwn(folder.Icon, size, lightTaskbar, SymbolTile(cfg), cfg.FolderIconPadding,
                                     Themes.IsColor(folder.SymbolColor) ? Themes.Parse(folder.SymbolColor) : null);
        IntPtr icon = own != null ? CreateHIcon(own) : IntPtr.Zero;
        return icon != IntPtr.Zero ? icon : RenderFolderIcon(minis, size, lightTaskbar, cfg);
    }

    internal static Color? SymbolTile(AppConfig cfg) => cfg.FolderIconStyle == "color" ? FolderTile(cfg) : null;

    /// <summary>Transparency applies to the background alone. Fully transparent is identical to None.</summary>
    private static Color? FolderTile(AppConfig cfg)
    {
        if (cfg.FolderIconStyle == "plain" || cfg.FolderIconTransparency >= 100) return null;
        var color = cfg.FolderIconStyle == "color" && Themes.IsColor(cfg.FolderIconColor)
            ? Themes.Parse(cfg.FolderIconColor) : Color.FromRgb(0x39, 0x5B, 0xA8);
        color.A = (byte)Math.Round(255 * (100 - cfg.FolderIconTransparency) / 100.0);
        return color;
    }

    /// <summary>
    /// Tray-sized folder icon. Padding changes the size of the pictures without changing the tile.
    /// A single icon is always inset to distinguish the folder from the app. Caller owns the HICON.
    /// </summary>
    public static IntPtr RenderFolderIcon(IReadOnlyList<ImageSource?> minis, int size, bool lightTaskbar, AppConfig cfg)
    {
        var pics = minis.OfType<ImageSource>().Take(4).ToList();
        var tile = FolderTile(cfg);

        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
        {
            if (tile is { } background)
            {
                double radius = size * 0.22;
                // Fade the rim and fill together, so the edge is never more opaque than the tile.
                dc.PushOpacity(background.A / 255.0);
                background.A = 255;
                dc.DrawRoundedRectangle(new SolidColorBrush(background), null, new Rect(0, 0, size, size), radius, radius);
                if (cfg.FolderIconStyle == "tile")
                {
                    var rim = lightTaskbar ? Color.FromArgb(24, 0, 0, 0) : Color.FromArgb(35, 255, 255, 255);
                    dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(rim), 1),
                                            new Rect(0.5, 0.5, size - 1, size - 1), radius - 0.5, radius - 0.5);
                }
                dc.Pop();
            }

            if (pics.Count == 0)
            {
                var dot = new SolidColorBrush(Themes.TrayInk(tile, lightTaskbar));
                double r = Math.Max(1, size * 0.06);
                for (int i = -1; i <= 1; i++) dc.DrawEllipse(dot, null, new Point(size * (0.5 + i * 0.2), size / 2.0), r, r);
            }
            else if (pics.Count == 1)
            {
                int side = (int)Math.Round(size * (cfg.FolderIconPadding ? 0.66 : 0.75));
                int inset = (size - side) / 2;
                TrayMiniature.Draw(dc, pics[0], inset, inset, side);
            }
            else
            {
                // Keep the gap on whole pixels. A centred pair has room for slightly larger pictures.
                int gap = Math.Max(1, (int)Math.Round(size * 0.06));
                if ((size - gap) % 2 != 0) gap++;
                int half = (size - gap) / 2;
                int cell = cfg.FolderIconPadding
                    ? Math.Min(half - 1, (int)Math.Round(size * (pics.Count == 2 ? 0.42 : 0.39)))
                    : half;
                int inset = half - cell, mid = (size - cell) / 2;
                for (int i = 0; i < pics.Count; i++)
                {
                    int x = pics.Count == 3 && i == 2 ? mid : inset + (i % 2) * (cell + gap);
                    int y = pics.Count == 2 ? mid : inset + (i / 2) * (cell + gap);
                    TrayMiniature.Draw(dc, pics[i], x, y, cell);
                }
            }
        }
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return CreateHIcon(rtb);
    }

    public static IntPtr CreateHIcon(BitmapSource bmp)
    {
        var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);

        IntPtr screen = Native.GetDC(IntPtr.Zero);
        var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr color = Native.CreateDIBSection(screen, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        Native.ReleaseDC(IntPtr.Zero, screen);
        if (color == IntPtr.Zero) return IntPtr.Zero;
        Marshal.Copy(px, 0, bits, px.Length);

        int maskStride = ((w + 15) / 16) * 2;
        var maskBits = new byte[maskStride * h];
        // With an entirely transparent frame Windows falls back to the AND mask. A zero mask
        // would show a black square while a blinking tray picture is off.
        int alpha = 3;
        while (alpha < px.Length && px[alpha] == 0) alpha += 4;
        if (alpha >= px.Length) Array.Fill(maskBits, (byte)0xFF);
        var pin = GCHandle.Alloc(maskBits, GCHandleType.Pinned);
        IntPtr mask = Native.CreateBitmap(w, h, 1, 1, pin.AddrOfPinnedObject());
        pin.Free();

        var info = new Native.ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask };
        IntPtr icon = Native.CreateIconIndirect(ref info);
        Native.DeleteObject(color);
        Native.DeleteObject(mask);
        return icon;
    }
}
