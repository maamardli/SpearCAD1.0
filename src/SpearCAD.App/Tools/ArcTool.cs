using System.Windows.Input;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Three-click Center → Start Point → End Angle arc tool (well suited for architectural door swings).
/// </summary>
public sealed class ArcTool : IDrawingTool
{
    private Point2D? _center;
    private double? _radius;
    private double? _startAngle;
    private Point2D? _hoverPoint;
    private ArcEntity? _preview;

    public string ToolId => "Arc";
    public string NameKey => "Tool_Arc";

    public string StatusPromptKey => (_center, _startAngle) switch
    {
        (null, _) => "Prompt_Arc_Center",
        (_, null) => "Prompt_Arc_Start",
        _ => "Prompt_Arc_End"
    };

    public Point2D? BasePoint => _center;
    public CadEntity? PreviewEntity => _preview;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides
    {
        get
        {
            if (_center is not Point2D c || _hoverPoint is not Point2D h)
            {
                return [];
            }

            if (_radius is double r && _startAngle is double sa)
            {
                Point2D startPt = c + Vector2D.FromAngle(sa, r);
                double endAngle = (h - c).Angle;
                Point2D endPt = c + Vector2D.FromAngle(endAngle, r);
                return [(c, startPt), (c, endPt)];
            }

            return [(c, h)];
        }
    }

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        if (_center is null)
        {
            _center = worldPoint;
            _hoverPoint = worldPoint;
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (_startAngle is null)
        {
            Vector2D radial = worldPoint - _center.Value;
            if (radial.Length <= 1e-6)
            {
                return;
            }

            _radius = radial.Length;
            _startAngle = GeometryMath.NormalizeAngle(radial.Angle);
            _hoverPoint = worldPoint;
            _preview = new ArcEntity(_center.Value, _radius.Value, _startAngle.Value, Math.PI * 0.5);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        double sweep = ComputeCounterClockwiseSweep(_startAngle.Value, (worldPoint - _center.Value).Angle);
        if (sweep > 1e-5 && _radius is double radius)
        {
            var entity = new ArcEntity(_center.Value, radius, _startAngle.Value, sweep)
            {
                LayerName = context.Document.ActiveLayerName
            };
            context.CommitEntity(entity);
        }

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_center is null)
        {
            return;
        }

        _hoverPoint = worldPoint;

        if (_radius is double r && _startAngle is double sa)
        {
            Vector2D v = worldPoint - _center.Value;
            if (v.Length > 1e-6)
            {
                double sweep = ComputeCounterClockwiseSweep(sa, v.Angle);
                _preview = new ArcEntity(_center.Value, r, sa, sweep);
            }
        }

        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _center is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void Reset()
    {
        _center = null;
        _radius = null;
        _startAngle = null;
        _hoverPoint = null;
        _preview = null;
    }

    private static double ComputeCounterClockwiseSweep(double startAngle, double endAngle)
    {
        double sweep = GeometryMath.NormalizeAngle(endAngle - startAngle);
        return sweep < 1e-5 ? GeometryMath.TwoPi : sweep;
    }
}
