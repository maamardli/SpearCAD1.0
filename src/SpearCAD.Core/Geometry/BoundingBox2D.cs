namespace SpearCAD.Core.Geometry;

/// <summary>
/// Axis-aligned 2D bounding box in world coordinates.
/// </summary>
public readonly record struct BoundingBox2D(double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>Sentinel empty box whose union with any valid box yields that box.</summary>
    public static BoundingBox2D Empty => new(
        double.PositiveInfinity,
        double.PositiveInfinity,
        double.NegativeInfinity,
        double.NegativeInfinity);

    /// <summary>True when the box holds no valid finite geometry.</summary>
    public bool IsEmpty =>
        !double.IsFinite(MinX) ||
        !double.IsFinite(MinY) ||
        !double.IsFinite(MaxX) ||
        !double.IsFinite(MaxY) ||
        MinX > MaxX ||
        MinY > MaxY;

    public double Width => IsEmpty ? 0.0 : MaxX - MinX;
    public double Height => IsEmpty ? 0.0 : MaxY - MinY;

    public Point2D Min => new(MinX, MinY);
    public Point2D Max => new(MaxX, MaxY);

    public Point2D Center => IsEmpty
        ? Point2D.Zero
        : new Point2D((MinX + MaxX) * 0.5, (MinY + MaxY) * 0.5);

    public static BoundingBox2D FromPoint(Point2D p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Y)
            ? new BoundingBox2D(p.X, p.Y, p.X, p.Y)
            : Empty;

    public static BoundingBox2D FromPoints(params ReadOnlySpan<Point2D> points)
    {
        if (points.IsEmpty)
        {
            return Empty;
        }

        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;

        foreach (Point2D p in points)
        {
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y))
            {
                continue;
            }

            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }

        return new BoundingBox2D(minX, minY, maxX, maxY);
    }

    public static BoundingBox2D FromPoints(IEnumerable<Point2D> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        BoundingBox2D box = Empty;
        foreach (Point2D p in points)
        {
            box = box.Union(p);
        }

        return box;
    }

    public BoundingBox2D Union(Point2D p)
    {
        if (!double.IsFinite(p.X) || !double.IsFinite(p.Y))
        {
            return this;
        }

        return IsEmpty
            ? FromPoint(p)
            : new BoundingBox2D(
                Math.Min(MinX, p.X),
                Math.Min(MinY, p.Y),
                Math.Max(MaxX, p.X),
                Math.Max(MaxY, p.Y));
    }

    public BoundingBox2D Union(BoundingBox2D other)
    {
        if (other.IsEmpty) return this;
        if (IsEmpty) return other;

        return new BoundingBox2D(
            Math.Min(MinX, other.MinX),
            Math.Min(MinY, other.MinY),
            Math.Max(MaxX, other.MaxX),
            Math.Max(MaxY, other.MaxY));
    }

    /// <summary>Expands all four sides outward by <paramref name="margin"/>.</summary>
    public BoundingBox2D Inflate(double margin) => IsEmpty
        ? Empty
        : new BoundingBox2D(MinX - margin, MinY - margin, MaxX + margin, MaxY + margin);

    public bool Contains(Point2D p) =>
        !IsEmpty && p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;

    public bool Intersects(BoundingBox2D other) =>
        !IsEmpty &&
        !other.IsEmpty &&
        MinX <= other.MaxX &&
        MaxX >= other.MinX &&
        MinY <= other.MaxY &&
        MaxY >= other.MinY;
}
