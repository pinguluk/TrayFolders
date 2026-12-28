using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayFolders;

internal partial class ManagerWindow
{
    private void BackgroundOption_Click(object sender, RoutedEventArgs e)
    {
        if (_syncing || _loading) return;
        var cfg = App.Config;
        cfg.CheckUpdates = AutoUpdateBox.IsChecked == true;
        cfg.AutoGroupNew = AutoGroupNewBox.IsChecked == true;
        if (!cfg.AutoGroupNew) cfg.AutoGroupSeen = null;
        cfg.Save();
        App.Instance.BackgroundOptionsChanged();
        ShowProblems();
        if (sender == AutoGroupNewBox && !cfg.Folders.Any(f => f.HasTrayIcon)) Say(NoFolderIconNote());
    }

    private void Exclude_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: IconRow row } box) return;
        var cfg = App.Config;
        foreach (var entry in _entries.Where(e => Same(e.ExePath, row.Entry.ExePath) && Same(e.Title, row.Title)).Append(row.Entry))
            AutoGrouping.SetExcluded(cfg, entry, box.IsChecked == true);
        cfg.Save();
        Reload();
    }

    private void ShowSymbolColour(Folder folder)
    {
        bool custom = Themes.IsColor(folder.SymbolColor);
        SymbolReset.IsEnabled = custom;
        SymbolSample.Background = Frozen(custom ? Themes.Parse(folder.SymbolColor)
            : Themes.TrayInk(Gfx.SymbolTile(App.Config), Gfx.TaskbarIsLight()));
    }

    private void SetSymbolColour(Folder folder, string hex)
    {
        if (!App.Config.Folders.Contains(folder)) return;
        folder.SymbolColor = hex;
        ShowSymbolColour(folder);
        if (FolderIcons.BuiltIn(folder.Icon) == null) App.Config.Save();
        else SaveFolderAppearance();
    }

    private void SymbolColour_Click(object sender, RoutedEventArgs e)
    {
        if (_iconFolder is not { } folder || IconPopup.PlacementTarget == null) return;
        // The card is redrawn as the user picks a colour. Keep the picker on the same spot.
        var position = IconPopup.PlacementTarget.TranslatePoint(new Point(), FoldersPage);
        IconPopup.IsOpen = false;
        ColorPopup.HorizontalOffset = position.X;
        ColorPopup.VerticalOffset = position.Y - FoldersPage.ActualHeight;
        OpenPicker(FoldersPage, Ui.Text("Symbol colour…"), ((SolidColorBrush)SymbolSample.Background).Color,
                   c => SetSymbolColour(folder, Themes.Hex(c)));
    }

    private void SymbolReset_Click(object sender, RoutedEventArgs e)
    {
        if (_iconFolder is { } folder) SetSymbolColour(folder, "");
    }

    private bool _opacityPending;

    private void IconOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _syncing || App.Config.IconBackground == "none") return;
        int opacity = (int)Math.Round(e.NewValue);
        if (opacity == App.Config.IconBackgroundOpacity) return;
        App.Config.IconBackgroundOpacity = opacity;
        _opacityPending = true;
        Themes.Apply(App.Config);
        if (PreviewInView) ShowPreview(fade: false);
        if (!IconOpacitySlider.IsMouseCaptureWithin) SaveIconOpacity();
    }

    private void IconOpacity_CaptureChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IconOpacitySlider.IsMouseCaptureWithin) SaveIconOpacity();
    }

    private void SaveIconOpacity()
    {
        if (!_opacityPending) return;
        _opacityPending = false;
        App.Config.Save();
        _syncing = true;
        try { ShowThemes(); }
        finally { _syncing = false; }
        ShowProblems();
    }

    private int DisplayScale => (int)Math.Round(VisualTreeHelper.GetDpi(this).DpiScaleX * 100);

    private void ShowDetails() => DetailsText.Text = AppInfo.Details(DisplayScale);

    private void OpenReport(bool feedback) =>
        AppInfo.Open(AppInfo.ReportUrl(feedback, DetailsBox.IsChecked == true, DisplayScale));

    private void ShowLanguage()
    {
        Ui.Apply(App.Config.Language);
        LanguageBox.ItemsSource ??= Ui.Languages;
        LanguageBox.SelectedValue = App.Config.Language;
        foreach (var b in IconSizeSeg.Children.OfType<RadioButton>())
            b.ToolTip = $"{Ui.Text("Icon size")} · {b.Tag} × {b.Tag}";
        foreach (var b in ColumnsSeg.Children.OfType<RadioButton>())
            b.ToolTip = b.Tag as string == "0" ? Ui.Text("Automatic · up to 6 icons per row")
                                               : $"{Ui.Text("Icons per row")} · {b.Tag}";
        foreach (var b in HoverSeg.Children.OfType<RadioButton>())
            b.ToolTip = $"{Ui.Text("After resting for")} · {b.Tag} ms";
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _syncing || LanguageBox.SelectedValue is not string code || App.Config.Language == code) return;
        App.Config.Language = code;
        App.Config.Save();
        SyncOptions();
        ShowSelection();
        ShowOnline();
        ShowCategories();
        if (_updateFound) UpdateButton.Content = Ui.Text("Open the download page");
        PreviewNote.Text = Ui.Text(PreviewHint);
        _cardsForce = true;
        _rowsSignature = "";
        Reload();
    }
}
