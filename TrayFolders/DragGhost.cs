using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrayFolders;

/// <summary>
/// The picture that follows the pointer while something is dragged, the way a dragged tray icon does in Windows:
/// the thing itself stays where it was, faded, and a copy is carried along. The copy is a window of its own, so
/// it is not cut off at the edge of the window the drag started in. It never takes the focus or the mouse:
/// clicks and drops go through it to whatever is underneath.
/// </summary>
internal sealed class DragGhost : Window
{
    private IntPtr _hwnd;
    private readonly int _grabX, _grabY;   // where in the picture the pointer holds it, in screen pixels

    private DragGhost(BitmapSource picture, int grabX, int grabY, double opacity)
    {
        _grabX = grabX;
        _grabY = grabY;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;
        UseLayoutRounding = true;
        Width = picture.Width;
        Height = picture.Height;
        // it is made off-screen and only comes to the pointer with the first Follow()
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        Content = new Image
        {
            Source = picture, Stretch = Stretch.None, Opacity = opacity,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE,
                new IntPtr(ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
        };
    }

    /// <summary>
    /// A copy of <paramref name="what"/> as it looks now, held at <paramref name="grab"/> (measured from its top
    /// left, in its own units). <paramref name="dpi"/> is needed for something that is not in a window.
    /// Null if there is nothing to show.
    /// </summary>
    public static DragGhost? Carry(FrameworkElement what, Point grab, double opacity = 1, DpiScale? dpi = null)
    {
        var scale = dpi ?? VisualTreeHelper.GetDpi(what);
        var picture = Snapshot(what, scale);
        if (picture == null) return null;
        var ghost = new DragGhost(picture, (int)Math.Round(grab.X * scale.DpiScaleX), (int)Math.Round(grab.Y * scale.DpiScaleY), opacity);
        ghost.Show();
        return ghost;
    }

    /// <summary>A picture of an element as it is drawn right now, pixel for pixel.</summary>
    internal static BitmapSource? Snapshot(FrameworkElement what, DpiScale dpi)
    {
        double w = what.ActualWidth, h = what.ActualHeight;
        if (w < 1 || h < 1) return null;
        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(w * dpi.DpiScaleX)), Math.Max(1, (int)Math.Ceiling(h * dpi.DpiScaleY)),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawRectangle(new VisualBrush(what) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
                             null, new Rect(0, 0, w, h));
        bitmap.Render(drawing);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Come to where the pointer is now.</summary>
    public void Follow()
    {
        var p = Native.CursorPos();
        MoveTo(p.X, p.Y);
    }

    /// <summary>Hold the picture so that its grab point is at this place on the screen (in pixels).</summary>
    internal void MoveTo(int x, int y)
    {
        if (_hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x - _grabX, y - _grabY, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }
}
