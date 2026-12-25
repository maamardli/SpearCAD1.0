using System.Text.Json.Serialization;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Entities;

/// <summary>
/// A 2D circle defined by <see cref="Center"/> and <see cref="Radius"/> in meters.
/// </summary>
public sealed class CircleEntity : CadEntity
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

    public CircleEntity()
    {
    }

    public CircleEntity(Point2D center, double radius)
    {
        Center = center;
        Radius = radius;
    }

    [JsonIgnore]
    public double Diameter => Radius * 2.0;

    [JsonIgnore]
    public double Circumference => GeometryMath.TwoPi * Radius;

    [JsonIgnore]
    public double Area => Math.PI * Radius * Radius;

    [JsonIgnore]
    public Point2D Centroid => Center;

    public override BoundingBox2D GetBoundingBox() =>
        new(Center.X - Radius, Center.Y - Radius, Center.X + Radius, Center.Y + Radius);

    public override bool HitTest(Point2D worldPoint, double worldTolerance) =>
        Math.Abs(worldPoint.DistanceTo(Center) - Radius) <= worldTolerance;

    public override IReadOnlyList<Point2D> GetGripPoints() =>
    [
        Center,
        new Point2D(Center.X + Radius, Center.Y), // East
        new Point2D(Center.X, Center.Y + Radius), // North
        new Point2D(Center.X - Radius, Center.Y), // West
        new Point2D(Center.X, Center.Y - Radius)  // South
    ];

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        switch (gripIndex)
        {
            case 0:
                Center = newPosition;
                break;
            case 1:
            case 2:
            case 3:
            case 4:
                Radius = Math.Max(1e-6, newPosition.DistanceTo(Center));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }
    }

    public override CadEntity Clone()
    {
        var copy = new CircleEntity(Center, Radius);
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not CircleEntity other)
        {
            throw new ArgumentException("Source entity must be a CircleEntity.", nameof(source));
        }

        Center = other.Center;
        Radius = other.Radius;
        CopyMetadataFrom(other);
    }
}
