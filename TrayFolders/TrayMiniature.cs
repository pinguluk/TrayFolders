using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrayFolders;

/// <summary>Fit the visible part of a tray picture into one cell without changing the app's original image.</summary>
internal static class TrayMiniature
{
    public static void Draw(DrawingContext dc, ImageSource image, int x, int y, int side)
    {
        if (image is not BitmapSource bitmap)
        {
            dc.DrawImage(image, new Rect(x, y, side, side));
            return;
        }

        // Bound the pixel buffer and row on the stack even for unusually large tray pictures.
        int longest = Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
        if (longest > 256)
            bitmap = new TransformedBitmap(bitmap, new ScaleTransform(256.0 / longest, 256.0 / longest));

        // Work in premultiplied colour so transparent pixels cannot add a dark or white fringe.
        BitmapSource src = bitmap.Format == PixelFormats.Pbgra32 ? bitmap
            : new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
        int width = src.PixelWidth, height = src.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        src.CopyPixels(pixels, width * 4, 0);
        int left = width, top = height, right = -1, bottom = -1;
        for (int row = 0; row < height; row++)
        for (int col = 0; col < width; col++)
        {
            if (pixels[(row * width + col) * 4 + 3] == 0) continue;
            left = Math.Min(left, col);
            right = Math.Max(right, col);
            top = Math.Min(top, row);
            bottom = Math.Max(bottom, row);
        }
        if (right < left) return;

        int w = right - left + 1, h = bottom - top + 1;
        double scale = (double)side / Math.Max(w, h);
        int dw = Math.Max(1, (int)Math.Round(w * scale)), dh = Math.Max(1, (int)Math.Round(h * scale));
        var mini = Resize(pixels, width, new Int32Rect(left, top, w, h), dw, dh);
        dc.DrawImage(mini, new Rect(x + (side - dw) / 2, y + (side - dh) / 2, dw, dh));
    }

    // One filter for all four premultiplied channels, including alpha. Process rows, then
    // columns, so each pass can keep fine strokes without an extra sharpening pass.
    private static BitmapSource Resize(byte[] pixels, int stride, Int32Rect bounds, int dw, int dh)
    {
        int w = bounds.Width, h = bounds.Height;
        var rows = new Vector4[dw * h];
        Span<Vector4> row = stackalloc Vector4[w];
        for (int y = 0; y < h; y++)
        {
            int p = 4 * (stride * (bounds.Y + y) + bounds.X);
            for (int x = 0; x < w; x++, p += 4)
                row[x] = new Vector4(pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]);
            for (int x = 0; x < dw; x++)
                rows[x * h + y] = Sample(row, x, dw);
        }

        byte[] output = new byte[dw * dh * 4];
        for (int x = 0; x < dw; x++)
        for (int y = 0; y < dh; y++)
        {
            var c = Sample(rows.AsSpan(x * h, h), y, dh);
            int i = 4 * (dw * y + x);
            byte alpha = (byte)Math.Clamp(MathF.Round(c.W), 0, 255);
            output[i] = (byte)Math.Clamp(MathF.Round(c.X), 0, alpha);
            output[i + 1] = (byte)Math.Clamp(MathF.Round(c.Y), 0, alpha);
            output[i + 2] = (byte)Math.Clamp(MathF.Round(c.Z), 0, alpha);
            output[i + 3] = alpha;
        }
        return BitmapSource.Create(dw, dh, 96, 96, PixelFormats.Pbgra32, null, output, dw * 4);
    }

    // Keys cubic filter. Widen it when reducing, with a bias towards sharpness
    // for the six to ten pixels a tray logo normally has.
    private static Vector4 Sample(ReadOnlySpan<Vector4> line, int index, int count)
    {
        if (line.Length == count) return line[index];
        float step = (float)line.Length / count;
        float center = (index + 0.5f) * step - 0.5f;
        float radius = Math.Max(1, 0.76f * step);
        int first = Math.Max(0, (int)MathF.Ceiling(center - 2 * radius));
        int last = Math.Min(line.Length - 1, (int)MathF.Floor(center + 2 * radius));
        var sum = Vector4.Zero;
        float total = 0;
        for (int i = first; i <= last; i++)
        {
            float t = Math.Abs(i - center) / radius;
            float weight = t < 1 ? 1 + t * t * (1.25f * t - 2.25f) : -0.75f * (t - 1) * (t - 2) * (t - 2);
            sum += weight * line[i];
            total += weight;
        }
        return sum / total;
    }
}
