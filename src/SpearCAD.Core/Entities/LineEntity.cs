using System.Text.Json.Serialization;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Entities;

/// <summary>
/// A straight line segment between <see cref="Start"/> and <see cref="End"/> in meters.
/// </summary>
public sealed class LineEntity : CadEntity
{
    public Point2D Start { get; set; }
    public Point2D End { get; set; }

    public LineEntity()
    {
    }

    public LineEntity(Point2D start, Point2D end)
    {
        Start = start;
        End = end;
    }

    [JsonIgnore]
    public double Length => Start.DistanceTo(End);

    [JsonIgnore]
    public Point2D Midpoint => Start.MidpointTo(End);

    public override BoundingBox2D GetBoundingBox() => BoundingBox2D.FromPoints(Start, End);

    public override bool HitTest(Point2D worldPoint, double worldTolerance) =>
        GeometryMath.DistancePointToSegment(worldPoint, Start, End) <= worldTolerance;

    public override IReadOnlyList<Point2D> GetGripPoints() => [Start, End, Midpoint];

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        switch (gripIndex)
        {
            case 0:
                Start = newPosition;
                break;
            case 1:
                End = newPosition;
                break;
            case 2:
                Vector2D delta = newPosition - Midpoint;
                Start += delta;
                End += delta;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }
    }

    public override CadEntity Clone()
    {
        var copy = new LineEntity(Start, End);
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not LineEntity other)
        {
            throw new ArgumentException("Source entity must be a LineEntity.", nameof(source));
        }

        Start = other.Start;
        End = other.End;
        CopyMetadataFrom(other);
    }
}
