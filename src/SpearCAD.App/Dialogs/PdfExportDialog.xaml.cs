using SkiaSharp;
using SpearCAD.App.Export;
using SpearCAD.App.Localization;
using SpearCAD.App.Services;
using SpearCAD.App.Themes;
using SpearCAD.Core.Geometry;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SpearCAD.App.Dialogs;

public partial class PdfExportDialog : Window
{
    private readonly BoundingBox2D _documentExtents;
    private readonly bool _isReady;

    public LocalizationService Loc { get; }
    public PdfExportOptions? ResultOptions { get; private set; }

    public PdfExportDialog(
        LocalizationService localization,
        string defaultDrawingTitle,
        BoundingBox2D? documentExtents = null,
        UserAppSettings? settings = null)
    {
        Loc = localization;
        _documentExtents = documentExtents ?? new BoundingBox2D(-1.0, -1.0, 9.0, 9.0);
        InitializeComponent();
        DataContext = this;
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);

        DrawingTitleBox.Text = string.IsNullOrWhiteSpace(defaultDrawingTitle)
            ? Loc["Pdf_DefaultDrawingTitle"]
            : defaultDrawingTitle;
        SchoolBox.Text = settings?.PdfSchoolName ?? string.Empty;
        StudentBox.Text = settings?.PdfStudentName ?? string.Empty;
        ClassBox.Text = !string.IsNullOrWhiteSpace(settings?.PdfClassName)
            ? settings.PdfClassName
            : Loc["Pdf_DefaultClass"];
        DateBox.Text = DateTime.Today.ToString("yyyy-MM-dd");

        _isReady = true;
        Loaded += (_, _) => UpdateSheetPreview();
        SheetPreviewCanvas.SizeChanged += (_, _) => UpdateSheetPreview();
    }

    private void OnPreviewParameterChanged(object sender, RoutedEventArgs e)
    {
        if (_isReady)
        {
            UpdateSheetPreview();
        }
    }

    private void UpdateSheetPreview()
    {
        if (!_isReady || SheetPreviewCanvas is null || FitStatusBorder is null || FitStatusText is null)
        {
            return;
        }

        double canvasW = SheetPreviewCanvas.ActualWidth > 10 ? SheetPreviewCanvas.ActualWidth : 490;
        double canvasH = SheetPreviewCanvas.ActualHeight > 10 ? SheetPreviewCanvas.ActualHeight : 138;

        PdfExportOptions previewOptions = BuildOptionsFromControls();
        PdfSheetLayout layout = CadExportService.ComputePdfLayout(_documentExtents, previewOptions);
        PdfFitAssessment fit = CadExportService.EvaluatePdfFit(_documentExtents, layout);

        SheetPreviewCanvas.Children.Clear();

        double scale = Math.Min((canvasW - 24.0) / layout.PageWidthPt, (canvasH - 16.0) / layout.PageHeightPt);
        double sheetW = layout.PageWidthPt * scale;
        double sheetH = layout.PageHeightPt * scale;
        double offsetX = (canvasW - sheetW) * 0.5;
        double offsetY = (canvasH - sheetH) * 0.5;

        // White paper sheet
        var sheetRect = new Rectangle
        {
            Width = sheetW,
            Height = sheetH,
            Fill = Brushes.White,
            Stroke = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
            StrokeThickness = 1
        };
        Canvas.SetLeft(sheetRect, offsetX);
        Canvas.SetTop(sheetRect, offsetY);
        SheetPreviewCanvas.Children.Add(sheetRect);

        // Outer architectural border frame
        AddPreviewRect(layout.FrameRectPt, offsetX, offsetY, scale,
            Brushes.Transparent,
            new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B)),
            1.1);

        // Projected drawing footprint
        Color drawStroke = fit.OverflowsFrame
            ? Color.FromRgb(0xDC, 0x26, 0x26)
            : fit.OverlapsTitleBlock
                ? Color.FromRgb(0xD9, 0x77, 0x06)
                : Color.FromRgb(0x02, 0x84, 0xC7);
        Color drawFill = Color.FromArgb(0x38, drawStroke.R, drawStroke.G, drawStroke.B);
        AddPreviewRect(fit.ProjectedDrawingRectPt, offsetX, offsetY, scale,
            new SolidColorBrush(drawFill),
            new SolidColorBrush(drawStroke),
            1.4,
            dashed: true);

        // Cartouche (title block)
        if (!layout.TitleBlockRectPt.IsEmpty)
        {
            AddPreviewRect(layout.TitleBlockRectPt, offsetX, offsetY, scale,
                new SolidColorBrush(Color.FromArgb(0xEB, 0xF1, 0xF5, 0xF9)),
                new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                1.0);
        }

        // Fit status banner
        if (fit.OverflowsFrame)
        {
            ApplyFitStatus("Pdf_FitStatusOverflow", fit,
                Color.FromRgb(0x3B, 0x19, 0x20),
                Color.FromRgb(0xEF, 0x44, 0x44),
                Color.FromRgb(0xFC, 0xA5, 0xA5));
        }
        else if (fit.OverlapsTitleBlock)
        {
            ApplyFitStatus("Pdf_FitStatusCartoucheOverlap", fit,
                Color.FromRgb(0x3B, 0x2B, 0x0F),
                Color.FromRgb(0xF5, 0x9E, 0x0B),
                Color.FromRgb(0xFC, 0xD3, 0x4D));
        }
        else
        {
            ApplyFitStatus("Pdf_FitStatusOk", fit,
                Color.FromRgb(0x10, 0x2A, 0x1F),
                Color.FromRgb(0x22, 0xC5, 0x5E),
                Color.FromRgb(0x86, 0xEF, 0xAC));
        }
    }

    private void ApplyFitStatus(string key, PdfFitAssessment fit, Color bg, Color border, Color fg)
    {
        FitStatusBorder.Background = new SolidColorBrush(bg);
        FitStatusBorder.BorderBrush = new SolidColorBrush(border);
        FitStatusText.Foreground = new SolidColorBrush(fg);
        FitStatusText.Text = Loc.Format(key, fit.DrawnWidthMm, fit.DrawnHeightMm);
    }

    private void AddPreviewRect(
        SKRect rectPt,
        double offsetX,
        double offsetY,
        double scale,
        Brush fill,
        Brush stroke,
        double thickness,
        bool dashed = false)
    {
        var rect = new Rectangle
        {
            Width = Math.Max(1.0, rectPt.Width * scale),
            Height = Math.Max(1.0, rectPt.Height * scale),
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thickness
        };
        if (dashed)
        {
            rect.StrokeDashArray = [4, 2];
        }

        Canvas.SetLeft(rect, offsetX + rectPt.Left * scale);
        Canvas.SetTop(rect, offsetY + rectPt.Top * scale);
        SheetPreviewCanvas.Children.Add(rect);
    }

    private PdfExportOptions BuildOptionsFromControls()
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

        return new PdfExportOptions(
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
            Labels: labels,
            IsRtl: string.Equals(Loc.CurrentLanguage, "ar", StringComparison.OrdinalIgnoreCase));
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        ResultOptions = BuildOptionsFromControls();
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
