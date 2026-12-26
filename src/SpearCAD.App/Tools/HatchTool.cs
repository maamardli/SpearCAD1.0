using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive single-click Hatch tool: hover previews the pattern inside the smallest enclosing
/// Rectangle, closed Polyline, Circle, OR auto-detected planar boundary from intersecting lines/walls
/// (AutoCAD BHATCH-style). Supports standard NF P 02-001 civil engineering patterns.
/// </summary>
public sealed class HatchTool : IDrawingTool
{
    private HatchPattern _pattern = HatchPattern.Solid;
    private double _spacing = 0.15;
    private double _angleDegrees;
    private CadEntity? _hoveredBoundary;
    private List<Point2D>? _hoveredAutoPolygon;
    private HatchEntity? _preview;
    private string _lastActiveLayerName = CadLayer.DefaultLayerName;

    public string ToolId => "Hatch";
    public string NameKey => "Tool_Hatch";
    public string StatusPromptKey => "Prompt_Hatch";
    public bool UseSnapping => false;
    public CadEntity? PreviewEntity => _preview;

    public HatchPattern Pattern
    {
        get => _pattern;
        set
        {
            if (_pattern != value)
            {
                _pattern = value;
                RefreshPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public double Spacing
    {
        get => _spacing;
        set
        {
            double clamped = Math.Max(0.01, value);
            if (Math.Abs(_spacing - clamped) > 1e-9)
            {
                _spacing = clamped;
                RefreshPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public double AngleDegrees
    {
        get => _angleDegrees;
        set
        {
            double normalized = double.IsFinite(value) ? GeometryMath.NormalizeDegrees(value) : 0.0;
            if (Math.Abs(_angleDegrees - normalized) > 1e-9)
            {
                _angleDegrees = normalized;
                RefreshPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? OptionsChanged;

    public DynamicInputInfo? GetDynamicInputInfo() =>
        _pattern == HatchPattern.Solid
            ? null
            : new DynamicInputInfo(DynamicInputMode.HatchSpacing, _spacing);

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (primaryValue < 0.01)
        {
            return false;
        }

        Spacing = primaryValue;
        context.RequestRedraw();
        return true;
    }

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (button != ToolMouseButton.Left)
        {
            return;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        HatchEntity? hatch = FindTargetHatch(context.Document, worldPoint, context.WorldHitTolerance, _pattern, _spacing, _angleDegrees, context.Document.ActiveLayerName);
        if (hatch is null)
        {
            return;
        }

        context.CommitEntity(hatch);
        _hoveredBoundary = null;
        _hoveredAutoPolygon = null;
        _preview = null;
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        _lastActiveLayerName = context.Document.ActiveLayerName;
        UpdateHoverTarget(context.Document, worldPoint, context.WorldHitTolerance, _lastActiveLayerName);
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _preview is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _hoveredBoundary = null;
        _hoveredAutoPolygon = null;
        _preview = null;
        context.RequestRedraw();
    }

    private void RefreshPreview()
    {
        string layerName = _preview?.LayerName ?? _lastActiveLayerName;
        if (_hoveredAutoPolygon is { Count: >= 3 })
        {
            var auto = HatchEntity.FromPolygon(_hoveredAutoPolygon, _pattern, _spacing, _angleDegrees);
            auto.LayerName = layerName;
            _preview = auto;
        }
        else if (_hoveredBoundary is not null)
        {
            _preview = CreateHatchFromBoundary(_hoveredBoundary, _pattern, _spacing, _angleDegrees, layerName);
        }
        else
        {
            _preview = null;
        }
    }

    private void UpdateHoverTarget(CadDocument document, Point2D worldPoint, double worldTolerance, string layerName)
    {
        _hoveredBoundary = null;
        _hoveredAutoPolygon = null;
        _preview = null;

        // Pass 1: exact perimeter hit on closed entity (topmost first).
        for (int i = document.Entities.Count - 1; i >= 0; i--)
        {
            CadEntity entity = document.Entities[i];
            if (!document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            if (IsHatchableBoundary(entity, out double area) && area > 1e-6 && entity.HitTest(worldPoint, worldTolerance))
            {
                _hoveredBoundary = entity;
                _preview = CreateHatchFromBoundary(entity, _pattern, _spacing, _angleDegrees, layerName);
                return;
            }
        }

        // Pass 2: smallest-area enclosing closed entity vs auto-detected planar face between lines/walls.
        FindSmallestEnclosingCandidate(document, worldPoint, out CadEntity? bestEntity, out double bestArea);

        if (HatchBoundaryFinder.TryFindEnclosingPolygon(document, worldPoint, out List<Point2D> autoPoly))
        {
            double autoArea = GeometryMath.ComputePolygonArea(autoPoly);
            if (autoArea > 1e-6 && (bestEntity is null || autoArea < bestArea - 1e-6))
            {
                _hoveredAutoPolygon = autoPoly;
                var auto = HatchEntity.FromPolygon(autoPoly, _pattern, _spacing, _angleDegrees);
                auto.LayerName = layerName;
                _preview = auto;
                return;
            }
        }

        if (bestEntity is not null)
        {
            _hoveredBoundary = bestEntity;
            _preview = CreateHatchFromBoundary(bestEntity, _pattern, _spacing, _angleDegrees, layerName);
        }
    }

    public static HatchEntity? FindTargetHatch(
        CadDocument document,
        Point2D worldPoint,
        double worldTolerance,
        HatchPattern pattern,
        double spacing,
        double angleDegrees,
        string layerName)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Pass 1: exact perimeter hit.
        for (int i = document.Entities.Count - 1; i >= 0; i--)
        {
            CadEntity entity = document.Entities[i];
            if (!document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            if (IsHatchableBoundary(entity, out double area) && area > 1e-6 && entity.HitTest(worldPoint, worldTolerance))
            {
                return CreateHatchFromBoundary(entity, pattern, spacing, angleDegrees, layerName);
            }
        }

        // Pass 2: compare smallest closed entity with auto-detected planar face.
        FindSmallestEnclosingCandidate(document, worldPoint, out CadEntity? bestEntity, out double bestArea);

        if (HatchBoundaryFinder.TryFindEnclosingPolygon(document, worldPoint, out List<Point2D> autoPoly))
        {
            double autoArea = GeometryMath.ComputePolygonArea(autoPoly);
            if (autoArea > 1e-6 && (bestEntity is null || autoArea < bestArea - 1e-6))
            {
                var auto = HatchEntity.FromPolygon(autoPoly, pattern, spacing, angleDegrees);
                auto.LayerName = layerName;
                return auto;
            }
        }

        return bestEntity is not null
            ? CreateHatchFromBoundary(bestEntity, pattern, spacing, angleDegrees, layerName)
            : null;
    }

    /// <summary>
    /// Finds the best closed boundary entity for <paramref name="worldPoint"/>: checks perimeter hit topmost-first,
    /// then falls back to the smallest-area visible boundary enclosing the point.
    /// </summary>
    public static CadEntity? FindTargetBoundary(CadDocument document, Point2D worldPoint, double worldTolerance)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Pass 1: exact perimeter hit (topmost first).
        for (int i = document.Entities.Count - 1; i >= 0; i--)
        {
            CadEntity entity = document.Entities[i];
            if (!document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            if (IsHatchableBoundary(entity, out double area) && area > 1e-6 && entity.HitTest(worldPoint, worldTolerance))
            {
                return entity;
            }
        }

        FindSmallestEnclosingCandidate(document, worldPoint, out CadEntity? best, out _);
        return best;
    }

    private static void FindSmallestEnclosingCandidate(
        CadDocument document,
        Point2D worldPoint,
        out CadEntity? best,
        out double bestArea)
    {
        best = null;
        bestArea = double.PositiveInfinity;

        foreach (CadEntity entity in document.Entities)
        {
            if (!document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            if (!IsHatchableBoundary(entity, out double area) || area <= 1e-6)
            {
                continue;
            }

            bool contains = entity switch
            {
                RectangleEntity rect => rect.GetBoundingBox().Contains(worldPoint),
                PolylineEntity poly => GeometryMath.IsPointInPolygon(worldPoint, poly.Vertices),
                CircleEntity circle => worldPoint.DistanceTo(circle.Center) <= circle.Radius,
                _ => false
            };

            if (contains && area < bestArea)
            {
                best = entity;
                bestArea = area;
            }
        }
    }

    private static bool IsHatchableBoundary(CadEntity entity, out double area)
    {
        switch (entity)
        {
            case RectangleEntity rect:
                area = rect.Area;
                return true;
            case PolylineEntity poly when poly.IsClosed && poly.Vertices.Count >= 3:
                area = poly.Area;
                return true;
            case CircleEntity circle:
                area = circle.Area;
                return true;
            default:
                area = 0.0;
                return false;
        }
    }

    private static HatchEntity? CreateHatchFromBoundary(
        CadEntity boundary,
        HatchPattern pattern,
        double spacing,
        double angleDegrees,
        string layerName)
    {
        HatchEntity? hatch = boundary switch
        {
            RectangleEntity rect => HatchEntity.FromRectangle(rect, pattern, spacing, angleDegrees),
            PolylineEntity poly when poly.IsClosed && poly.Vertices.Count >= 3 => HatchEntity.FromClosedPolyline(poly, pattern, spacing, angleDegrees),
            CircleEntity circle => HatchEntity.FromCircle(circle, pattern, spacing, angleDegrees),
            _ => null
        };

        if (hatch is not null)
        {
            hatch.LayerName = layerName;
        }

        return hatch;
    }
}
