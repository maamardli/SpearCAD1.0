using SpearCAD.Core.Geometry;
using System.Text.Json.Serialization;

namespace SpearCAD.Core.Entities;

/// <summary>
/// A circular arc defined by <see cref="Center"/>, <see cref="Radius"/>,
/// <see cref="StartAngle"/> (radians CCW from +X), and signed <see cref="SweepAngle"/>
/// (positive = counter-clockwise, negative = clockwise).
/// </summary>
public sealed class ArcEntity : CadEntity
{
    private double _radius;

    public Point2D Center { get; set; }

    public double Radius
    {
        get => _radius;
        set
        {
            if (double.IsFinite(value))
            {
                _radius = Math.Max(0.0, value);
            }
        }
    }

    public double StartAngle { get; set; }
    public double SweepAngle { get; set; }

    public ArcEntity()
    {
    }

    public ArcEntity(Point2D center, double radius, double startAngle, double sweepAngle)
    {
        Center = center;
        Radius = radius;
        StartAngle = startAngle;
        SweepAngle = sweepAngle;
    }

    [JsonIgnore]
    public double EndAngle => StartAngle + SweepAngle;

    [JsonIgnore]
    public Point2D StartPoint => PointAtAngle(StartAngle);

    [JsonIgnore]
    public Point2D MidPoint => PointAtAngle(StartAngle + SweepAngle * 0.5);

    [JsonIgnore]
    public Point2D EndPoint => PointAtAngle(EndAngle);

    [JsonIgnore]
    public double ArcLength => Radius * Math.Min(Math.Abs(SweepAngle), GeometryMath.TwoPi);

    public Point2D PointAtAngle(double angleRadians) =>
        Center + Vector2D.FromAngle(angleRadians, Radius);

    public override BoundingBox2D GetBoundingBox()
    {
        BoundingBox2D box = BoundingBox2D.FromPoints(StartPoint, EndPoint);

        // Check whether the arc passes through any cardinal extrema (0°, 90°, 180°, 270°).
        ReadOnlySpan<double> cardinals = [0.0, Math.PI * 0.5, Math.PI, Math.PI * 1.5];
        foreach (double angle in cardinals)
        {
            if (GeometryMath.IsAngleWithinSweep(angle, StartAngle, SweepAngle))
            {
                box = box.Union(PointAtAngle(angle));
            }
        }

        return box;
    }

    public override bool HitTest(Point2D worldPoint, double worldTolerance)
    {
        Vector2D offset = worldPoint - Center;
        double dist = offset.Length;

        if (dist > 1e-12 &&
            GeometryMath.IsAngleWithinSweep(offset.Angle, StartAngle, SweepAngle) &&
            Math.Abs(dist - Radius) <= worldTolerance)
        {
            return true;
        }

        return worldPoint.DistanceTo(StartPoint) <= worldTolerance ||
               worldPoint.DistanceTo(EndPoint) <= worldTolerance;
    }

    public override IReadOnlyList<Point2D> GetGripPoints() =>
        [StartPoint, MidPoint, EndPoint];

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        switch (gripIndex)
        {
            case 0: // Adjust StartAngle while preserving EndAngle and sweep direction
                {
                    Vector2D v = newPosition - Center;
                    if (v.Length <= 1e-9) return;

                    double endAngle = EndAngle;
                    double newStart = GeometryMath.NormalizeAngle(v.Angle);
                    bool wasClockwise = SweepAngle < 0.0;

                    double newSweep = wasClockwise
                        ? -GeometryMath.NormalizeAngle(newStart - endAngle)
                        : GeometryMath.NormalizeAngle(endAngle - newStart);

                    if (Math.Abs(newSweep) < 1e-4)
                    {
                        return;
                    }

                    StartAngle = newStart;
                    SweepAngle = newSweep;
                    break;
                }

            case 1: // Midpoint grip updates Radius
                Radius = Math.Max(1e-6, newPosition.DistanceTo(Center));
                break;

            case 2: // EndPoint grip updates SweepAngle while preserving sweep direction
                {
                    Vector2D v = newPosition - Center;
                    if (v.Length <= 1e-9) return;

                    double newEnd = GeometryMath.NormalizeAngle(v.Angle);
                    double normStart = GeometryMath.NormalizeAngle(StartAngle);
                    bool wasClockwise = SweepAngle < 0.0;

                    double newSweep = wasClockwise
                        ? -GeometryMath.NormalizeAngle(normStart - newEnd)
                        : GeometryMath.NormalizeAngle(newEnd - normStart);

                    if (Math.Abs(newSweep) < 1e-4)
                    {
                        return;
                    }

                    SweepAngle = newSweep;
                    break;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }
    }

    public override CadEntity Clone()
    {
        var copy = new ArcEntity(Center, Radius, StartAngle, SweepAngle);
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not ArcEntity other)
        {
            throw new ArgumentException("Source entity must be an ArcEntity.", nameof(source));
        }

        Center = other.Center;
        Radius = other.Radius;
        StartAngle = other.StartAngle;
        SweepAngle = other.SweepAngle;
        CopyMetadataFrom(other);
    }
}
