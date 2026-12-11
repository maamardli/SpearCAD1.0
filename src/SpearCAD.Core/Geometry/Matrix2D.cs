namespace SpearCAD.Core.Geometry;

/// <summary>
/// Represents an affine 2D transformation matrix in column-vector form:
/// <code>
/// x' = M11 * x + M12 * y + OffsetX
/// y' = M21 * x + M22 * y + OffsetY
/// </code>
/// Includes factories for converting between Cartesian world coordinates (Y-up, meters)
/// and screen coordinates (Y-down, DIPs).
/// </summary>
public readonly record struct Matrix2D(
    double M11,
    double M12,
    double M21,
    double M22,
    double OffsetX,
    double OffsetY)
{
    public static Matrix2D Identity => new(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);

    public double Determinant => M11 * M22 - M12 * M21;

    public bool IsInvertible => Math.Abs(Determinant) > 1e-12;

    public static Matrix2D CreateTranslation(double tx, double ty) =>
        new(1.0, 0.0, 0.0, 1.0, tx, ty);

    public static Matrix2D CreateScale(double sx, double sy) =>
        new(sx, 0.0, 0.0, sy, 0.0, 0.0);

    public static Matrix2D CreateRotation(double radians)
    {
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);
        return new Matrix2D(cos, -sin, sin, cos, 0.0, 0.0);
    }

    /// <summary>
    /// Creates the World (Cartesian Y-up, meters) → Screen (Y-down, DIPs) transform.
    /// </summary>
    /// <param name="worldOriginOnScreen">Where world (0, 0) lands on screen in DIPs.</param>
    /// <param name="pixelsPerMeter">Current zoom factor in DIPs per world meter (must be &gt; 0).</param>
    public static Matrix2D CreateWorldToScreen(Point2D worldOriginOnScreen, double pixelsPerMeter)
    {
        if (pixelsPerMeter <= 0.0 || double.IsNaN(pixelsPerMeter) || double.IsInfinity(pixelsPerMeter))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelsPerMeter), "Zoom must be positive and finite.");
        }

        // Screen Y grows downward, whereas Cartesian world Y grows upward, so M22 = -pixelsPerMeter.
        return new Matrix2D(
            pixelsPerMeter, 0.0,
            0.0, -pixelsPerMeter,
            worldOriginOnScreen.X, worldOriginOnScreen.Y);
    }

    /// <summary>
    /// Creates the Screen (Y-down, DIPs) → World (Cartesian Y-up, meters) inverse transform.
    /// </summary>
    public static Matrix2D CreateScreenToWorld(Point2D worldOriginOnScreen, double pixelsPerMeter)
    {
        if (pixelsPerMeter <= 0.0 || double.IsNaN(pixelsPerMeter) || double.IsInfinity(pixelsPerMeter))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelsPerMeter), "Zoom must be positive and finite.");
        }

        double inv = 1.0 / pixelsPerMeter;
        return new Matrix2D(
            inv, 0.0,
            0.0, -inv,
            -worldOriginOnScreen.X * inv,
            worldOriginOnScreen.Y * inv);
    }

    /// <summary>Applies the affine transformation to a 2D point.</summary>
    public Point2D Transform(Point2D p) => new(
        M11 * p.X + M12 * p.Y + OffsetX,
        M21 * p.X + M22 * p.Y + OffsetY);

    /// <summary>Applies only the linear part (rotation/scale/flip) to a 2D vector.</summary>
    public Vector2D TransformVector(Vector2D v) => new(
        M11 * v.X + M12 * v.Y,
        M21 * v.X + M22 * v.Y);

    /// <summary>Attempts to compute the inverse affine matrix.</summary>
    public bool TryInvert(out Matrix2D inverse)
    {
        double det = Determinant;
        if (Math.Abs(det) <= 1e-12)
        {
            inverse = default;
            return false;
        }

        double invDet = 1.0 / det;
        double m11 = M22 * invDet;
        double m12 = -M12 * invDet;
        double m21 = -M21 * invDet;
        double m22 = M11 * invDet;
        double ox = -(m11 * OffsetX + m12 * OffsetY);
        double oy = -(m21 * OffsetX + m22 * OffsetY);

        inverse = new Matrix2D(m11, m12, m21, m22, ox, oy);
        return true;
    }

    /// <summary>Returns the inverse matrix or throws if singular.</summary>
    public Matrix2D Invert()
    {
        if (!TryInvert(out Matrix2D inverse))
        {
            throw new InvalidOperationException("Matrix is singular and cannot be inverted.");
        }

        return inverse;
    }

    /// <summary>Composes two affine transformations (applying <paramref name="b"/> first, then <paramref name="a"/>).</summary>
    public static Matrix2D operator *(Matrix2D a, Matrix2D b) => new(
        a.M11 * b.M11 + a.M12 * b.M21,
        a.M11 * b.M12 + a.M12 * b.M22,
        a.M21 * b.M11 + a.M22 * b.M21,
        a.M21 * b.M12 + a.M22 * b.M22,
        a.M11 * b.OffsetX + a.M12 * b.OffsetY + a.OffsetX,
        a.M21 * b.OffsetX + a.M22 * b.OffsetY + a.OffsetY);
}
