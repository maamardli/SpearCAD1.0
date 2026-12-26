using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

public enum ArcCreationMode
{
    CenterStartEnd,
    ThreePoint
}

/// <summary>
/// Interactive Arc tool supporting:
/// - Center → Start → End with bidirectional Flip Direction (Tab) for CCW/CW door swings
/// - 3-Point Arc (Start → Point on Arc → End) solving the unique circumcircle
/// </summary>
public sealed class ArcTool : IDrawingTool
{
    private ArcCreationMode _mode = ArcCreationMode.CenterStartEnd;
    private bool _isClockwise;

    // Center-Start-End state
    private Point2D? _center;
    private double? _radius;
    private double? _startAngle;

    // Three-Point state
    private Point2D? _point1;
    private Point2D? _point2;

    private Point2D? _hoverPoint;
    private ArcEntity? _preview;

    public string ToolId => "Arc";
    public string NameKey => "Tool_Arc";

    public ArcCreationMode Mode
    {
        get => _mode;
        set
        {
            if (_mode != value)
            {
                _mode = value;
                Reset();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool IsClockwise
    {
        get => _isClockwise;
        set
        {
            if (_isClockwise != value)
            {
                _isClockwise = value;
                RefreshPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? OptionsChanged;

    public string StatusPromptKey => _mode == ArcCreationMode.ThreePoint
        ? (_point1, _point2) switch
        {
            (null, _) => "Prompt_Arc_3Pt_Start",
            (_, null) => "Prompt_Arc_3Pt_Through",
            _ => "Prompt_Arc_3Pt_End"
        }
        : (_center, _startAngle) switch
        {
            (null, _) => "Prompt_Arc_Center",
            (_, null) => "Prompt_Arc_Start",
            _ => "Prompt_Arc_End"
        };

    public Point2D? BasePoint => _mode == ArcCreationMode.ThreePoint
        ? (_point2 ?? _point1)
        : _center;

    public bool HasActiveOperation => _center is not null || _point1 is not null;

    public CadEntity? PreviewEntity => _preview;

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_mode != ArcCreationMode.CenterStartEnd || _hoverPoint is not Point2D hover)
        {
            return null;
        }

        if (_center is Point2D c && _startAngle is null)
        {
            return new DynamicInputInfo(DynamicInputMode.CircleRadius, c.DistanceTo(hover));
        }

        if (_center is Point2D c2 && _radius is not null && _startAngle is double sa)
        {
            double sweepDeg = Math.Abs(GeometryMath.RadiansToDegrees(ComputeSweep(sa, (hover - c2).Angle, _isClockwise)));
            return new DynamicInputInfo(DynamicInputMode.Angle, sweepDeg);
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_mode != ArcCreationMode.CenterStartEnd || !double.IsFinite(primaryValue))
        {
            return false;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return false;
        }

        // Stage 1: numeric radius fixes start point along current cursor direction.
        if (_center is Point2D c && _startAngle is null)
        {
            if (primaryValue <= 1e-6)
            {
                return false;
            }

            Vector2D dir = _hoverPoint is Point2D hp && (hp - c).Length > 1e-9
                ? (hp - c).Normalized()
                : Vector2D.UnitX;

            _radius = primaryValue;
            _startAngle = GeometryMath.NormalizeAngle(dir.Angle);
            double initialSweep = _isClockwise ? -Math.PI * 0.5 : Math.PI * 0.5;
            _preview = new ArcEntity(c, primaryValue, _startAngle.Value, initialSweep);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return true;
        }

        // Stage 2: numeric sweep angle in degrees (positive respects Tab flip; negative uses explicit CW).
        if (_center is Point2D c2 && _radius is double r && _startAngle is double sa)
        {
            if (Math.Abs(primaryValue) <= 1e-4 || Math.Abs(primaryValue) >= 360.0)
            {
                return false;
            }

            double rad = GeometryMath.DegreesToRadians(primaryValue);
            double sweep = primaryValue > 0.0
                ? (_isClockwise ? -rad : rad)
                : rad;

            var entity = new ArcEntity(c2, r, sa, sweep)
            {
                LayerName = context.Document.ActiveLayerName
            };
            context.CommitEntity(entity);

            Reset();
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return true;
        }

        return false;
    }

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides
    {
        get
        {
            if (_mode == ArcCreationMode.ThreePoint)
            {
                if (_point1 is Point2D p1 && _hoverPoint is Point2D hp)
                {
                    return _point2 is Point2D p2
                        ? [(p1, p2), (p2, hp)]
                        : [(p1, hp)];
                }

                return [];
            }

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

        if (_mode == ArcCreationMode.ThreePoint)
        {
            HandleThreePointClick(worldPoint, context);
            return;
        }

        HandleCenterStartEndClick(worldPoint, context);
    }

    private void HandleCenterStartEndClick(Point2D worldPoint, ToolContext context)
    {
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
            double initialSweep = _isClockwise ? -Math.PI * 0.5 : Math.PI * 0.5;
            _preview = new ArcEntity(_center.Value, _radius.Value, _startAngle.Value, initialSweep);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        Vector2D endVec = worldPoint - _center.Value;
        if (endVec.Length <= 1e-6)
        {
            return;
        }

        double rawDelta = GeometryMath.NormalizeAngle(_isClockwise
            ? _startAngle.Value - endVec.Angle
            : endVec.Angle - _startAngle.Value);
        if (rawDelta <= 1e-4 || GeometryMath.TwoPi - rawDelta <= 1e-4)
        {
            return;
        }

        double sweep = ComputeSweep(_startAngle.Value, endVec.Angle, _isClockwise);
        if (Math.Abs(sweep) > 1e-5 && _radius is double radius)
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

    private void HandleThreePointClick(Point2D worldPoint, ToolContext context)
    {
        if (_point1 is null)
        {
            _point1 = worldPoint;
            _hoverPoint = worldPoint;
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (_point2 is null)
        {
            if (_point1.Value.DistanceTo(worldPoint) <= 1e-6)
            {
                return;
            }

            _point2 = worldPoint;
            _hoverPoint = worldPoint;
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (!GeometryMath.TryComputeArcFromThreePoints(
                _point1.Value, _point2.Value, worldPoint,
                out Point2D center, out double radius, out double startAngle, out double sweepAngle))
        {
            // Keep points 1 and 2 so the student can pick a non-collinear third point.
            return;
        }

        var entity = new ArcEntity(center, radius, startAngle, sweepAngle)
        {
            LayerName = context.Document.ActiveLayerName
        };
        context.CommitEntity(entity);

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_mode == ArcCreationMode.ThreePoint ? _point1 is null : _center is null)
        {
            return;
        }

        _hoverPoint = worldPoint;
        RefreshPreview();
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Tab && _mode == ArcCreationMode.CenterStartEnd)
        {
            IsClockwise = !IsClockwise;
            context.RequestRedraw();
            return true;
        }

        if (key == Key.Escape && (_center is not null || _point1 is not null))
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

    private void RefreshPreview()
    {
        if (_hoverPoint is not Point2D hover)
        {
            _preview = null;
            return;
        }

        if (_mode == ArcCreationMode.ThreePoint)
        {
            if (_point1 is Point2D p1 && _point2 is Point2D p2 &&
                GeometryMath.TryComputeArcFromThreePoints(
                    p1, p2, hover,
                    out Point2D center, out double radius, out double startAngle, out double sweepAngle))
            {
                _preview = new ArcEntity(center, radius, startAngle, sweepAngle);
            }
            else
            {
                _preview = null;
            }
            return;
        }

        if (_center is Point2D c && _radius is double r && _startAngle is double sa)
        {
            Vector2D v = hover - c;
            if (v.Length > 1e-6)
            {
                double sweep = ComputeSweep(sa, v.Angle, _isClockwise);
                _preview = new ArcEntity(c, r, sa, sweep);
            }
        }
    }

    private void Reset()
    {
        _center = null;
        _radius = null;
        _startAngle = null;
        _point1 = null;
        _point2 = null;
        _hoverPoint = null;
        _preview = null;
    }

    private static double ComputeSweep(double startAngle, double endAngle, bool clockwise)
    {
        if (clockwise)
        {
            double cw = GeometryMath.NormalizeAngle(startAngle - endAngle);
            return cw < 1e-5 ? -GeometryMath.TwoPi : -cw;
        }

        double ccw = GeometryMath.NormalizeAngle(endAngle - startAngle);
        return ccw < 1e-5 ? GeometryMath.TwoPi : ccw;
    }
}
