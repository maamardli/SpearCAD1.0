using SpearCAD.Core.Geometry;
using System.Text.Json.Serialization;

namespace SpearCAD.Core.Entities;

/// <summary>
/// A connected sequence of line segments, optionally closed back to the first vertex.
/// </summary>
public sealed class PolylineEntity : CadEntity
{
    public List<Point2D> Vertices { get; set; } = [];
    public bool IsClosed { get; set; }

    public PolylineEntity()
    {
    }

    public PolylineEntity(IEnumerable<Point2D> vertices, bool isClosed = false)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        Vertices = [.. vertices];
        IsClosed = isClosed;
    }

    [JsonIgnore]
    public int SegmentCount => Vertices.Count switch
    {
        < 2 => 0,
        _ when IsClosed && Vertices.Count >= 3 => Vertices.Count,
        _ => Vertices.Count - 1
    };

    [JsonIgnore]
    public double TotalLength
    {
        get
        {
            if (Vertices.Count < 2)
            {
                return 0.0;
            }

            double total = 0.0;
            for (int i = 0; i < Vertices.Count - 1; i++)
            {
                total += Vertices[i].DistanceTo(Vertices[i + 1]);
            }

            if (IsClosed && Vertices.Count >= 3)
            {
                total += Vertices[^1].DistanceTo(Vertices[0]);
            }

            return total;
        }
    }

    [JsonIgnore]
    public double Area => IsClosed && Vertices.Count >= 3
        ? GeometryMath.ComputePolygonArea(Vertices)
        : 0.0;

    [JsonIgnore]
    public Point2D? Centroid => IsClosed && Vertices.Count >= 3
        ? GeometryMath.ComputePolygonCentroid(Vertices)
        : null;

    public override BoundingBox2D GetBoundingBox() => BoundingBox2D.FromPoints(Vertices);

    public override bool HitTest(Point2D worldPoint, double worldTolerance)
    {
        if (Vertices.Count == 0)
        {
            return false;
        }

        if (Vertices.Count == 1)
        {
            return worldPoint.DistanceTo(Vertices[0]) <= worldTolerance;
        }

        for (int i = 0; i < Vertices.Count - 1; i++)
        {
            if (GeometryMath.DistancePointToSegment(worldPoint, Vertices[i], Vertices[i + 1]) <= worldTolerance)
            {
                return true;
            }
        }

        return IsClosed &&
               Vertices.Count >= 3 &&
               GeometryMath.DistancePointToSegment(worldPoint, Vertices[^1], Vertices[0]) <= worldTolerance;
    }

    public override IReadOnlyList<Point2D> GetGripPoints() => Vertices.AsReadOnly();

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        if (gripIndex < 0 || gripIndex >= Vertices.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }

        Vertices[gripIndex] = newPosition;
    }

    public override CadEntity Clone()
    {
        var copy = new PolylineEntity(Vertices, IsClosed);
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not PolylineEntity other)
        {
            throw new ArgumentException("Source entity must be a PolylineEntity.", nameof(source));
        }

        Vertices = [.. other.Vertices];
        IsClosed = other.IsClosed;
        CopyMetadataFrom(other);
    }
}
