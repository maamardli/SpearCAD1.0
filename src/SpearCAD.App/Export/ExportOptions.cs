namespace SpearCAD.App.Export;

/// <summary>
/// Options controlling PNG and SVG architectural sheet exports.
/// </summary>
public sealed record ExportOptions(
    bool WhiteBackground = true,
    bool IncludeGrid = false,
    int ImageWidthPx = 2400);

public enum PdfPaperSize
{
    A4,
    A3
}

public enum PdfOrientation
{
    Landscape,
    Portrait
}

public enum PdfScaleMode
{
    FitToPage,
    Scale1To50,
    Scale1To100,
    Scale1To200
}

/// <summary>
/// Localized field captions rendered inside the Algerian architectural title block (Cartouche).
/// </summary>
public sealed record PdfTitleBlockLabels(
    string School = "Lycée",
    string Student = "Student",
    string Class = "Class",
    string Scale = "Scale",
    string Date = "Date",
    string FitScale = "Fit");

/// <summary>
/// Options controlling scaled architectural PDF sheet exports via SkiaSharp's native PDF backend.
/// </summary>
public sealed record PdfExportOptions(
    PdfPaperSize PaperSize = PdfPaperSize.A4,
    PdfOrientation Orientation = PdfOrientation.Landscape,
    PdfScaleMode ScaleMode = PdfScaleMode.Scale1To100,
    bool IncludeGrid = false,
    bool IncludeFrameAndTitleBlock = true,
    string SchoolName = "",
    string StudentName = "",
    string ClassName = "1 ج م ع ت",
    string DrawingTitle = "Logement",
    string DateText = "",
    PdfTitleBlockLabels? Labels = null,
    bool IsRtl = false);
