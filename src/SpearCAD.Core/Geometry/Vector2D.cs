namespace SpearCAD.Core.Geometry;

/// <summary>
/// Represents an immutable 2D displacement or direction vector.
/// </summary>
public readonly record struct Vector2D(double X, double Y)
{
    public static Vector2D Zero => new(0.0, 0.0);
    public static Vector2D UnitX => new(1.0, 0.0);
    public static Vector2D UnitY => new(0.0, 1.0);

    /// <summary>Euclidean magnitude of the vector.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y);

    /// <summary>Squared magnitude of the vector.</summary>
    public double LengthSquared => X * X + Y * Y;

    /// <summary>Angle in radians measured counter-clockwise from the +X axis in (-π, π].</summary>
    public double Angle => Math.Atan2(Y, X);

    /// <summary>Creates a vector from polar coordinates (angle in radians, length in meters).</summary>
    public static Vector2D FromAngle(double radians, double length = 1.0) =>
        new(Math.Cos(radians) * length, Math.Sin(radians) * length);

    /// <summary>Returns a unit-length vector in the same direction, or <see cref="Zero"/> if near zero.</summary>
    public Vector2D Normalized()
    {
        double len = Length;
        return len > 1e-12 ? new Vector2D(X / len, Y / len) : Zero;
    }

    /// <summary>Returns the vector rotated 90° counter-clockwise.</summary>
    public Vector2D Perpendicular() => new(-Y, X);

    /// <summary>Scalar dot product: |A||B|cos(θ).</summary>
    public double Dot(Vector2D other) => X * other.X + Y * other.Y;

    /// <summary>2D scalar cross product (z-component): |A||B|sin(θ).</summary>
    public double Cross(Vector2D other) => X * other.Y - Y * other.X;

    /// <summary>Returns a copy rotated counter-clockwise by <paramref name="radians"/>.</summary>
    public Vector2D Rotate(double radians)
    {
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);
        return new Vector2D(X * cos - Y * sin, X * sin + Y * cos);
    }

    /// <summary>Compares two vectors within a small floating-point tolerance.</summary>
    public bool ApproximatelyEquals(Vector2D other, double epsilon = GeometryMath.Epsilon) =>
        Math.Abs(X - other.X) <= epsilon && Math.Abs(Y - other.Y) <= epsilon;

    public static Vector2D operator +(Vector2D a, Vector2D b) => new(a.X + b.X, a.Y + b.Y);

    public static Vector2D operator -(Vector2D a, Vector2D b) => new(a.X - b.X, a.Y - b.Y);

    public static Vector2D operator -(Vector2D v) => new(-v.X, -v.Y);

    public static Vector2D operator *(Vector2D v, double scalar) => new(v.X * scalar, v.Y * scalar);

    public static Vector2D operator *(double scalar, Vector2D v) => new(v.X * scalar, v.Y * scalar);

    public static Vector2D operator /(Vector2D v, double scalar) => new(v.X / scalar, v.Y / scalar);

    public override string ToString() => $"<{X:F3}, {Y:F3}>";
}
