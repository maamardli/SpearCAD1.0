using System.IO;
using SkiaSharp;
using SpearCAD.App.Rendering;
using SpearCAD.Core.Document;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Export;

/// <summary>
/// Computed PDF sheet geometry and camera transform in PostScript points (1 mm = 72 / 25.4 pt).
/// </summary>
public sealed record PdfSheetLayout(
    float PageWidthPt,
    float PageHeightPt,
    SKRect FrameRectPt,
    SKRect DrawingAreaRectPt,
    SKRect TitleBlockRectPt,
    double PointsPerMeter,
    string ScaleLabel,
    ViewportCamera Camera);

public sealed record PdfFitAssessment(
    bool OverflowsFrame,
    bool OverlapsTitleBlock,
    double DrawnWidthMm,
    double DrawnHeightMm,
    SKRect ProjectedDrawingRectPt);

/// <summary>
/// Exports a <see cref="CadDocument"/> to high-resolution PNG, vector SVG, or scaled architectural PDF
/// with an optional Algerian title block (Cartouche / جدول البيانات) via SkiaSharp.
/// </summary>
public static class CadExportService
{
    public const double PointsPerMillimeter = 72.0 / 25.4;

    public static void ExportToPng(CadDocument document, string filePath, ExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(options);

        int targetWidth = Math.Clamp(options.ImageWidthPx, 800, 6000);
        EnsureParentDirectory(filePath);

        using var renderer = new CadCanvasRenderer();
        PreMeasureTextEntities(document, renderer);
        (int width, int height, ViewportCamera camera) = ComputeExportLayout(document, targetWidth);
        float strokeScale = Math.Clamp(width / 1200f, 1.0f, 4.0f);

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
                            ?? throw new InvalidOperationException("Failed to allocate PNG export surface.");
        renderer.RenderForExport(
            surface.Canvas,
            width,
            height,
            document,
            camera,
            options.WhiteBackground,
            options.IncludeGrid,
            strokeScale: strokeScale);

        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100)
                            ?? throw new InvalidOperationException("Failed to encode PNG image.");
        using FileStream stream = File.Create(filePath);
        data.SaveTo(stream);
    }

    public static void ExportToSvg(CadDocument document, string filePath, ExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(options);

        EnsureParentDirectory(filePath);

        using var renderer = new CadCanvasRenderer();
        PreMeasureTextEntities(document, renderer);
        (int width, int height, ViewportCamera camera) = ComputeExportLayout(document, targetWidthPx: 1200);
        using FileStream stream = File.Create(filePath);
        using SKCanvas svgCanvas = SKSvgCanvas.Create(SKRect.Create(0, 0, width, height), stream)
                                   ?? throw new InvalidOperationException("Failed to create SVG export canvas.");
        renderer.RenderForExport(
            svgCanvas,
            width,
            height,
            document,
            camera,
            options.WhiteBackground,
            options.IncludeGrid);
    }

    /// <summary>
    /// Computes exact metric-to-PDF-point page dimensions, border frame, Cartouche rect,
    /// and camera transform so a 4.00 m wall prints as 40 mm at 1:100 or 80 mm at 1:50.
    /// </summary>
    public static PdfSheetLayout ComputePdfLayout(BoundingBox2D extents, PdfExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (extents.IsEmpty)
        {
            extents = new BoundingBox2D(-1.0, -1.0, 9.0, 9.0);
        }

        double widthMm = options.PaperSize == PdfPaperSize.A3 ? 420.0 : 297.0;
        double heightMm = options.PaperSize == PdfPaperSize.A3 ? 297.0 : 210.0;
        if (options.Orientation == PdfOrientation.Portrait)
        {
            (widthMm, heightMm) = (heightMm, widthMm);
        }

        float pageW = (float)(widthMm * PointsPerMillimeter);
        float pageH = (float)(heightMm * PointsPerMillimeter);
        float marginPt = (float)(10.0 * PointsPerMillimeter);

        var frameRect = SKRect.Create(marginPt, marginPt, pageW - 2f * marginPt, pageH - 2f * marginPt);

        SKRect titleBlockRect = SKRect.Empty;
        SKRect drawingAreaRect = frameRect;

        if (options.IncludeFrameAndTitleBlock)
        {
            float tbWidthPt = (float)(Math.Min(115.0, widthMm - 20.0) * PointsPerMillimeter);
            float tbHeightPt = (float)(36.0 * PointsPerMillimeter);
            titleBlockRect = SKRect.Create(
                frameRect.Right - tbWidthPt,
                frameRect.Bottom - tbHeightPt,
                tbWidthPt,
                tbHeightPt);

            if (options.ScaleMode == PdfScaleMode.FitToPage)
            {
                float reserveH = tbHeightPt + (float)(4.0 * PointsPerMillimeter);
                drawingAreaRect = SKRect.Create(
                    frameRect.Left,
                    frameRect.Top,
                    frameRect.Width,
                    Math.Max(40f, frameRect.Height - reserveH));
            }
        }

        PdfTitleBlockLabels labels = options.Labels ?? new PdfTitleBlockLabels();
        double pointsPerMeter;
        string scaleLabel;

        switch (options.ScaleMode)
        {
            case PdfScaleMode.Scale1To50:
                pointsPerMeter = (1000.0 / 50.0) * PointsPerMillimeter;
                scaleLabel = "1:50";
                break;

            case PdfScaleMode.Scale1To100:
                pointsPerMeter = (1000.0 / 100.0) * PointsPerMillimeter;
                scaleLabel = "1:100";
                break;

            case PdfScaleMode.Scale1To200:
                pointsPerMeter = (1000.0 / 200.0) * PointsPerMillimeter;
                scaleLabel = "1:200";
                break;

            default:
                float padPt = (float)(6.0 * PointsPerMillimeter);
                double usableW = Math.Max(40.0, drawingAreaRect.Width - 2.0 * padPt);
                double usableH = Math.Max(40.0, drawingAreaRect.Height - 2.0 * padPt);
                double worldW = Math.Max(0.5, extents.Width);
                double worldH = Math.Max(0.5, extents.Height);
                pointsPerMeter = Math.Min(usableW / worldW, usableH / worldH);
                scaleLabel = labels.FitScale;
                break;
        }

        float centerYOffset = options.IncludeFrameAndTitleBlock && options.ScaleMode != PdfScaleMode.FitToPage
            ? -titleBlockRect.Height * 0.25f
            : 0f;

        var camera = new ViewportCamera();
        camera.SetView(
            extents.Center,
            new Point2D(drawingAreaRect.MidX, drawingAreaRect.MidY + centerYOffset),
            pointsPerMeter);

        return new PdfSheetLayout(
            pageW,
            pageH,
            frameRect,
            drawingAreaRect,
            titleBlockRect,
            pointsPerMeter,
            scaleLabel,
            camera);
    }

    /// <summary>
    /// Evaluates whether the drawing extents fit cleanly inside the sheet frame and clear the title block (Cartouche).
    /// </summary>
    public static PdfFitAssessment EvaluatePdfFit(BoundingBox2D extents, PdfSheetLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        if (extents.IsEmpty)
        {
            extents = new BoundingBox2D(-1.0, -1.0, 9.0, 9.0);
        }

        Point2D pMin = layout.Camera.WorldToScreen.Transform(new Point2D(extents.MinX, extents.MinY));
        Point2D pMax = layout.Camera.WorldToScreen.Transform(new Point2D(extents.MaxX, extents.MaxY));

        float left = (float)Math.Min(pMin.X, pMax.X);
        float right = (float)Math.Max(pMin.X, pMax.X);
        float top = (float)Math.Min(pMin.Y, pMax.Y);
        float bottom = (float)Math.Max(pMin.Y, pMax.Y);
        var projected = new SKRect(left, top, right, bottom);

        double drawnWidthMm = (extents.Width * layout.PointsPerMeter) / PointsPerMillimeter;
        double drawnHeightMm = (extents.Height * layout.PointsPerMeter) / PointsPerMillimeter;

        bool overflows = projected.Left < layout.FrameRectPt.Left - 0.5f ||
                         projected.Right > layout.FrameRectPt.Right + 0.5f ||
                         projected.Top < layout.FrameRectPt.Top - 0.5f ||
                         projected.Bottom > layout.FrameRectPt.Bottom + 0.5f;

        bool overlapsTb = !layout.TitleBlockRectPt.IsEmpty && projected.IntersectsWith(layout.TitleBlockRectPt);

        return new PdfFitAssessment(overflows, overlapsTb, drawnWidthMm, drawnHeightMm, projected);
    }

    public static void ExportToPdf(CadDocument document, string filePath, PdfExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(options);

        EnsureParentDirectory(filePath);

        using var renderer = new CadCanvasRenderer();
        PreMeasureTextEntities(document, renderer);
        PdfSheetLayout layout = ComputePdfLayout(document.GetExtents(), options);
        using FileStream stream = File.Create(filePath);
        using SKDocument pdfDoc = SKDocument.CreatePdf(stream)
                                  ?? throw new InvalidOperationException("Failed to create PDF document.");
        using SKCanvas canvas = pdfDoc.BeginPage(layout.PageWidthPt, layout.PageHeightPt);

        canvas.Clear(SKColors.White);

        canvas.Save();
        canvas.ClipRect(layout.FrameRectPt);
        renderer.RenderForExport(
            canvas,
            layout.PageWidthPt,
            layout.PageHeightPt,
            document,
            layout.Camera,
            whiteBackground: true,
            includeGrid: options.IncludeGrid,
            strokeScale: 0.55f,
            clearBackground: false);
        canvas.Restore();

        if (options.IncludeFrameAndTitleBlock)
        {
            DrawFrameAndTitleBlock(canvas, layout, options, renderer.TextShaper);
        }

        pdfDoc.EndPage();
        pdfDoc.Close();
    }

    private static void DrawFrameAndTitleBlock(
        SKCanvas canvas,
        PdfSheetLayout layout,
        PdfExportOptions options,
        TextShapingService textShaper)
    {
        using var borderPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            Color = new SKColor(0x11, 0x18, 0x27),
            StrokeWidth = 1.2f
        };

        using var dividerPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            Color = new SKColor(0x33, 0x41, 0x55),
            StrokeWidth = 0.7f
        };

        using var fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = SKColors.White
        };

        using var labelPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0x47, 0x55, 0x69)
        };

        using var valuePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0x0F, 0x17, 0x2A)
        };

        // Outer architectural border frame
        canvas.DrawRect(layout.FrameRectPt, borderPaint);

        SKRect tb = layout.TitleBlockRectPt;
        if (tb.IsEmpty)
        {
            return;
        }

        canvas.DrawRect(tb, fillPaint);
        canvas.DrawRect(tb, borderPaint);

        float rowH = tb.Height / 3f;
        float row1Bottom = tb.Top + rowH;
        float row2Bottom = tb.Top + rowH * 2f;

        canvas.DrawLine(tb.Left, row1Bottom, tb.Right, row1Bottom, dividerPaint);
        canvas.DrawLine(tb.Left, row2Bottom, tb.Right, row2Bottom, dividerPaint);

        // Row 2 split: School (62%) | Class (38%)
        float row2SplitX = tb.Left + tb.Width * 0.62f;
        canvas.DrawLine(row2SplitX, row1Bottom, row2SplitX, row2Bottom, dividerPaint);

        // Row 3 split: Student (50%) | Scale (22%) | Date (28%)
        float row3Split1X = tb.Left + tb.Width * 0.50f;
        float row3Split2X = tb.Left + tb.Width * 0.72f;
        canvas.DrawLine(row3Split1X, row2Bottom, row3Split1X, tb.Bottom, dividerPaint);
        canvas.DrawLine(row3Split2X, row2Bottom, row3Split2X, tb.Bottom, dividerPaint);

        using var titleFont = new SKFont(textShaper.Typeface, 10.5f) { Subpixel = true };
        using var captionFont = new SKFont(textShaper.Typeface, 6.5f) { Subpixel = true };
        using var valueFont = new SKFont(textShaper.Typeface, 8.2f) { Subpixel = true };

        PdfTitleBlockLabels labels = options.Labels ?? new PdfTitleBlockLabels();
        string dateValue = string.IsNullOrWhiteSpace(options.DateText)
            ? DateTime.Today.ToString("yyyy-MM-dd")
            : options.DateText.Trim();

        // Row 1: Drawing Title centered and clipped with auto-fit sizing
        string title = string.IsNullOrWhiteSpace(options.DrawingTitle) ? "SpearCAD" : options.DrawingTitle.Trim();
        var row1Rect = new SKRect(tb.Left, tb.Top, tb.Right, row1Bottom);
        canvas.Save();
        canvas.ClipRect(row1Rect);
        float maxTitleW = Math.Max(20f, tb.Width - 10f);
        float titleW = FitFontToWidth(textShaper, title, titleFont, maxTitleW, minSize: 6.0f);
        float titleX = tb.MidX - titleW * 0.5f;
        float titleY = tb.Top + rowH * 0.65f;
        textShaper.DrawShapedText(canvas, title, titleX, titleY, titleFont, valuePaint);
        canvas.Restore();

        // Row 2: School & Class
        DrawCartoucheCell(canvas, textShaper, new SKRect(tb.Left, row1Bottom, row2SplitX, row2Bottom), labels.School, options.SchoolName, captionFont, valueFont, labelPaint, valuePaint, options.IsRtl);
        DrawCartoucheCell(canvas, textShaper, new SKRect(row2SplitX, row1Bottom, tb.Right, row2Bottom), labels.Class, options.ClassName, captionFont, valueFont, labelPaint, valuePaint, options.IsRtl);

        // Row 3: Student, Scale, Date
        DrawCartoucheCell(canvas, textShaper, new SKRect(tb.Left, row2Bottom, row3Split1X, tb.Bottom), labels.Student, options.StudentName, captionFont, valueFont, labelPaint, valuePaint, options.IsRtl);
        DrawCartoucheCell(canvas, textShaper, new SKRect(row3Split1X, row2Bottom, row3Split2X, tb.Bottom), labels.Scale, layout.ScaleLabel, captionFont, valueFont, labelPaint, valuePaint, options.IsRtl);
        DrawCartoucheCell(canvas, textShaper, new SKRect(row3Split2X, row2Bottom, tb.Right, tb.Bottom), labels.Date, dateValue, captionFont, valueFont, labelPaint, valuePaint, options.IsRtl);
    }

    private static void DrawCartoucheCell(
        SKCanvas canvas,
        TextShapingService textShaper,
        SKRect cell,
        string label,
        string value,
        SKFont labelFont,
        SKFont valueFont,
        SKPaint labelPaint,
        SKPaint valuePaint,
        bool isRtl)
    {
        canvas.Save();
        canvas.ClipRect(cell);

        const float padX = 5f;
        float maxW = Math.Max(10f, cell.Width - 2f * padX);

        float origLabelSize = labelFont.Size;
        float labelW = FitFontToWidth(textShaper, label, labelFont, maxW, minSize: 5.0f);
        float labelX = isRtl ? cell.Right - padX - labelW : cell.Left + padX;
        textShaper.DrawShapedText(canvas, label, labelX, cell.Top + 10f, labelFont, labelPaint);
        labelFont.Size = origLabelSize;

        if (!string.IsNullOrWhiteSpace(value))
        {
            string trimmedValue = value.Trim();
            float origValueSize = valueFont.Size;
            float valueW = FitFontToWidth(textShaper, trimmedValue, valueFont, maxW, minSize: 5.5f);
            float valueX = isRtl ? cell.Right - padX - valueW : cell.Left + padX;
            textShaper.DrawShapedText(canvas, trimmedValue, valueX, cell.Bottom - 7f, valueFont, valuePaint);
            valueFont.Size = origValueSize;
        }

        canvas.Restore();
    }

    private static float FitFontToWidth(
        TextShapingService textShaper,
        string text,
        SKFont font,
        float maxWidth,
        float minSize)
    {
        float width = textShaper.MeasurePixelWidth(text, font);
        if (width <= maxWidth || width <= 0.1f)
        {
            return width;
        }

        float scaled = Math.Max(minSize, font.Size * (maxWidth / width));
        font.Size = scaled;
        return textShaper.MeasurePixelWidth(text, font);
    }

    private static (int Width, int Height, ViewportCamera Camera) ComputeExportLayout(
        CadDocument document,
        int targetWidthPx)
    {
        BoundingBox2D extents = document.GetExtents();
        if (extents.IsEmpty)
        {
            extents = new BoundingBox2D(-1.0, -1.0, 7.0, 9.0);
        }

        double worldW = Math.Max(0.5, extents.Width);
        double worldH = Math.Max(0.5, extents.Height);
        double aspect = worldH / worldW;

        int height = Math.Clamp(
            (int)Math.Round(targetWidthPx * aspect),
            (int)(targetWidthPx * 0.55),
            (int)(targetWidthPx * 1.50));

        var camera = new ViewportCamera();
        double padding = Math.Max(56.0, targetWidthPx * 0.045);
        camera.ZoomToExtents(extents, targetWidthPx, height, padding);
        return (targetWidthPx, height, camera);
    }

    private static void PreMeasureTextEntities(CadDocument document, CadCanvasRenderer renderer)
    {
        foreach (SpearCAD.Core.Entities.CadEntity entity in document.Entities)
        {
            if (entity is SpearCAD.Core.Entities.TextEntity text &&
                text.MeasuredWidthWorld is null &&
                !string.IsNullOrWhiteSpace(text.Content))
            {
                text.MeasuredWidthWorld = renderer.MeasureWorldWidth(text.Content, text.TextHeight);
            }
        }
    }

    private static void EnsureParentDirectory(string filePath)
    {
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
