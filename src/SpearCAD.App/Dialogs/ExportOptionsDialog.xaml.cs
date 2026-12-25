using System.Windows;
using System.Windows.Controls;
using SpearCAD.App.Export;
using SpearCAD.App.Localization;
using SpearCAD.App.Themes;

namespace SpearCAD.App.Dialogs;

public partial class ExportOptionsDialog : Window
{
    public LocalizationService Loc { get; }
    public string DialogTitle { get; }
    public ExportOptions? ResultOptions { get; private set; }

    public ExportOptionsDialog(LocalizationService localization, bool isSvg)
    {
        Loc = localization;
        DialogTitle = Loc[isSvg ? "Dialog_Export_TitleSvg" : "Dialog_Export_TitlePng"];
        InitializeComponent();
        DataContext = this;
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);

        if (isSvg)
        {
            ResolutionPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        int widthPx = 2400;
        if (ResolutionCombo.SelectedItem is ComboBoxItem item &&
            item.Tag is string tag &&
            int.TryParse(tag, out int parsed))
        {
            widthPx = parsed;
        }

        ResultOptions = new ExportOptions(
            WhiteBackground: WhiteBackgroundBox.IsChecked == true,
            IncludeGrid: IncludeGridBox.IsChecked == true,
            ImageWidthPx: widthPx);

        DialogResult = true;
    }
}
