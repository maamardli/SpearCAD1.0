using SpearCAD.Core.Geometry;
using System.Text.Json.Serialization;

namespace SpearCAD.Core.Entities;

/// <summary>
/// Axis-aligned rectangle preserving corner, width, and height editability.
/// <see cref="Corner"/> represents the bottom-left vertex in Cartesian Y-up coordinates.
/// </summary>
public sealed class RectangleEntity : CadEntity
{
    private double _width;
    private double _height;

    public Point2D Corner { get; set; }

    public double Width
    {
        get => _width;
        set
        {
            if (double.IsFinite(value))
            {
                _width = Math.Max(0.0, value);
            }
        }
    }

    public double Height
    {
        get => _height;
        set
        {
            if (double.IsFinite(value))
            {
                _height = Math.Max(0.0, value);
            }
        }
    }

    public RectangleEntity()
    {
    }

    public RectangleEntity(Point2D corner, double width, double height)
    {
        Corner = corner;
        Width = width;
        Height = height;
    }

    /// <summary>
    /// Creates a normalized rectangle from any two opposite diagonal corners.
    /// </summary>
    public static RectangleEntity FromOppositeCorners(Point2D first, Point2D second)
    {
        double minX = Math.Min(first.X, second.X);
        double minY = Math.Min(first.Y, second.Y);
        double width = Math.Abs(second.X - first.X);
        double height = Math.Abs(second.Y - first.Y);
        return new RectangleEntity(new Point2D(minX, minY), width, height);
    }

    [JsonIgnore]
    public Point2D BottomLeft => Corner;

    [JsonIgnore]
    public Point2D BottomRight => new(Corner.X + Width, Corner.Y);

    [JsonIgnore]
    public Point2D TopRight => new(Corner.X + Width, Corner.Y + Height);

    [JsonIgnore]
    public Point2D TopLeft => new(Corner.X, Corner.Y + Height);

    [JsonIgnore]
    public Point2D Center => new(Corner.X + Width * 0.5, Corner.Y + Height * 0.5);

    [JsonIgnore]
    public double Area => Width * Height;

    [JsonIgnore]
    public Point2D Centroid => Center;

    public override BoundingBox2D GetBoundingBox() =>
        new(Corner.X, Corner.Y, Corner.X + Width, Corner.Y + Height);

    public override bool HitTest(Point2D worldPoint, double worldTolerance)
    {
        Point2D bl = BottomLeft;
        Point2D br = BottomRight;
        Point2D tr = TopRight;
        Point2D tl = TopLeft;

        return GeometryMath.DistancePointToSegment(worldPoint, bl, br) <= worldTolerance ||
               GeometryMath.DistancePointToSegment(worldPoint, br, tr) <= worldTolerance ||
               GeometryMath.DistancePointToSegment(worldPoint, tr, tl) <= worldTolerance ||
               GeometryMath.DistancePointToSegment(worldPoint, tl, bl) <= worldTolerance;
    }

    public override IReadOnlyList<Point2D> GetGripPoints() =>
        [BottomLeft, BottomRight, TopRight, TopLeft];

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        switch (gripIndex)
        {
            case 0: // Dragging BottomLeft anchors TopRight
                SetFromOppositeCorners(newPosition, TopRight);
                break;
            case 1: // Dragging BottomRight anchors TopLeft
                SetFromOppositeCorners(newPosition, TopLeft);
                break;
            case 2: // Dragging TopRight anchors BottomLeft
                SetFromOppositeCorners(newPosition, BottomLeft);
                break;
            case 3: // Dragging TopLeft anchors BottomRight
                SetFromOppositeCorners(newPosition, BottomRight);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }
    }

    private void SetFromOppositeCorners(Point2D moved, Point2D anchor)
    {
        Corner = new Point2D(Math.Min(moved.X, anchor.X), Math.Min(moved.Y, anchor.Y));
        Width = Math.Abs(moved.X - anchor.X);
        Height = Math.Abs(moved.Y - anchor.Y);
    }

    public override CadEntity Clone()
    {
        var copy = new RectangleEntity(Corner, Width, Height);
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not RectangleEntity other)
        {
            throw new ArgumentException("Source entity must be a RectangleEntity.", nameof(source));
        }

        Corner = other.Corner;
        Width = other.Width;
        Height = other.Height;
        CopyMetadataFrom(other);
    }
}
