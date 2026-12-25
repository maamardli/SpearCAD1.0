using System.Windows.Input;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive single-click Hatch tool: hover previews the pattern inside the smallest enclosing
/// Rectangle, closed Polyline, or Circle boundary, and clicking commits a reversible <see cref="HatchEntity"/>
/// on the active layer (ideal for Poteaux columns and hatched walls).
/// </summary>
public sealed class HatchTool : IDrawingTool
{
    private HatchPattern _pattern = HatchPattern.Solid;
    private double _spacing = 0.15;
    private CadEntity? _hoveredBoundary;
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

        CadEntity? target = FindTargetBoundary(context.Document, worldPoint, context.WorldHitTolerance);
        if (target is null)
        {
            return;
        }

        HatchEntity? hatch = CreateHatchFromBoundary(target, _pattern, _spacing, context.Document.ActiveLayerName);
        if (hatch is null)
        {
            return;
        }

        context.CommitEntity(hatch);
        _hoveredBoundary = null;
        _preview = null;
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        _lastActiveLayerName = context.Document.ActiveLayerName;
        _hoveredBoundary = FindTargetBoundary(context.Document, worldPoint, context.WorldHitTolerance);
        _preview = _hoveredBoundary is not null
            ? CreateHatchFromBoundary(_hoveredBoundary, _pattern, _spacing, _lastActiveLayerName)
            : null;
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
        _preview = null;
        context.RequestRedraw();
    }

    private void RefreshPreview()
    {
        if (_hoveredBoundary is not null)
        {
            _preview = CreateHatchFromBoundary(_hoveredBoundary, _pattern, _spacing, _preview?.LayerName ?? _lastActiveLayerName);
        }
        else
        {
            _preview = null;
        }
    }

    /// <summary>
    /// Finds the best closed boundary for <paramref name="worldPoint"/>: checks perimeter hit topmost-first,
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

        // Pass 2: smallest-area enclosing boundary (so nested columns inside rooms win).
        CadEntity? best = null;
        double bestArea = double.PositiveInfinity;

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

        return best;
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
        string layerName)
    {
        HatchEntity? hatch = boundary switch
        {
            RectangleEntity rect => HatchEntity.FromRectangle(rect, pattern, spacing),
            PolylineEntity poly when poly.IsClosed && poly.Vertices.Count >= 3 => HatchEntity.FromClosedPolyline(poly, pattern, spacing),
            CircleEntity circle => HatchEntity.FromCircle(circle, pattern, spacing),
            _ => null
        };

        if (hatch is not null)
        {
            hatch.LayerName = layerName;
        }

        return hatch;
    }
}
