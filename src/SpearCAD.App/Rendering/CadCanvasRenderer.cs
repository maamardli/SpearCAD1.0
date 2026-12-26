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
    private readonly HashSet<CadEntity> _selectedSetScratch = [];
    private readonly Dictionary<string, CadLayer> _layerLookupScratch = new(StringComparer.OrdinalIgnoreCase);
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

        HashSet<CadEntity>? selectedSet = null;
        if (selectedEntities.Count > 0)
        {
            _selectedSetScratch.Clear();
            foreach (CadEntity entity in selectedEntities)
            {
                _selectedSetScratch.Add(entity);
            }
            selectedSet = _selectedSetScratch;
        }

        DrawDocumentEntities(canvas, document, camera, viewportWidthDip, viewportHeightDip, selectedSet, whiteBackground: isLightCanvas, strokeScale: 1.0f, isExport: false);

        // Draw Grip Points only when SelectTool is active (no drawing command active).
        if (selectedEntities.Count > 0 && activeTool is SelectTool selectTool)
        {
            DrawGripHandles(canvas, document, selectedEntities, selectTool.ActiveGrip, camera);
        }

        if (activeTool?.ActiveMarquee is SelectionMarquee marquee)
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

        DrawDocumentEntities(canvas, document, camera, width, height, selectedSet: null, whiteBackground, strokeScale, isExport: true);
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
            canvas.DrawShapedText(_textShaper.Shaper, "X", ox + 14f, oy - 6f, SKTextAlign.Left, _labelFont, _textPaint);

            _textPaint.Color = YAxisColor;
            canvas.DrawShapedText(_textShaper.Shaper, "Y", ox + 6f, oy - 14f, SKTextAlign.Left, _labelFont, _textPaint);
        }
    }

    public double MeasureWorldWidth(string text, double textHeightWorld) =>
        _textShaper.MeasureWorldWidth(text, textHeightWorld);

    private void DrawDocumentEntities(
        SKCanvas canvas,
        CadDocument document,
        ViewportCamera camera,
        float viewportWidth,
        float viewportHeight,
        HashSet<CadEntity>? selectedSet,
        bool whiteBackground = false,
        float strokeScale = 1.0f,
        bool isExport = false)
    {
        _layerLookupScratch.Clear();
        CadLayer? defaultLayer = null;
        foreach (CadLayer l in document.Layers)
        {
            _layerLookupScratch[l.Name] = l;
            if (defaultLayer is null && string.Equals(l.Name, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase))
            {
                defaultLayer = l;
            }
        }

        BoundingBox2D viewportBounds = BoundingBox2D.Empty;
        if (!isExport && viewportWidth > 1f && viewportHeight > 1f)
        {
            Matrix2D s2w = camera.ScreenToWorld;
            Point2D p1 = s2w.Transform(new Point2D(0, 0));
            Point2D p2 = s2w.Transform(new Point2D(viewportWidth, viewportHeight));
            double margin = Math.Max(1.0, 40.0 / Math.Max(camera.Zoom, 0.1));
            viewportBounds = BoundingBox2D.FromPoints(p1, p2).Inflate(margin);
        }

        foreach (CadEntity entity in document.Entities)
        {
            if (!_layerLookupScratch.TryGetValue(entity.LayerName ?? string.Empty, out CadLayer? layer))
            {
                layer = defaultLayer ?? document.GetEffectiveLayer(entity);
            }

            if (!layer.IsVisible)
            {
                continue;
            }

            if (!isExport && !viewportBounds.IsEmpty)
            {
                BoundingBox2D entityBox = entity.GetBoundingBox();
                if (!entityBox.IsEmpty && !entityBox.Intersects(viewportBounds))
                {
                    continue;
                }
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
                    DrawEntityGeometry(canvas, entity, camera, _strokePaint, drawTextContent: false, isPreview: false, isExport: false);
                }
            }

            CadColor resolvedColor = ResolveEntityColor(entity, layer, whiteBackground);

            _strokePaint.Color = new SKColor(resolvedColor.R, resolvedColor.G, resolvedColor.B, resolvedColor.A);
            _strokePaint.StrokeWidth = (float)Math.Clamp(layer.LineWeight * 5.0, 1.0, 4.0) * strokeScale;
            _strokePaint.PathEffect = GetDashEffect(layer.LineType);

            DrawEntityGeometry(canvas, entity, camera, _strokePaint, drawTextContent: true, isPreview: false, isExport: isExport);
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
        using var pathBuilder = new SKPathBuilder();
        Point2D p0 = camera.WorldToScreen.Transform(corners[0]);
        pathBuilder.MoveTo((float)p0.X, (float)p0.Y);
        for (int i = 1; i < corners.Count; i++)
        {
            Point2D pi = camera.WorldToScreen.Transform(corners[i]);
            pathBuilder.LineTo((float)pi.X, (float)pi.Y);
        }
        pathBuilder.Close();
        using var path = pathBuilder.Detach();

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
        bool isPreview = false,
        bool isExport = false)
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

                    using var pathBuilder = new SKPathBuilder();
                    Point2D first = w2s.Transform(poly.Vertices[0]);
                    pathBuilder.MoveTo((float)first.X, (float)first.Y);

                    for (int i = 1; i < poly.Vertices.Count; i++)
                    {
                        Point2D next = w2s.Transform(poly.Vertices[i]);
                        pathBuilder.LineTo((float)next.X, (float)next.Y);
                    }

                    if (poly.IsClosed && poly.Vertices.Count >= 3)
                    {
                        pathBuilder.Close();
                    }

                    using var path = pathBuilder.Detach();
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
                    DrawDimensionEntity(canvas, dim, camera, paint, drawTextContent, isExport);
                    break;
                }

            case TextEntity text when drawTextContent:
                {
                    DrawTextEntity(canvas, text, camera, paint.Color);
                    break;
                }

            case HatchEntity hatch:
                {
                    DrawHatchEntity(canvas, hatch, camera, paint, drawTextContent, isPreview, isExport);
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
        bool isPreview,
        bool isExport)
    {
        Matrix2D w2s = camera.WorldToScreen;
        using var boundaryBuilder = new SKPathBuilder();

        if (hatch.IsCircular)
        {
            float sr = (float)(hatch.CircleRadius * camera.Zoom);
            if (sr <= 0.1f)
            {
                return;
            }

            Point2D sc = w2s.Transform(hatch.CircleCenter!.Value);
            boundaryBuilder.AddCircle((float)sc.X, (float)sc.Y, sr);
        }
        else
        {
            if (hatch.BoundaryVertices.Count < 3)
            {
                return;
            }

            Point2D first = w2s.Transform(hatch.BoundaryVertices[0]);
            boundaryBuilder.MoveTo((float)first.X, (float)first.Y);
            for (int i = 1; i < hatch.BoundaryVertices.Count; i++)
            {
                Point2D next = w2s.Transform(hatch.BoundaryVertices[i]);
                boundaryBuilder.LineTo((float)next.X, (float)next.Y);
            }
            boundaryBuilder.Close();
        }

        using var boundaryPath = boundaryBuilder.Detach();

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
                DrawClippedHatchLines(canvas, hatch, camera, paint, 45.0 + hatch.PatternAngleDegrees, isExport);
                break;

            case HatchPattern.CrossGrid:
                DrawClippedHatchLines(canvas, hatch, camera, paint, hatch.PatternAngleDegrees, isExport);
                DrawClippedHatchLines(canvas, hatch, camera, paint, 90.0 + hatch.PatternAngleDegrees, isExport);
                break;

            case HatchPattern.ReinforcedConcrete:
                // NF P 02-001 Béton armé: paired double 45° lines with lighter 135° cross-hatching.
                DrawClippedHatchLines(canvas, hatch, camera, paint, 45.0 + hatch.PatternAngleDegrees, isExport, phaseOffsetFraction: 0.0, widthFactor: 0.72f);
                DrawClippedHatchLines(canvas, hatch, camera, paint, 45.0 + hatch.PatternAngleDegrees, isExport, phaseOffsetFraction: 0.22, widthFactor: 0.72f);
                DrawClippedHatchLines(canvas, hatch, camera, paint, 135.0 + hatch.PatternAngleDegrees, isExport, phaseOffsetFraction: 0.0, widthFactor: 0.45f, spacingScale: 1.5);
                break;

            case HatchPattern.PlainConcrete:
                DrawPlainConcreteHatch(canvas, hatch, camera, paint, isExport);
                break;

            case HatchPattern.Brick:
                DrawBrickHatch(canvas, hatch, camera, paint, isExport);
                break;

            case HatchPattern.Earth:
                DrawEarthHatch(canvas, hatch, camera, paint, isExport);
                break;

            case HatchPattern.Insulation:
                DrawInsulationHatch(canvas, hatch, camera, paint, isExport);
                break;
        }

        canvas.Restore();

        if (hatch.Pattern != HatchPattern.Solid || isPreview)
        {
            float origWidth = paint.StrokeWidth;
            SKPathEffect? origEffect = paint.PathEffect;
            paint.StrokeWidth = Math.Clamp(origWidth * 0.75f, isExport ? 0.35f : 1.0f, isExport ? 4.0f : 2.0f);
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
        double angleDegrees,
        bool isExport,
        double phaseOffsetFraction = 0.0,
        float widthFactor = 0.7f,
        double spacingScale = 1.0)
    {
        BoundingBox2D box = hatch.GetBoundingBox();
        if (box.IsEmpty)
        {
            return;
        }

        double rad = GeometryMath.DegreesToRadians(angleDegrees);
        Vector2D u = Vector2D.FromAngle(rad);
        Vector2D n = u.Perpendicular();

        GetProjectedBounds(box, u, n, out double minU, out double maxU, out double minN, out double maxN);

        double spanN = maxN - minN;
        if (spanN <= 1e-9)
        {
            return;
        }

        double spacing = Math.Max(0.01, hatch.PatternSpacing * spacingScale);
        if (spanN / spacing > 400.0)
        {
            spacing = spanN / 400.0;
        }

        Point2D centroid = hatch.Centroid;
        double originN = new Vector2D(centroid.X, centroid.Y).Dot(n) + phaseOffsetFraction * spacing;
        int kStart = (int)Math.Floor((minN - originN) / spacing);
        int kEnd = (int)Math.Ceiling((maxN - originN) / spacing);

        float origWidth = paint.StrokeWidth;
        SKPathEffect? origEffect = paint.PathEffect;
        paint.StrokeWidth = Math.Clamp(origWidth * widthFactor, isExport ? 0.30f : 0.7f, isExport ? 4.0f : 2.0f);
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

    private void DrawPlainConcreteHatch(
        SKCanvas canvas,
        HatchEntity hatch,
        ViewportCamera camera,
        SKPaint paint,
        bool isExport)
    {
        BoundingBox2D box = hatch.GetBoundingBox();
        if (box.IsEmpty)
        {
            return;
        }

        double rad = GeometryMath.DegreesToRadians(hatch.PatternAngleDegrees);
        Vector2D u = Vector2D.FromAngle(rad);
        Vector2D n = u.Perpendicular();
        GetProjectedBounds(box, u, n, out double minU, out double maxU, out double minN, out double maxN);

        double cell = Math.Max(0.05, hatch.PatternSpacing * 1.6);
        double area = Math.Max(1e-9, (maxU - minU) * (maxN - minN));
        while (area / (cell * cell) > 1400.0)
        {
            cell *= 1.35;
        }

        int iStart = (int)Math.Floor(minU / cell) - 1;
        int iEnd = (int)Math.Ceiling(maxU / cell) + 1;
        int jStart = (int)Math.Floor(minN / cell) - 1;
        int jEnd = (int)Math.Ceiling(maxN / cell) + 1;

        float origWidth = paint.StrokeWidth;
        SKPathEffect? origEffect = paint.PathEffect;
        paint.StrokeWidth = Math.Clamp(origWidth * 0.6f, isExport ? 0.30f : 0.75f, isExport ? 3.0f : 1.6f);
        paint.PathEffect = null;

        _fillPaint.Color = paint.Color;
        float dotRadius = Math.Clamp((float)(cell * camera.Zoom * 0.045), isExport ? 0.5f : 0.9f, isExport ? 2.5f : 2.2f);
        Matrix2D w2s = camera.WorldToScreen;

        for (int ix = iStart; ix <= iEnd; ix++)
        {
            for (int iy = jStart; iy <= jEnd; iy++)
            {
                uint h = HashCell(ix, iy);
                double f1 = (h & 0xFF) / 255.0;
                double f2 = ((h >> 8) & 0xFF) / 255.0;
                double f3 = ((h >> 16) & 0xFF) / 255.0;
                double triAngle = rad + f3 * GeometryMath.TwoPi;
                double triSize = cell * (0.16 + 0.12 * f1);

                Vector2D cVec = u * ((ix + 0.25 + 0.5 * f1) * cell) + n * ((iy + 0.25 + 0.5 * f2) * cell);
                Point2D center = Point2D.Zero + cVec;

                Point2D v0 = w2s.Transform(center + Vector2D.FromAngle(triAngle) * triSize);
                Point2D v1 = w2s.Transform(center + Vector2D.FromAngle(triAngle + 2.15) * (triSize * 0.9));
                Point2D v2 = w2s.Transform(center + Vector2D.FromAngle(triAngle + 4.10) * (triSize * 0.8));

                canvas.DrawLine((float)v0.X, (float)v0.Y, (float)v1.X, (float)v1.Y, paint);
                canvas.DrawLine((float)v1.X, (float)v1.Y, (float)v2.X, (float)v2.Y, paint);
                canvas.DrawLine((float)v2.X, (float)v2.Y, (float)v0.X, (float)v0.Y, paint);

                // Two deterministic gravel dots per cell
                uint h2 = HashCell(ix + 17, iy - 31);
                double d1u = ((h2 & 0xFF) / 255.0) * cell;
                double d1n = (((h2 >> 8) & 0xFF) / 255.0) * cell;
                Point2D dot1 = w2s.Transform(Point2D.Zero + u * (ix * cell + d1u) + n * (iy * cell + d1n));
                canvas.DrawCircle((float)dot1.X, (float)dot1.Y, dotRadius, _fillPaint);

                double d2u = (((h2 >> 16) & 0xFF) / 255.0) * cell;
                double d2n = (((h2 >> 24) & 0xFF) / 255.0) * cell;
                Point2D dot2 = w2s.Transform(Point2D.Zero + u * (ix * cell + d2u) + n * (iy * cell + d2n));
                canvas.DrawCircle((float)dot2.X, (float)dot2.Y, dotRadius * 0.85f, _fillPaint);
            }
        }

        paint.StrokeWidth = origWidth;
        paint.PathEffect = origEffect;
    }

    private static void DrawBrickHatch(
        SKCanvas canvas,
        HatchEntity hatch,
        ViewportCamera camera,
        SKPaint paint,
        bool isExport)
    {
        BoundingBox2D box = hatch.GetBoundingBox();
        if (box.IsEmpty)
        {
            return;
        }

        double rad = GeometryMath.DegreesToRadians(hatch.PatternAngleDegrees);
        Vector2D u = Vector2D.FromAngle(rad);
        Vector2D n = u.Perpendicular();
        GetProjectedBounds(box, u, n, out double minU, out double maxU, out double minN, out double maxN);

        double courseH = Math.Max(0.02, hatch.PatternSpacing);
        double brickW = courseH * 2.2;
        double spanN = maxN - minN;
        double spanU = maxU - minU;
        while ((spanN / courseH) > 250.0 || (spanN / courseH) * (spanU / brickW) > 1800.0)
        {
            courseH *= 1.4;
            brickW = courseH * 2.2;
        }

        int rowStart = (int)Math.Floor(minN / courseH) - 1;
        int rowEnd = (int)Math.Ceiling(maxN / courseH) + 1;

        float origWidth = paint.StrokeWidth;
        SKPathEffect? origEffect = paint.PathEffect;
        paint.StrokeWidth = Math.Clamp(origWidth * 0.65f, isExport ? 0.30f : 0.75f, isExport ? 3.5f : 1.8f);
        paint.PathEffect = null;

        Matrix2D w2s = camera.WorldToScreen;
        for (int row = rowStart; row <= rowEnd; row++)
        {
            double y0 = row * courseH;
            double y1 = (row + 1) * courseH;

            Point2D hl1 = w2s.Transform(Point2D.Zero + u * (minU - brickW) + n * y0);
            Point2D hl2 = w2s.Transform(Point2D.Zero + u * (maxU + brickW) + n * y0);
            canvas.DrawLine((float)hl1.X, (float)hl1.Y, (float)hl2.X, (float)hl2.Y, paint);

            double stagger = (row & 1) != 0 ? brickW * 0.5 : 0.0;
            int colStart = (int)Math.Floor((minU - stagger) / brickW) - 1;
            int colEnd = (int)Math.Ceiling((maxU - stagger) / brickW) + 1;
            for (int col = colStart; col <= colEnd; col++)
            {
                double x = col * brickW + stagger;
                Point2D v1 = w2s.Transform(Point2D.Zero + u * x + n * y0);
                Point2D v2 = w2s.Transform(Point2D.Zero + u * x + n * y1);
                canvas.DrawLine((float)v1.X, (float)v1.Y, (float)v2.X, (float)v2.Y, paint);
            }
        }

        paint.StrokeWidth = origWidth;
        paint.PathEffect = origEffect;
    }

    private static void DrawEarthHatch(
        SKCanvas canvas,
        HatchEntity hatch,
        ViewportCamera camera,
        SKPaint paint,
        bool isExport)
    {
        BoundingBox2D box = hatch.GetBoundingBox();
        if (box.IsEmpty)
        {
            return;
        }

        double rad = GeometryMath.DegreesToRadians(hatch.PatternAngleDegrees);
        Vector2D u = Vector2D.FromAngle(rad);
        Vector2D n = u.Perpendicular();
        GetProjectedBounds(box, u, n, out double minU, out double maxU, out double minN, out double maxN);

        double tile = Math.Max(0.06, hatch.PatternSpacing * 3.0);
        double area = Math.Max(1e-9, (maxU - minU) * (maxN - minN));
        while (area / (tile * tile) > 1200.0)
        {
            tile *= 1.35;
        }

        int iStart = (int)Math.Floor(minU / tile) - 1;
        int iEnd = (int)Math.Ceiling(maxU / tile) + 1;
        int jStart = (int)Math.Floor(minN / tile) - 1;
        int jEnd = (int)Math.Ceiling(maxN / tile) + 1;

        float origWidth = paint.StrokeWidth;
        SKPathEffect? origEffect = paint.PathEffect;
        paint.StrokeWidth = Math.Clamp(origWidth * 0.6f, isExport ? 0.30f : 0.75f, isExport ? 3.5f : 1.7f);
        paint.PathEffect = null;

        Matrix2D w2s = camera.WorldToScreen;
        Vector2D diagA = Vector2D.FromAngle(rad + Math.PI * 0.25);
        Vector2D diagB = Vector2D.FromAngle(rad + Math.PI * 0.75);
        double strokeLen = tile * 0.72;
        double strokeGap = tile * 0.22;

        for (int ix = iStart; ix <= iEnd; ix++)
        {
            for (int iy = jStart; iy <= jEnd; iy++)
            {
                Point2D center = Point2D.Zero + u * ((ix + 0.5) * tile) + n * ((iy + 0.5) * tile);
                bool even = ((ix + iy) & 1) == 0;
                Vector2D dir = even ? diagA : diagB;
                Vector2D perp = dir.Perpendicular();

                for (int s = -1; s <= 1; s++)
                {
                    Point2D mid = center + perp * (s * strokeGap);
                    Point2D p1 = w2s.Transform(mid - dir * (strokeLen * 0.5));
                    Point2D p2 = w2s.Transform(mid + dir * (strokeLen * 0.5));
                    canvas.DrawLine((float)p1.X, (float)p1.Y, (float)p2.X, (float)p2.Y, paint);
                }
            }
        }

        paint.StrokeWidth = origWidth;
        paint.PathEffect = origEffect;
    }

    private static void DrawInsulationHatch(
        SKCanvas canvas,
        HatchEntity hatch,
        ViewportCamera camera,
        SKPaint paint,
        bool isExport)
    {
        BoundingBox2D box = hatch.GetBoundingBox();
        if (box.IsEmpty)
        {
            return;
        }

        double rad = GeometryMath.DegreesToRadians(hatch.PatternAngleDegrees);
        Vector2D u = Vector2D.FromAngle(rad);
        Vector2D n = u.Perpendicular();
        GetProjectedBounds(box, u, n, out double minU, out double maxU, out double minN, out double maxN);

        double bandH = Math.Max(0.04, hatch.PatternSpacing * 1.6);
        double halfStep = bandH * 0.42;
        while ((maxN - minN) / bandH > 120.0 || ((maxN - minN) / bandH) * ((maxU - minU) / halfStep) > 1600.0)
        {
            bandH *= 1.4;
            halfStep = bandH * 0.42;
        }

        int rowStart = (int)Math.Floor(minN / bandH) - 1;
        int rowEnd = (int)Math.Ceiling(maxN / bandH) + 1;
        double loopR = halfStep * 0.5;

        float origWidth = paint.StrokeWidth;
        SKPathEffect? origEffect = paint.PathEffect;
        paint.StrokeWidth = Math.Clamp(origWidth * 0.65f, isExport ? 0.30f : 0.75f, isExport ? 3.5f : 1.8f);
        paint.PathEffect = null;

        Matrix2D w2s = camera.WorldToScreen;
        using var pathBuilder = new SKPathBuilder();

        for (int row = rowStart; row <= rowEnd; row++)
        {
            double baseN = row * bandH;
            double loN = baseN + loopR;
            double hiN = baseN + bandH - loopR;
            double x = Math.Floor(minU / halfStep) * halfStep - halfStep;
            bool goingUp = true;
            bool started = false;

            while (x <= maxU + halfStep * 2.0)
            {
                Point2D pStart = w2s.Transform(Point2D.Zero + u * x + n * (goingUp ? loN : hiN));
                Point2D pEnd = w2s.Transform(Point2D.Zero + u * (x + loopR * 0.25) + n * (goingUp ? hiN : loN));

                if (!started)
                {
                    pathBuilder.MoveTo((float)pStart.X, (float)pStart.Y);
                    started = true;
                }
                else
                {
                    pathBuilder.LineTo((float)pStart.X, (float)pStart.Y);
                }

                pathBuilder.LineTo((float)pEnd.X, (float)pEnd.Y);

                double arcCenterU = x + loopR * 0.25 + loopR;
                double arcCenterN = goingUp ? hiN : loN;
                const int arcSegs = 6;
                for (int s = 1; s <= arcSegs; s++)
                {
                    double t = Math.PI * (s / (double)arcSegs);
                    double ang = goingUp ? Math.PI - t : Math.PI + t;
                    double pu = arcCenterU + Math.Cos(ang) * loopR;
                    double pn = arcCenterN + Math.Sin(ang) * loopR;
                    Point2D sp = w2s.Transform(Point2D.Zero + u * pu + n * pn);
                    pathBuilder.LineTo((float)sp.X, (float)sp.Y);
                }

                x += halfStep + loopR * 0.5;
                goingUp = !goingUp;
            }
        }

        using var path = pathBuilder.Detach();
        canvas.DrawPath(path, paint);

        paint.StrokeWidth = origWidth;
        paint.PathEffect = origEffect;
    }

    private static void GetProjectedBounds(
        BoundingBox2D box,
        Vector2D u,
        Vector2D n,
        out double minU,
        out double maxU,
        out double minN,
        out double maxN)
    {
        ReadOnlySpan<Point2D> corners =
        [
            new(box.MinX, box.MinY),
            new(box.MaxX, box.MinY),
            new(box.MaxX, box.MaxY),
            new(box.MinX, box.MaxY)
        ];

        minU = double.PositiveInfinity;
        maxU = double.NegativeInfinity;
        minN = double.PositiveInfinity;
        maxN = double.NegativeInfinity;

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
    }

    private static uint HashCell(int x, int y)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    private void DrawDimensionEntity(
        SKCanvas canvas,
        DimensionEntity dim,
        ViewportCamera camera,
        SKPaint paint,
        bool drawTextContent,
        bool isExport)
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

        paint.StrokeWidth = Math.Max(isExport ? 0.6f : 2.0f, origWidth * 1.4f);
        canvas.DrawLine((float)t1a.X, (float)t1a.Y, (float)t1b.X, (float)t1b.Y, paint);
        canvas.DrawLine((float)t2a.X, (float)t2a.Y, (float)t2b.X, (float)t2b.Y, paint);
        paint.StrokeWidth = origWidth;

        if (drawTextContent)
        {
            Point2D textScreen = w2s.Transform(layout.TextAnchor);
            float fontSize = isExport
                ? Math.Max(2.0f, (float)(dim.TextHeight * camera.Zoom))
                : Math.Clamp((float)(dim.TextHeight * camera.Zoom), 6f, 48f);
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
                    using var triBuilder = new SKPathBuilder();
                    triBuilder.MoveTo(x, y - r - 1f);
                    triBuilder.LineTo(x + r + 1f, y + r);
                    triBuilder.LineTo(x - r - 1f, y + r);
                    triBuilder.Close();
                    using var tri = triBuilder.Detach();
                    canvas.DrawPath(tri, _strokePaint);
                    break;
                }

            case SnapType.Center:
                canvas.DrawCircle(x, y, r, _strokePaint);
                break;

            case SnapType.Quadrant:
                {
                    using var diamondBuilder = new SKPathBuilder();
                    diamondBuilder.MoveTo(x, y - r - 1.5f);
                    diamondBuilder.LineTo(x + r + 1.5f, y);
                    diamondBuilder.LineTo(x, y + r + 1.5f);
                    diamondBuilder.LineTo(x - r - 1.5f, y);
                    diamondBuilder.Close();
                    using var diamond = diamondBuilder.Detach();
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
