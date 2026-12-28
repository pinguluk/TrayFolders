using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TrayFolders;

internal partial class ManagerWindow
{
    private int _step;
    private bool _replaying;
    private double _previousScroll;
    private FrameworkElement? _target;
    private const int TourLength = 7;

    private void ReplayTour_Click(object sender, RoutedEventArgs e) => StartTour();

    private void StartTour()
    {
        _replaying = App.Config.SeenIntro;
        _showChanges = false;
        _previousScroll = SettingsScroll.VerticalOffset;
        Tour.Visibility = Visibility.Visible;
        ShowIntro();
        TourStep(0);
    }

    private void TourStep(int index)
    {
        _step = index;
        bool settings = index >= 4;
        if (settings) SettingsTab.IsChecked = true;
        else FoldersTab.IsChecked = true;
        (FrameworkElement? target, string title, string body) = index switch
        {
            0 => ((FrameworkElement?)null, "Too many tray icons?", "Group them into folders! See how it works in a minute. This tour leaves your tray unchanged."),
            1 => (NewFolderButton, "Create a folder", "Choose New folder and type a name. Click its picture to pick a symbol, change its colour or use your own file."),
            2 => (IconList, "Drag icons into a folder", "Drag an icon from this list onto a folder. To move several, select them with Ctrl or Shift and choose Add selected icons."),
            3 => (AutoGroupButton, "Sort by category", "Auto-group previews folders for the icons visible in your tray. Tick Skip beside any icon you want to leave out."),
            4 => (IconOpacitySlider, "Make it yours", "Hover over a folder in the tray to open it. In Settings, adjust the background opacity, icon size and number of icons per row."),
            5 => (AutoGroupNewBox, "Keep new icons organised", "Enable this option to sort new icons as they appear, even behind the ^ arrow. Existing icons stay where they are."),
            _ => (PutBackButton, "Get your icons back", "Windows moves grouped icons behind ^. Use this button to restore them without deleting folders. Replay the tutorial under Help and feedback.")
        };
        _target = target;
        TourTitle.Text = Ui.Text(title);
        TourBody.Text = Ui.Text(body);
        TourCount.Text = $"{index + 1}  /  {TourLength}";
        TourBack.Visibility = index == 0 ? Visibility.Collapsed : Visibility.Visible;
        TourNext.Content = Ui.Text(index == TourLength - 1 ? "Finish" : "Next");
        TourArt.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (index == 0) AnimateGrouping();
        TourNext.Focus();
        Tour.UpdateLayout();
        if (settings) target?.BringIntoView();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PositionTour);
    }

    private void Tour_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Tour.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PositionTour);
    }

    private void PositionTour()
    {
        if (Tour.Visibility != Visibility.Visible || Tour.ActualWidth <= 0) return;
        Rect bounds = new(Tour.RenderSize);
        double w = TourCard.ActualWidth, h = TourCard.ActualHeight;
        double x = (bounds.Width - w) / 2, y = (bounds.Height - h) / 2;
        Geometry shade = new RectangleGeometry(bounds);
        TourRing.Data = null;
        if (_target is { Visibility: Visibility.Visible } target)
        {
            var hole = new Rect(target.TranslatePoint(new Point(), Tour), target.RenderSize);
            hole.Intersect(bounds);
            if (!hole.IsEmpty)
            {
                hole.Inflate(5, 5);
                var ring = new RectangleGeometry(hole, 8, 8);
                TourRing.Data = ring;
                shade = new CombinedGeometry(GeometryCombineMode.Exclude, shade, ring);
                const double gap = 14;
                if (hole.Bottom + gap + h <= bounds.Height - 8) y = hole.Bottom + gap;
                else if (hole.Top >= h + gap + 8) y = hole.Top - h - gap;
                else x = hole.Right + gap + w <= bounds.Width ? hole.Right + gap : hole.Left - gap - w;
                if (y != (bounds.Height - h) / 2) x = hole.Left + (hole.Width - w) / 2;
            }
        }
        TourShade.Data = shade;
        Canvas.SetLeft(TourCard, Math.Clamp(x, 8, Math.Max(8, bounds.Width - w - 8)));
        Canvas.SetTop(TourCard, Math.Clamp(y, 8, Math.Max(8, bounds.Height - h - 8)));
    }

    private void AnimateGrouping()
    {
        // Four sample glyphs, no access to the user's tray or settings.
        if (TourIcons.Children.Count == 1)
        {
            foreach (var (glyph, colour) in new[] { ("\uE8BD", "#7653DA"), ("\uE753", "#008AAD"), ("\uE8D6", "#E0563C"), ("\uE768", "#148461") })
                TourIcons.Children.Add(new Border
                {
                    Width = 27, Height = 27, CornerRadius = new CornerRadius(8),
                    Background = Frozen(Themes.Parse(colour)),
                    Child = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                                            Foreground = Brushes.White, FontSize = 16,
                                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                });
        }
        TourTile.Opacity = Motion ? 0 : 1;
        TourTile.BeginAnimation(OpacityProperty, Motion ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400))
            { BeginTime = TimeSpan.FromMilliseconds(650) } : null);
        for (int i = 0; i < 4; ++i)
        {
            var tile = TourIcons.Children[i + 1];
            double x = 115 + i % 2 * 31, y = 15 + i / 2 * 31;
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, y);
            if (!Motion) { tile.RenderTransform = Transform.Identity; continue; }
            var move = new TranslateTransform(40 + i * 60 - x, 30 - y);
            tile.RenderTransform = move;
            var slide = new DoubleAnimation(0, TimeSpan.FromMilliseconds(680))
            {
                BeginTime = TimeSpan.FromMilliseconds(550 + i * 60),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            move.BeginAnimation(TranslateTransform.XProperty, slide);
            move.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }

    private void TourNext_Click(object sender, RoutedEventArgs e)
    {
        if (_step + 1 == TourLength) EndTour();
        else TourStep(_step + 1);
    }

    private void TourBack_Click(object sender, RoutedEventArgs e) => TourStep(Math.Max(0, _step - 1));
    private void TourSkip_Click(object sender, RoutedEventArgs e) => EndTour();

    private void Tour_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        EndTour();
    }

    private void EndTour()
    {
        Tour.Visibility = Visibility.Collapsed;
        if (_replaying)
        {
            SettingsTab.IsChecked = true;
            SettingsScroll.ScrollToVerticalOffset(_previousScroll);
            ReplayTour.Focus();
            return;
        }
        App.Config.SeenIntro = true;
        App.Config.Save();
        ShowIntro();
        FoldersTab.IsChecked = true;
        NewFolderButton.Focus();
        ShowProblems();
    }
}
