using SpearCAD.Core.Geometry;
using System.Text.Json.Serialization;

namespace SpearCAD.Core.Entities;

/// <summary>
/// Supported architectural and NF P 02-001 civil engineering hatch fill patterns.
/// </summary>
public enum HatchPattern
{
    Solid,
    Diagonal45,
    CrossGrid,
    ReinforcedConcrete, // NF P 02-001 Béton armé
    PlainConcrete,      // NF P 02-001 Gros béton / Béton de propreté
    Brick,              // NF P 02-001 Brique / Maçonnerie
    Earth,              // NF P 02-001 Terre / Remblai
    Insulation          // NF P 02-001 Isolation thermique
}

/// <summary>
/// Represents a hatched region defined either by a closed polygon boundary or a circular boundary,
/// supporting Solid, 45° diagonal, and cross-grid patterns in world meters.
/// </summary>
public sealed class HatchEntity : CadEntity
{
    private double _circleRadius;
    private double _patternSpacing = 0.15;

    public List<Point2D> BoundaryVertices { get; set; } = [];
    public Point2D? CircleCenter { get; set; }

    public double CircleRadius
    {
        get => _circleRadius;
        set
        {
            if (double.IsFinite(value))
            {
                _circleRadius = Math.Max(0.0, value);
            }
        }
    }

    public HatchPattern Pattern { get; set; } = HatchPattern.Solid;

    public double PatternSpacing
    {
        get => _patternSpacing;
        set
        {
            if (double.IsFinite(value))
            {
                _patternSpacing = Math.Max(0.01, value);
            }
        }
    }

    /// <summary>
    /// Additive pattern rotation offset in degrees (Diagonal45 draws at 45° + offset;
    /// CrossGrid draws at 0° + offset and 90° + offset).
    /// </summary>
    public double PatternAngleDegrees { get; set; }

    public HatchEntity()
    {
    }

    public HatchEntity(
        IEnumerable<Point2D> boundaryVertices,
        HatchPattern pattern = HatchPattern.Solid,
        double patternSpacing = 0.15,
        double patternAngleDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(boundaryVertices);
        BoundaryVertices = [.. boundaryVertices];
        Pattern = pattern;
        PatternSpacing = patternSpacing;
        PatternAngleDegrees = patternAngleDegrees;
    }

    public HatchEntity(
        Point2D circleCenter,
        double circleRadius,
        HatchPattern pattern = HatchPattern.Solid,
        double patternSpacing = 0.15,
        double patternAngleDegrees = 0.0)
    {
        CircleCenter = circleCenter;
        CircleRadius = circleRadius;
        Pattern = pattern;
        PatternSpacing = patternSpacing;
        PatternAngleDegrees = patternAngleDegrees;
    }

    public static HatchEntity FromRectangle(
        RectangleEntity rectangle,
        HatchPattern pattern = HatchPattern.Solid,
        double patternSpacing = 0.15,
        double patternAngleDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(rectangle);
        return new HatchEntity(
            [rectangle.BottomLeft, rectangle.BottomRight, rectangle.TopRight, rectangle.TopLeft],
            pattern,
            patternSpacing,
            patternAngleDegrees);
    }

    public static HatchEntity FromClosedPolyline(
        PolylineEntity polyline,
        HatchPattern pattern = HatchPattern.Solid,
        double patternSpacing = 0.15,
        double patternAngleDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(polyline);
        if (!polyline.IsClosed || polyline.Vertices.Count < 3)
        {
            throw new ArgumentException("Polyline must be closed with at least 3 vertices to create a hatch.", nameof(polyline));
        }

        return new HatchEntity(polyline.Vertices, pattern, patternSpacing, patternAngleDegrees);
    }

    public static HatchEntity FromCircle(
        CircleEntity circle,
        HatchPattern pattern = HatchPattern.Solid,
        double patternSpacing = 0.15,
        double patternAngleDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(circle);
        return new HatchEntity(circle.Center, circle.Radius, pattern, patternSpacing, patternAngleDegrees);
    }

    public static HatchEntity FromPolygon(
        IReadOnlyList<Point2D> vertices,
        HatchPattern pattern = HatchPattern.Solid,
        double patternSpacing = 0.15,
        double patternAngleDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        if (vertices.Count < 3)
        {
            throw new ArgumentException("Polygon must contain at least 3 vertices.", nameof(vertices));
        }

        return new HatchEntity(vertices, pattern, patternSpacing, patternAngleDegrees);
    }

    [JsonIgnore]
    public bool IsCircular => CircleCenter.HasValue && CircleRadius > 1e-9;

    [JsonIgnore]
    public double Area => IsCircular
        ? Math.PI * CircleRadius * CircleRadius
        : GeometryMath.ComputePolygonArea(BoundaryVertices);

    [JsonIgnore]
    public Point2D Centroid => IsCircular
        ? CircleCenter!.Value
        : GeometryMath.ComputePolygonCentroid(BoundaryVertices);

    public override BoundingBox2D GetBoundingBox()
    {
        if (IsCircular)
        {
            Point2D c = CircleCenter!.Value;
            return new BoundingBox2D(c.X - CircleRadius, c.Y - CircleRadius, c.X + CircleRadius, c.Y + CircleRadius);
        }

        return BoundingBox2D.FromPoints(BoundaryVertices);
    }

    public override bool HitTest(Point2D worldPoint, double worldTolerance)
    {
        if (IsCircular)
        {
            return worldPoint.DistanceTo(CircleCenter!.Value) <= CircleRadius + worldTolerance;
        }

        if (BoundaryVertices.Count < 3)
        {
            return false;
        }

        if (GeometryMath.IsPointInPolygon(worldPoint, BoundaryVertices))
        {
            return true;
        }

        for (int i = 0; i < BoundaryVertices.Count; i++)
        {
            Point2D a = BoundaryVertices[i];
            Point2D b = BoundaryVertices[(i + 1) % BoundaryVertices.Count];
            if (GeometryMath.DistancePointToSegment(worldPoint, a, b) <= worldTolerance)
            {
                return true;
            }
        }

        return false;
    }

    public override IReadOnlyList<Point2D> GetGripPoints()
    {
        if (IsCircular)
        {
            Point2D c = CircleCenter!.Value;
            return
            [
                c,
                new Point2D(c.X + CircleRadius, c.Y), // East
                new Point2D(c.X, c.Y + CircleRadius), // North
                new Point2D(c.X - CircleRadius, c.Y), // West
                new Point2D(c.X, c.Y - CircleRadius)  // South
            ];
        }

        if (BoundaryVertices.Count == 0)
        {
            return [];
        }

        var grips = new List<Point2D>(BoundaryVertices.Count + 1);
        grips.AddRange(BoundaryVertices);
        grips.Add(Centroid);
        return grips;
    }

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        if (IsCircular)
        {
            Point2D c = CircleCenter!.Value;
            switch (gripIndex)
            {
                case 0:
                    CircleCenter = newPosition;
                    break;
                case 1:
                case 2:
                case 3:
                case 4:
                    CircleRadius = Math.Max(1e-6, newPosition.DistanceTo(c));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(gripIndex));
            }
            return;
        }

        if (gripIndex < 0 || gripIndex > BoundaryVertices.Count || BoundaryVertices.Count == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }

        if (gripIndex == BoundaryVertices.Count)
        {
            Vector2D delta = newPosition - Centroid;
            for (int i = 0; i < BoundaryVertices.Count; i++)
            {
                BoundaryVertices[i] += delta;
            }
            return;
        }

        BoundaryVertices[gripIndex] = newPosition;
    }

    public override CadEntity Clone()
    {
        var copy = new HatchEntity
        {
            BoundaryVertices = [.. BoundaryVertices],
            CircleCenter = CircleCenter,
            CircleRadius = CircleRadius,
            Pattern = Pattern,
            PatternSpacing = PatternSpacing,
            PatternAngleDegrees = PatternAngleDegrees
        };
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not HatchEntity other)
        {
            throw new ArgumentException("Source entity must be a HatchEntity.", nameof(source));
        }

        BoundaryVertices = [.. other.BoundaryVertices];
        CircleCenter = other.CircleCenter;
        CircleRadius = other.CircleRadius;
        Pattern = other.Pattern;
        PatternSpacing = other.PatternSpacing;
        PatternAngleDegrees = other.PatternAngleDegrees;
        CopyMetadataFrom(other);
    }
}
