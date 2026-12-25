using System.Windows;
using System.Windows.Controls;
using SpearCAD.App.Export;
using SpearCAD.App.Localization;

namespace SpearCAD.App.Dialogs;

public partial class PdfExportDialog : Window
{
    public LocalizationService Loc { get; }
    public PdfExportOptions? ResultOptions { get; private set; }

    public PdfExportDialog(LocalizationService localization, string defaultDrawingTitle)
    {
        Loc = localization;
        InitializeComponent();
        DataContext = this;

        DrawingTitleBox.Text = string.IsNullOrWhiteSpace(defaultDrawingTitle)
            ? Loc["Pdf_DefaultDrawingTitle"]
            : defaultDrawingTitle;
        ClassBox.Text = Loc["Pdf_DefaultClass"];
        DateBox.Text = DateTime.Today.ToString("yyyy-MM-dd");
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        PdfPaperSize paperSize = GetSelectedEnum(PaperSizeCombo, PdfPaperSize.A4);
        PdfOrientation orientation = GetSelectedEnum(OrientationCombo, PdfOrientation.Landscape);
        PdfScaleMode scaleMode = GetSelectedEnum(ScaleCombo, PdfScaleMode.Scale1To100);

        var labels = new PdfTitleBlockLabels(
            School: Loc["Pdf_Label_School"],
            Student: Loc["Pdf_Label_Student"],
            Class: Loc["Pdf_Label_Class"],
            Scale: Loc["Pdf_Label_Scale"],
            Date: Loc["Pdf_Label_Date"],
            FitScale: Loc["Dialog_Pdf_FitToPage"]);

        ResultOptions = new PdfExportOptions(
            PaperSize: paperSize,
            Orientation: orientation,
            ScaleMode: scaleMode,
            IncludeGrid: IncludeGridBox.IsChecked == true,
            IncludeFrameAndTitleBlock: IncludeTitleBlockBox.IsChecked == true,
            SchoolName: SchoolBox.Text.Trim(),
            StudentName: StudentBox.Text.Trim(),
            ClassName: ClassBox.Text.Trim(),
            DrawingTitle: DrawingTitleBox.Text.Trim(),
            DateText: DateBox.Text.Trim(),
            Labels: labels);

        DialogResult = true;
    }

    private static T GetSelectedEnum<T>(ComboBox combo, T fallback) where T : struct, Enum
    {
        if (combo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse(tag, ignoreCase: true, out T parsed))
        {
            return parsed;
        }

        return fallback;
    }
}
