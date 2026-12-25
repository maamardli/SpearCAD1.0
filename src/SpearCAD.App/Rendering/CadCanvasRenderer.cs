using SkiaSharp;
using SkiaSharp.HarfBuzz;
using SpearCAD.App.Tools;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Selection;
using SpearCAD.Core.Snapping;

namespace SpearCAD.App.Rendering;

/// <summary>
/// Hardware-accelerated SkiaSharp 3.x renderer for the SpearCAD 2D drafting viewport.
/// Renders adaptive metric grids, world axes, entities, multi-selection glows,
/// Window/Crossing marquees, blue/red grip points, 6 OSNAP geometric markers, and previews.
/// </summary>
public sealed class CadCanvasRenderer : IDisposable
{
    private static readonly SKColor BackgroundColor = new(0x1A, 0x1D, 0x24);
    private static readonly SKColor MinorGridColor = new(0x2A, 0x30, 0x3C);
    private static readonly SKColor MajorGridColor = new(0x36, 0x3E, 0x4E);
    private static readonly SKColor PrintMinorGridColor = new(0xE2, 0xE8, 0xF0);
    private static readonly SKColor PrintMajorGridColor = new(0xCB, 0xD5, 0xE1);
    private static readonly SKColor XAxisColor = new(0xEF, 0x44, 0x44);
    private static readonly SKColor YAxisColor = new(0x22, 0xC5, 0x5E);
    private static readonly SKColor SelectionGlowColor = new(0x38, 0xBD, 0xF8, 0x55);
    private static readonly SKColor LightSelectionGlowColor = new(0x02, 0x84, 0xC7, 0x6E);

    private static readonly SKColor GripFillBlue = new(0x1D, 0x4E, 0xD8);
    private static readonly SKColor GripBorderBlue = new(0x60, 0xA5, 0xFA);
    private static readonly SKColor GripFillRed = new(0xB9, 0x1C, 0x1C);
    private static readonly SKColor GripBorderRed = new(0xEF, 0x44, 0x44);

    private static readonly SKColor WindowFillColor = new(0x38, 0xBD, 0xF8, 0x2D);
    private static readonly SKColor WindowBorderColor = new(0x38, 0xBD, 0xF8);
    private static readonly SKColor CrossingFillColor = new(0x22, 0xC5, 0x5E, 0x2D);
    private static readonly SKColor CrossingBorderColor = new(0x22, 0xC5, 0x5E);

    private static readonly SKColor SnapMarkerColor = new(0xFA, 0xCC, 0x15);
    private static readonly SKColor LightSnapMarkerColor = new(0xD9, 0x77, 0x06);
    private static readonly SKColor SnapLabelBgColor = new(0x0F, 0x17, 0x2A, 0xDD);
    private static readonly SKColor LightSnapLabelBgColor = new(0xFF, 0xFF, 0xFF, 0xF2);
    private static readonly SKColor LightSnapLabelTextColor = new(0x0F, 0x17, 0x2A);

    private static readonly SKColor PreviewColor = new(0x7D, 0xD3, 0xFC);
    private static readonly SKColor LightPreviewColor = new(0x02, 0x84, 0xC7);
    private static readonly SKColor TrimCutColor = new(0xEF, 0x44, 0x44);
    private static readonly SKColor LightExtendColor = new(0x15, 0x80, 0x3D);
    private static readonly SKColor GuideColor = new(0x94, 0xA3, 0xB8, 0xAA);
    private static readonly SKColor LightGuideColor = new(0x64, 0x74, 0x8B, 0xCC);
    private static readonly SKColor CrosshairColor = new(0x94, 0xA3, 0xB8, 0x66);
    private static readonly SKColor LightCrosshairColor = new(0x47, 0x55, 0x69, 0x99);
    private static readonly SKColor OriginRingColor = new(0xE2, 0xE8, 0xF0);
    private static readonly SKColor LightOriginRingColor = new(0x1E, 0x29, 0x3B);

    private readonly TextShapingService _textShaper;
    private readonly SKFont _labelFont;
    private readonly SKPaint _strokePaint;
    private readonly SKPaint _fillPaint;
    private readonly SKPaint _textPaint;
    private readonly SKPathEffect _dashedEffect;
    private readonly SKPathEffect _centerEffect;
    private readonly SKPathEffect _crossingDashEffect;
    private readonly SKPathEffect _guideDashEffect;
    private readonly SKPathEffect _previewDashEffect;
    private readonly SKPathEffect _textBoxDashEffect;
    private bool _disposed;

    public CadCanvasRenderer()
    {
        _textShaper = new TextShapingService();
        _labelFont = new SKFont(_textShaper.Typeface, 12f) { Subpixel = true };

        _dashedEffect = SKPathEffect.CreateDash([8f, 5f], 0f);
        _centerEffect = SKPathEffect.CreateDash([14f, 4f, 3f, 4f], 0f);
        _crossingDashEffect = SKPathEffect.CreateDash([6f, 4f], 0f);
        _guideDashEffect = SKPathEffect.CreateDash([4f, 4f], 0f);
        _previewDashEffect = SKPathEffect.CreateDash([7f, 4f], 0f);
        _textBoxDashEffect = SKPathEffect.CreateDash([4f, 3f], 0f);

        _strokePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };

        _fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        _textPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0xCB, 0xD5, 0xE1)
        };
    }

    public void Render(
        SKCanvas canvas,
        float viewportWidthDip,
        float viewportHeightDip,
        CadDocument document,
        ViewportCamera camera,
        IReadOnlyList<CadEntity> selectedEntities,
        IDrawingTool? activeTool,
        SnapResult? activeSnap,
        string? snapLabel,
        Point2D? cursorScreen,
        bool isLightCanvas = false)
    {
        canvas.Clear(isLightCanvas ? SKColors.White : BackgroundColor);

        if (viewportWidthDip <= 1f || viewportHeightDip <= 1f)
        {
            return;
        }

        DrawAdaptiveGrid(canvas, viewportWidthDip, viewportHeightDip, camera, whiteBackground: isLightCanvas);
        DrawWorldAxes(canvas, viewportWidthDip, viewportHeightDip, camera, isLightCanvas);

        var selectedSet = selectedEntities.Count > 0
            ? new HashSet<CadEntity>(selectedEntities)
            : null;

        DrawDocumentEntities(canvas, document, camera, selectedSet, whiteBackground: isLightCanvas);

        // Draw Grip Points only when SelectTool is active (no drawing command active).
        if (selectedEntities.Count > 0 && activeTool is SelectTool selectTool)
        {
            DrawGripHandles(canvas, document, selectedEntities, selectTool.ActiveGrip, camera);
        }

        if (activeTool is SelectTool { ActiveMarquee: SelectionMarquee marquee })
        {
            DrawSelectionMarquee(canvas, marquee, camera);
        }

        if (activeTool is not null)
        {
            DrawToolPreview(canvas, activeTool, document, camera, isLightCanvas);
        }

        if (activeSnap is SnapResult snap)
        {
            DrawSnapMarker(canvas, snap, snapLabel, camera, viewportWidthDip, viewportHeightDip, isLightCanvas);
        }

        if (cursorScreen is Point2D cursor)
        {
            DrawCrosshair(canvas, cursor, viewportWidthDip, viewportHeightDip, isLightCanvas);
        }
    }

    internal TextShapingService TextShaper => _textShaper;

    /// <summary>
    /// Renders the document cleanly for PNG/SVG/PDF export without editor overlays,
    /// optionally using a white classroom-handout background and print-contrast ink colors.
    /// </summary>
    public void RenderForExport(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument document,
        ViewportCamera camera,
        bool whiteBackground,
        bool includeGrid,
        float strokeScale = 1.0f,
        bool clearBackground = true)
    {
        if (clearBackground)
        {
            canvas.Clear(whiteBackground ? SKColors.White : BackgroundColor);
        }

        if (width <= 1f || height <= 1f)
        {
            return;
        }

        if (includeGrid)
        {
            DrawAdaptiveGrid(canvas, width, height, camera, whiteBackground);
        }

        DrawDocumentEntities(canvas, document, camera, selectedSet: null, whiteBackground, strokeScale);
    }

    private void DrawAdaptiveGrid(
        SKCanvas canvas,
        float width,
        float height,
        ViewportCamera camera,
        bool whiteBackground = false)
    {
        Matrix2D s2w = camera.ScreenToWorld;
        Point2D topLeftWorld = s2w.Transform(new Point2D(0, 0));
        Point2D bottomRightWorld = s2w.Transform(new Point2D(width, height));

        double minWorldX = Math.Min(topLeftWorld.X, bottomRightWorld.X);
        double maxWorldX = Math.Max(topLeftWorld.X, bottomRightWorld.X);
        double minWorldY = Math.Min(topLeftWorld.Y, bottomRightWorld.Y);
        double maxWorldY = Math.Max(topLeftWorld.Y, bottomRightWorld.Y);

        double majorStep = 1.0;
        while (majorStep * camera.Zoom < 12.0)
        {
            majorStep *= 10.0;
        }

        double minorStep = majorStep * 0.1;
        double minorPixels = minorStep * camera.Zoom;

        SKColor minorBase = whiteBackground ? PrintMinorGridColor : MinorGridColor;
        SKColor majorBase = whiteBackground ? PrintMajorGridColor : MajorGridColor;

        if (minorPixels >= 8.0)
        {
            byte alpha = (byte)Math.Clamp((minorPixels - 8.0) / 16.0 * 180.0 + 40.0, 40.0, 220.0);
            _strokePaint.Color = minorBase.WithAlpha(alpha);
            _strokePaint.StrokeWidth = 1f;
            _strokePaint.PathEffect = null;
            DrawGridLines(canvas, width, height, camera, minWorldX, maxWorldX, minWorldY, maxWorldY, minorStep);
        }

        _strokePaint.Color = majorBase;
        _strokePaint.StrokeWidth = 1f;
        _strokePaint.PathEffect = null;
        DrawGridLines(canvas, width, height, camera, minWorldX, maxWorldX, minWorldY, maxWorldY, majorStep);
    }

    private void DrawGridLines(
        SKCanvas canvas,
        float width,
        float height,
        ViewportCamera camera,
        double minWorldX,
        double maxWorldX,
        double minWorldY,
        double maxWorldY,
        double step)
    {
        Matrix2D w2s = camera.WorldToScreen;

        double firstX = Math.Floor(minWorldX / step) * step;
        int xCount = (int)Math.Ceiling((maxWorldX - firstX) / step) + 1;
        if (xCount > 0 && xCount < 800)
        {
            for (int i = 0; i <= xCount; i++)
            {
                double wx = firstX + i * step;
                float sx = (float)w2s.Transform(new Point2D(wx, 0.0)).X;
                canvas.DrawLine(sx, 0f, sx, height, _strokePaint);
            }
        }

        double firstY = Math.Floor(minWorldY / step) * step;
        int yCount = (int)Math.Ceiling((maxWorldY - firstY) / step) + 1;
        if (yCount > 0 && yCount < 800)
        {
            for (int i = 0; i <= yCount; i++)
            {
                double wy = firstY + i * step;
                float sy = (float)w2s.Transform(new Point2D(0.0, wy)).Y;
                canvas.DrawLine(0f, sy, width, sy, _strokePaint);
            }
        }
    }

    private void DrawWorldAxes(SKCanvas canvas, float width, float height, ViewportCamera camera, bool isLightCanvas = false)
    {
        Point2D origin = camera.WorldToScreen.Transform(Point2D.Zero);
        float ox = (float)origin.X;
        float oy = (float)origin.Y;

        _strokePaint.PathEffect = null;
        _strokePaint.StrokeWidth = 1.5f;

        if (oy >= -10f && oy <= height + 10f)
        {
            _strokePaint.Color = XAxisColor;
            canvas.DrawLine(0f, oy, width, oy, _strokePaint);
        }

        if (ox >= -10f && ox <= width + 10f)
        {
            _strokePaint.Color = YAxisColor;
            canvas.DrawLine(ox, 0f, ox, height, _strokePaint);
        }

        if (ox >= -40f && ox <= width + 40f && oy >= -40f && oy <= height + 40f)
        {
            _strokePaint.Color = isLightCanvas ? LightOriginRingColor : OriginRingColor;
            _strokePaint.StrokeWidth = 1.5f;
            canvas.DrawCircle(ox, oy, 4f, _strokePaint);

            _textPaint.Color = XAxisColor;
            canvas.DrawShapedText(_textShaper.Shaper, "X", ox + 14f, oy - 6f, _labelFont, _textPaint);

            _textPaint.Color = YAxisColor;
            canvas.DrawShapedText(_textShaper.Shaper, "Y", ox + 6f, oy - 14f, _labelFont, _textPaint);
        }
    }

    public double MeasureWorldWidth(string text, double textHeightWorld) =>
        _textShaper.MeasureWorldWidth(text, textHeightWorld);

    private void DrawDocumentEntities(
        SKCanvas canvas,
        CadDocument document,
        ViewportCamera camera,
        HashSet<CadEntity>? selectedSet,
        bool whiteBackground = false,
        float strokeScale = 1.0f)
    {
        foreach (CadEntity entity in document.Entities)
        {
            CadLayer layer = document.GetEffectiveLayer(entity);
            if (!layer.IsVisible)
            {
                continue;
            }

            if (selectedSet is not null && selectedSet.Contains(entity))
            {
                _strokePaint.Color = whiteBackground ? LightSelectionGlowColor : SelectionGlowColor;
                _strokePaint.StrokeWidth = 7f;
                _strokePaint.PathEffect = null;

                if (entity is TextEntity selectedText)
                {
                    DrawTextSelectionBox(canvas, selectedText, camera);
                }
                else
                {
                    DrawEntityGeometry(canvas, entity, camera, _strokePaint, drawTextContent: false);
                }
            }

            CadColor resolvedColor = ResolveEntityColor(entity, layer, whiteBackground);

            _strokePaint.Color = new SKColor(resolvedColor.R, resolvedColor.G, resolvedColor.B, resolvedColor.A);
            _strokePaint.StrokeWidth = (float)Math.Clamp(layer.LineWeight * 5.0, 1.0, 4.0) * strokeScale;
            _strokePaint.PathEffect = GetDashEffect(layer.LineType);

            DrawEntityGeometry(canvas, entity, camera, _strokePaint, drawTextContent: true);
            _strokePaint.PathEffect = null;
        }
    }

    private static CadColor ResolveEntityColor(CadEntity entity, CadLayer layer, bool whiteBackground)
    {
        if (entity.ColorOverride is CadColor overrideColor)
        {
            return AdjustColorForBackground(overrideColor, isAdaptive: false, whiteBackground);
        }

        return AdjustColorForBackground(layer.Color, layer.IsAdaptiveColor, whiteBackground);
    }

    private void DrawSelectionMarquee(SKCanvas canvas, SelectionMarquee marquee, ViewportCamera camera)
    {
        Point2D s1 = camera.WorldToScreen.Transform(marquee.StartWorld);
        Point2D s2 = camera.WorldToScreen.Transform(marquee.CurrentWorld);

        float left = (float)Math.Min(s1.X, s2.X);
        float top = (float)Math.Min(s1.Y, s2.Y);
        float width = (float)Math.Abs(s2.X - s1.X);
        float height = (float)Math.Abs(s2.Y - s1.Y);
        var rect = SKRect.Create(left, top, width, height);

        if (marquee.Mode == SelectionMode.Window)
        {
            _fillPaint.Color = WindowFillColor;
            canvas.DrawRect(rect, _fillPaint);

            _strokePaint.Color = WindowBorderColor;
            _strokePaint.StrokeWidth = 1.5f;
            _strokePaint.PathEffect = null;
            canvas.DrawRect(rect, _strokePaint);
        }
        else
        {
            _fillPaint.Color = CrossingFillColor;
            canvas.DrawRect(rect, _fillPaint);

            _strokePaint.Color = CrossingBorderColor;
            _strokePaint.StrokeWidth = 1.5f;
            _strokePaint.PathEffect = _crossingDashEffect;
            canvas.DrawRect(rect, _strokePaint);
            _strokePaint.PathEffect = null;
        }
    }

    private void DrawToolPreview(
        SKCanvas canvas,
        IDrawingTool activeTool,
        CadDocument document,
        ViewportCamera camera,
        bool isLightCanvas = false)
    {
        if (activeTool.ConstructionGuides.Count > 0)
        {
            _strokePaint.Color = isLightCanvas ? LightGuideColor : GuideColor;
            _strokePaint.StrokeWidth = 1f;
            _strokePaint.PathEffect = _guideDashEffect;

            foreach ((Point2D a, Point2D b) in activeTool.ConstructionGuides)
            {
                Point2D sa = camera.WorldToScreen.Transform(a);
                Point2D sb = camera.WorldToScreen.Transform(b);
                canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, _strokePaint);
            }

            _strokePaint.PathEffect = null;
        }

        if (activeTool.HighlightedCutEntity is CadEntity cutEntity)
        {
            _strokePaint.Color = TrimCutColor;
            _strokePaint.StrokeWidth = 3.5f;
            _strokePaint.PathEffect = _crossingDashEffect;

            DrawEntityGeometry(canvas, cutEntity, camera, _strokePaint, drawTextContent: false);
            _strokePaint.PathEffect = null;
        }
        else if (activeTool.HighlightedCutSegment is (Point2D cutA, Point2D cutB))
        {
            _strokePaint.Color = TrimCutColor;
            _strokePaint.StrokeWidth = 3.5f;
            _strokePaint.PathEffect = _crossingDashEffect;

            Point2D sA = camera.WorldToScreen.Transform(cutA);
            Point2D sB = camera.WorldToScreen.Transform(cutB);
            canvas.DrawLine((float)sA.X, (float)sA.Y, (float)sB.X, (float)sB.Y, _strokePaint);
            _strokePaint.PathEffect = null;
        }

        if (activeTool.HighlightedExtendSegment is (Point2D extA, Point2D extB))
        {
            _strokePaint.Color = isLightCanvas ? LightExtendColor : CrossingBorderColor;
            _strokePaint.StrokeWidth = 3.0f;
            _strokePaint.PathEffect = _previewDashEffect;

            Point2D sA = camera.WorldToScreen.Transform(extA);
            Point2D sB = camera.WorldToScreen.Transform(extB);
            canvas.DrawLine((float)sA.X, (float)sA.Y, (float)sB.X, (float)sB.Y, _strokePaint);
            _strokePaint.PathEffect = null;
        }

        IReadOnlyList<CadEntity> previews = activeTool.PreviewEntities;
        if (previews.Count > 0)
        {
            CadLayer activeLayer = document.GetLayer(document.ActiveLayerName) ?? new CadLayer();
            CadColor previewCadColor = AdjustColorForBackground(
                activeLayer.IsAdaptiveColor ? CadColor.White : activeLayer.Color,
                activeLayer.IsAdaptiveColor,
                isLightCanvas);
            SKColor baseColor = new(previewCadColor.R, previewCadColor.G, previewCadColor.B, 220);

            _strokePaint.Color = activeLayer.IsAdaptiveColor
                ? (isLightCanvas ? LightPreviewColor : PreviewColor)
                : baseColor;
            _strokePaint.StrokeWidth = (float)Math.Clamp(activeLayer.LineWeight * 5.0, 1.25, 3.5);
            _strokePaint.PathEffect = _previewDashEffect;

            foreach (CadEntity preview in previews)
            {
                DrawEntityGeometry(canvas, preview, camera, _strokePaint, drawTextContent: true, isPreview: true);
            }

            _strokePaint.PathEffect = null;
        }
    }

    private static CadColor AdjustColorForBackground(CadColor color, bool isAdaptive, bool whiteBackground)
    {
        if (!whiteBackground)
        {
            return isAdaptive ? CadColor.White : color;
        }

        if (isAdaptive)
        {
            return CadColor.FromRgb(17, 24, 39);
        }

        double luminance = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
        if (luminance > 230.0)
        {
            return CadColor.FromRgb(17, 24, 39);
        }

        if (luminance > 155.0)
        {
            return new CadColor(
                (byte)Math.Round(color.R * 0.62),
                (byte)Math.Round(color.G * 0.62),
                (byte)Math.Round(color.B * 0.62),
                color.A);
        }

        return color;
    }

    private void DrawTextSelectionBox(SKCanvas canvas, TextEntity text, ViewportCamera camera)
    {
        if (text.MeasuredWidthWorld is null && !string.IsNullOrEmpty(text.Content))
        {
            text.MeasuredWidthWorld = _textShaper.MeasureWorldWidth(text.Content, text.TextHeight);
        }

        IReadOnlyList<Point2D> corners = text.GetBoundingCorners();
        using var path = new SKPath();
        Point2D p0 = camera.WorldToScreen.Transform(corners[0]);
        path.MoveTo((float)p0.X, (float)p0.Y);
        for (int i = 1; i < corners.Count; i++)
        {
            Point2D pi = camera.WorldToScreen.Transform(corners[i]);
            path.LineTo((float)pi.X, (float)pi.Y);
        }
        path.Close();

        _strokePaint.Color = WindowBorderColor;
        _strokePaint.StrokeWidth = 1.5f;
        _strokePaint.PathEffect = _textBoxDashEffect;
        canvas.DrawPath(path, _strokePaint);
        _strokePaint.PathEffect = null;
    }

    private void DrawEntityGeometry(
        SKCanvas canvas,
        CadEntity entity,
        ViewportCamera camera,
        SKPaint paint,
        bool drawTextContent,
        bool isPreview = false)
    {
        Matrix2D w2s = camera.WorldToScreen;

        switch (entity)
        {
            case LineEntity line:
            {
                Point2D p1 = w2s.Transform(line.Start);
                Point2D p2 = w2s.Transform(line.End);
                canvas.DrawLine((float)p1.X, (float)p1.Y, (float)p2.X, (float)p2.Y, paint);
                break;
            }

            case RectangleEntity rect:
            {
                Point2D tl = w2s.Transform(rect.TopLeft);
                Point2D br = w2s.Transform(rect.BottomRight);
                var skRect = SKRect.Create(
                    (float)tl.X,
                    (float)tl.Y,
                    (float)(br.X - tl.X),
                    (float)(br.Y - tl.Y));
                canvas.DrawRect(skRect, paint);
                break;
            }

            case PolylineEntity poly:
            {
                if (poly.Vertices.Count == 0)
                {
                    break;
                }

                if (poly.Vertices.Count == 1)
                {
                    Point2D sp = w2s.Transform(poly.Vertices[0]);
                    canvas.DrawCircle((float)sp.X, (float)sp.Y, 2f, paint);
                    break;
                }

                using var path = new SKPath();
                Point2D first = w2s.Transform(poly.Vertices[0]);
                path.MoveTo((float)first.X, (float)first.Y);

                for (int i = 1; i < poly.Vertices.Count; i++)
                {
                    Point2D next = w2s.Transform(poly.Vertices[i]);
                    path.LineTo((float)next.X, (float)next.Y);
                }

                if (poly.IsClosed && poly.Vertices.Count >= 3)
                {
                    path.Close();
                }

                canvas.DrawPath(path, paint);
                break;
            }

            case CircleEntity circle:
            {
                Point2D sc = w2s.Transform(circle.Center);
                float sr = (float)(circle.Radius * camera.Zoom);
                if (sr > 0.1f)
                {
                    canvas.DrawCircle((float)sc.X, (float)sc.Y, sr, paint);
                }
                break;
            }

            case ArcEntity arc:
            {
                float sr = (float)(arc.Radius * camera.Zoom);
                if (sr <= 0.1f)
                {
                    break;
                }

                Point2D sc = w2s.Transform(arc.Center);
                var oval = new SKRect(
                    (float)sc.X - sr,
                    (float)sc.Y - sr,
                    (float)sc.X + sr,
                    (float)sc.Y + sr);

                // World angles are CCW in Y-up space; SkiaSharp angles are CW in Y-down screen space.
                float startDeg = (float)(-GeometryMath.RadiansToDegrees(arc.StartAngle));
                float sweepDeg = (float)(-GeometryMath.RadiansToDegrees(arc.SweepAngle));
                canvas.DrawArc(oval, startDeg, sweepDeg, false, paint);
                break;
            }

            case DimensionEntity dim:
            {
                DrawDimensionEntity(canvas, dim, camera, paint, drawTextContent);
                break;
            }

            case TextEntity text when drawTextContent:
            {
                DrawTextEntity(canvas, text, camera, paint.Color);
                break;
            }

            case HatchEntity hatch:
            {
                DrawHatchEntity(canvas, hatch, camera, paint, drawTextContent, isPreview);
                break;
            }
        }
    }

    private void DrawHatchEntity(
        SKCanvas canvas,
        HatchEntity hatch,
        ViewportCamera camera,
        SKPaint paint,
        bool drawTextContent,
        bool isPreview)
    {
        Matrix2D w2s = camera.WorldToScreen;
        using var boundaryPath = new SKPath();

        if (hatch.IsCircular)
        {
            float sr = (float)(hatch.CircleRadius * camera.Zoom);
            if (sr <= 0.1f)
            {
                return;
            }

            Point2D sc = w2s.Transform(hatch.CircleCenter!.Value);
            boundaryPath.AddCircle((float)sc.X, (float)sc.Y, sr);
        }
        else
        {
            if (hatch.BoundaryVertices.Count < 3)
            {
                return;
            }

            Point2D first = w2s.Transform(hatch.BoundaryVertices[0]);
            boundaryPath.MoveTo((float)first.X, (float)first.Y);
            for (int i = 1; i < hatch.BoundaryVertices.Count; i++)
            {
                Point2D next = w2s.Transform(hatch.BoundaryVertices[i]);
                boundaryPath.LineTo((float)next.X, (float)next.Y);
            }
            boundaryPath.Close();
        }

        if (!drawTextContent)
        {
            // Selection glow pass
            canvas.DrawPath(boundaryPath, paint);
            return;
        }

        canvas.Save();
        canvas.ClipPath(boundaryPath, SKClipOperation.Intersect, antialias: true);

        switch (hatch.Pattern)
        {
            case HatchPattern.Solid:
                _fillPaint.Color = isPreview ? paint.Color.WithAlpha(110) : paint.Color;
                canvas.DrawPath(boundaryPath, _fillPaint);
                break;

            case HatchPattern.Diagonal45:
                DrawClippedHatchLines(canvas, hatch, camera, paint, 45.0 + hatch.PatternAngleDegrees);
                break;

            case HatchPattern.CrossGrid:
                DrawClippedHatchLines(canvas, hatch, camera, paint, hatch.PatternAngleDegrees);
                DrawClippedHatchLines(canvas, hatch, camera, paint, 90.0 + hatch.PatternAngleDegrees);
                break;
        }

        canvas.Restore();

        if (hatch.Pattern != HatchPattern.Solid || isPreview)
        {
            float origWidth = paint.StrokeWidth;
            SKPathEffect? origEffect = paint.PathEffect;
            paint.StrokeWidth = Math.Clamp(origWidth * 0.75f, 1.0f, 2.0f);
            paint.PathEffect = isPreview ? _previewDashEffect : null;
            canvas.DrawPath(boundaryPath, paint);
            paint.StrokeWidth = origWidth;
            paint.PathEffect = origEffect;
        }
    }

    private static void DrawClippedHatchLines(
        SKCanvas canvas,
        HatchEntity hatch,
        ViewportCamera camera,
        SKPaint paint,
        double angleDegrees)
    {
        BoundingBox2D box = hatch.GetBoundingBox();
        if (box.IsEmpty)
        {
            return;
        }

        double rad = GeometryMath.DegreesToRadians(angleDegrees);
        Vector2D u = Vector2D.FromAngle(rad);
        Vector2D n = u.Perpendicular();

        ReadOnlySpan<Point2D> corners =
        [
            new(box.MinX, box.MinY),
            new(box.MaxX, box.MinY),
            new(box.MaxX, box.MaxY),
            new(box.MinX, box.MaxY)
        ];

        double minU = double.PositiveInfinity;
        double maxU = double.NegativeInfinity;
        double minN = double.PositiveInfinity;
        double maxN = double.NegativeInfinity;

        foreach (Point2D corner in corners)
        {
            var cv = new Vector2D(corner.X, corner.Y);
            double projU = cv.Dot(u);
            double projN = cv.Dot(n);
            if (projU < minU) minU = projU;
            if (projU > maxU) maxU = projU;
            if (projN < minN) minN = projN;
            if (projN > maxN) maxN = projN;
        }

        double spanN = maxN - minN;
        if (spanN <= 1e-9)
        {
            return;
        }

        double spacing = Math.Max(0.01, hatch.PatternSpacing);
        if (spanN / spacing > 400.0)
        {
            spacing = spanN / 400.0;
        }

        Point2D centroid = hatch.Centroid;
        double originN = new Vector2D(centroid.X, centroid.Y).Dot(n);
        int kStart = (int)Math.Floor((minN - originN) / spacing);
        int kEnd = (int)Math.Ceiling((maxN - originN) / spacing);

        float origWidth = paint.StrokeWidth;
        SKPathEffect? origEffect = paint.PathEffect;
        paint.StrokeWidth = Math.Clamp(origWidth * 0.7f, 0.8f, 2.0f);
        paint.PathEffect = null;

        Matrix2D w2s = camera.WorldToScreen;
        double padU = spacing;
        Vector2D uStart = u * (minU - padU);
        Vector2D uEnd = u * (maxU + padU);

        for (int k = kStart; k <= kEnd; k++)
        {
            double offsetN = originN + k * spacing;
            Vector2D nVec = n * offsetN;
            Point2D p1 = w2s.Transform(Point2D.Zero + uStart + nVec);
            Point2D p2 = w2s.Transform(Point2D.Zero + uEnd + nVec);
            canvas.DrawLine((float)p1.X, (float)p1.Y, (float)p2.X, (float)p2.Y, paint);
        }

        paint.StrokeWidth = origWidth;
        paint.PathEffect = origEffect;
    }

    private void DrawDimensionEntity(
        SKCanvas canvas,
        DimensionEntity dim,
        ViewportCamera camera,
        SKPaint paint,
        bool drawTextContent)
    {
        DimensionLayout layout = dim.ComputeLayout();
        Matrix2D w2s = camera.WorldToScreen;

        Point2D d1 = w2s.Transform(layout.DimStart);
        Point2D d2 = w2s.Transform(layout.DimEnd);
        Point2D e1s = w2s.Transform(layout.Ext1Start);
        Point2D e1e = w2s.Transform(layout.Ext1End);
        Point2D e2s = w2s.Transform(layout.Ext2Start);
        Point2D e2e = w2s.Transform(layout.Ext2End);
        Point2D t1a = w2s.Transform(layout.Tick1A);
        Point2D t1b = w2s.Transform(layout.Tick1B);
        Point2D t2a = w2s.Transform(layout.Tick2A);
        Point2D t2b = w2s.Transform(layout.Tick2B);

        float origWidth = paint.StrokeWidth;
        canvas.DrawLine((float)e1s.X, (float)e1s.Y, (float)e1e.X, (float)e1e.Y, paint);
        canvas.DrawLine((float)e2s.X, (float)e2s.Y, (float)e2e.X, (float)e2e.Y, paint);
        canvas.DrawLine((float)d1.X, (float)d1.Y, (float)d2.X, (float)d2.Y, paint);

        paint.StrokeWidth = Math.Max(2.0f, origWidth * 1.4f);
        canvas.DrawLine((float)t1a.X, (float)t1a.Y, (float)t1b.X, (float)t1b.Y, paint);
        canvas.DrawLine((float)t2a.X, (float)t2a.Y, (float)t2b.X, (float)t2b.Y, paint);
        paint.StrokeWidth = origWidth;

        if (drawTextContent)
        {
            Point2D textScreen = w2s.Transform(layout.TextAnchor);
            float fontSize = Math.Clamp((float)(dim.TextHeight * camera.Zoom), 6f, 48f);
            float screenDeg = (float)(-GeometryMath.RadiansToDegrees(layout.TextAngleRadians));
            _textShaper.DrawShapedWorldText(
                canvas,
                layout.FormattedText,
                textScreen,
                fontSize,
                screenDeg,
                paint.Color,
                centerHorizontally: true);
        }
    }

    private void DrawTextEntity(SKCanvas canvas, TextEntity text, ViewportCamera camera, SKColor color)
    {
        if (string.IsNullOrWhiteSpace(text.Content))
        {
            return;
        }

        if (text.MeasuredWidthWorld is null)
        {
            text.MeasuredWidthWorld = _textShaper.MeasureWorldWidth(text.Content, text.TextHeight);
        }

        Point2D originScreen = camera.WorldToScreen.Transform(text.InsertionPoint);
        float fontSize = (float)(text.TextHeight * camera.Zoom);
        float screenDeg = (float)(-GeometryMath.RadiansToDegrees(text.RotationRadians));
        bool centered = text.Alignment == TextAlignment.Center;
        bool rightAligned = text.Alignment == TextAlignment.Right;
        _textShaper.DrawShapedWorldText(
            canvas,
            text.Content,
            originScreen,
            fontSize,
            screenDeg,
            color,
            centerHorizontally: centered,
            centerVertically: centered,
            rightAligned: rightAligned);
    }

    private void DrawGripHandles(
        SKCanvas canvas,
        CadDocument document,
        IReadOnlyList<CadEntity> selectedEntities,
        ActiveGripDrag? activeGrip,
        ViewportCamera camera)
    {
        const float halfSize = 4f;
        _strokePaint.PathEffect = null;
        _strokePaint.StrokeWidth = 1.5f;

        foreach (CadEntity entity in selectedEntities)
        {
            if (!document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            IReadOnlyList<Point2D> grips = entity.GetGripPoints();
            for (int i = 0; i < grips.Count; i++)
            {
                bool isBeingDragged = activeGrip is not null &&
                                      ReferenceEquals(activeGrip.TargetEntity, entity) &&
                                      activeGrip.GripIndex == i;

                Point2D sp = camera.WorldToScreen.Transform(grips[i]);
                DrawSquareGrip(canvas, sp, halfSize, isBeingDragged);
            }
        }

        if (activeGrip is ActiveGripDrag drag)
        {
            Point2D previewScreen = camera.WorldToScreen.Transform(drag.CurrentPreviewPoint);
            DrawSquareGrip(canvas, previewScreen, halfSize + 1f, isRed: true);
        }
    }

    private void DrawSquareGrip(SKCanvas canvas, Point2D screenPoint, float halfSize, bool isRed)
    {
        var rect = new SKRect(
            (float)screenPoint.X - halfSize,
            (float)screenPoint.Y - halfSize,
            (float)screenPoint.X + halfSize,
            (float)screenPoint.Y + halfSize);

        _fillPaint.Color = isRed ? GripFillRed : GripFillBlue;
        _strokePaint.Color = isRed ? GripBorderRed : GripBorderBlue;

        canvas.DrawRect(rect, _fillPaint);
        canvas.DrawRect(rect, _strokePaint);
    }

    private void DrawSnapMarker(
        SKCanvas canvas,
        SnapResult snap,
        string? snapLabel,
        ViewportCamera camera,
        float viewportWidth,
        float viewportHeight,
        bool isLightCanvas = false)
    {
        Point2D sp = camera.WorldToScreen.Transform(snap.Point);
        float x = (float)sp.X;
        float y = (float)sp.Y;
        const float r = 5.5f;

        _strokePaint.PathEffect = null;
        _strokePaint.Color = isLightCanvas ? LightSnapMarkerColor : SnapMarkerColor;
        _strokePaint.StrokeWidth = 2f;

        switch (snap.Type)
        {
            case SnapType.Endpoint:
                canvas.DrawRect(new SKRect(x - r, y - r, x + r, y + r), _strokePaint);
                break;

            case SnapType.Midpoint:
            {
                using var tri = new SKPath();
                tri.MoveTo(x, y - r - 1f);
                tri.LineTo(x + r + 1f, y + r);
                tri.LineTo(x - r - 1f, y + r);
                tri.Close();
                canvas.DrawPath(tri, _strokePaint);
                break;
            }

            case SnapType.Center:
                canvas.DrawCircle(x, y, r, _strokePaint);
                break;

            case SnapType.Quadrant:
            {
                using var diamond = new SKPath();
                diamond.MoveTo(x, y - r - 1.5f);
                diamond.LineTo(x + r + 1.5f, y);
                diamond.LineTo(x, y + r + 1.5f);
                diamond.LineTo(x - r - 1.5f, y);
                diamond.Close();
                canvas.DrawPath(diamond, _strokePaint);
                break;
            }

            case SnapType.Intersection:
                canvas.DrawLine(x - r, y - r, x + r, y + r, _strokePaint);
                canvas.DrawLine(x - r, y + r, x + r, y - r, _strokePaint);
                break;

            case SnapType.Perpendicular:
                canvas.DrawLine(x - r, y - r, x - r, y + r, _strokePaint);
                canvas.DrawLine(x - r, y + r, x + r, y + r, _strokePaint);
                canvas.DrawLine(x - r, y, x, y, _strokePaint);
                canvas.DrawLine(x, y, x, y + r, _strokePaint);
                break;
        }

        if (!string.IsNullOrWhiteSpace(snapLabel))
        {
            float textWidth = _textShaper.MeasurePixelWidth(snapLabel, _labelFont);
            float maxLabelX = Math.Max(8f, viewportWidth - textWidth - 10f);
            float labelX = Math.Clamp(x + 11f, 8f, maxLabelX);
            float labelY = Math.Clamp(y - 10f, 18f, Math.Max(18f, viewportHeight - 8f));
            var bgRect = new SKRect(labelX - 4f, labelY - 12f, labelX + textWidth + 6f, labelY + 4f);

            _fillPaint.Color = isLightCanvas ? LightSnapLabelBgColor : SnapLabelBgColor;
            canvas.DrawRoundRect(bgRect, 3f, 3f, _fillPaint);

            if (isLightCanvas)
            {
                _strokePaint.PathEffect = null;
                _strokePaint.Color = LightSnapMarkerColor;
                _strokePaint.StrokeWidth = 1f;
                canvas.DrawRoundRect(bgRect, 3f, 3f, _strokePaint);
            }

            _textPaint.Color = isLightCanvas ? LightSnapLabelTextColor : SnapMarkerColor;
            _textShaper.DrawShapedText(canvas, snapLabel, labelX, labelY, _labelFont, _textPaint);
        }
    }

    private void DrawCrosshair(SKCanvas canvas, Point2D cursor, float width, float height, bool isLightCanvas = false)
    {
        const float arm = 12f;
        float x = (float)cursor.X;
        float y = (float)cursor.Y;
        if (x < 0f || x > width || y < 0f || y > height)
        {
            return;
        }

        _strokePaint.PathEffect = null;
        _strokePaint.Color = isLightCanvas ? LightCrosshairColor : CrosshairColor;
        _strokePaint.StrokeWidth = 1f;
        canvas.DrawLine(x - arm, y, x + arm, y, _strokePaint);
        canvas.DrawLine(x, y - arm, x, y + arm, _strokePaint);
    }

    private SKPathEffect? GetDashEffect(LineType lineType) => lineType switch
    {
        LineType.Dashed => _dashedEffect,
        LineType.Center => _centerEffect,
        _ => null
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _strokePaint.PathEffect = null;
        _dashedEffect.Dispose();
        _centerEffect.Dispose();
        _crossingDashEffect.Dispose();
        _guideDashEffect.Dispose();
        _previewDashEffect.Dispose();
        _textBoxDashEffect.Dispose();
        _textShaper.Dispose();
        _labelFont.Dispose();
        _strokePaint.Dispose();
        _fillPaint.Dispose();
        _textPaint.Dispose();
    }
}
