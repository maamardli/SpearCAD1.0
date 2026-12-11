namespace SpearCAD.Core.Geometry;

/// <summary>
/// Represents an immutable 2D point in Cartesian world coordinates (meters, Y-up)
/// or screen coordinates (DIPs, Y-down).
/// </summary>
public readonly record struct Point2D(double X, double Y)
{
    /// <summary>The Cartesian origin (0, 0).</summary>
    public static Point2D Zero => new(0.0, 0.0);

    /// <summary>Computes the Euclidean distance to another point.</summary>
    public double DistanceTo(Point2D other)
    {
        double dx = other.X - X;
        double dy = other.Y - Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Computes the squared Euclidean distance (faster when comparing distances).</summary>
    public double DistanceSquaredTo(Point2D other)
    {
        double dx = other.X - X;
        double dy = other.Y - Y;
        return dx * dx + dy * dy;
    }

    /// <summary>Returns the midpoint halfway between this point and <paramref name="other"/>.</summary>
    public Point2D MidpointTo(Point2D other) => new((X + other.X) * 0.5, (Y + other.Y) * 0.5);

    /// <summary>Returns a copy translated by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public Point2D Offset(double dx, double dy) => new(X + dx, Y + dy);

    /// <summary>Compares two points within a small floating-point tolerance.</summary>
    public bool ApproximatelyEquals(Point2D other, double epsilon = GeometryMath.Epsilon) =>
        Math.Abs(X - other.X) <= epsilon && Math.Abs(Y - other.Y) <= epsilon;

    public static Vector2D operator -(Point2D a, Point2D b) => new(a.X - b.X, a.Y - b.Y);

    public static Point2D operator +(Point2D p, Vector2D v) => new(p.X + v.X, p.Y + v.Y);

    public static Point2D operator -(Point2D p, Vector2D v) => new(p.X - v.X, p.Y - v.Y);

    public override string ToString() => $"({X:F3}, {Y:F3})";
}
