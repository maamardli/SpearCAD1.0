namespace SpearCAD.Core.Geometry;

/// <summary>
/// Shared 2D CAD math helpers for distances, angles, and sweep tests.
/// </summary>
public static class GeometryMath
{
    public const double Epsilon = 1e-9;
    public const double TwoPi = 2.0 * Math.PI;

    /// <summary>
    /// Computes the shortest Euclidean distance from <paramref name="point"/> to the line segment [AB].
    /// </summary>
    public static double DistancePointToSegment(Point2D point, Point2D a, Point2D b)
    {
        Vector2D ab = b - a;
        double lenSq = ab.LengthSquared;
        if (lenSq <= 1e-18)
        {
            return point.DistanceTo(a);
        }

        double t = Math.Clamp((point - a).Dot(ab) / lenSq, 0.0, 1.0);
        Point2D projection = a + ab * t;
        return point.DistanceTo(projection);
    }

    /// <summary>Normalizes any angle in radians into the half-open interval [0, 2π).</summary>
    public static double NormalizeAngle(double radians)
    {
        double normalized = radians % TwoPi;
        if (normalized < 0.0)
        {
            normalized += TwoPi;
        }

        // Guard against tiny negative values rounding up to exactly TwoPi.
        return normalized >= TwoPi ? 0.0 : normalized;
    }

    /// <summary>
    /// Determines whether <paramref name="angle"/> lies on an arc starting at
    /// <paramref name="startAngle"/> with signed <paramref name="sweepAngle"/> (radians).
    /// Supports both positive (CCW) and negative (CW) sweeps across the 0/2π seam.
    /// </summary>
    public static bool IsAngleWithinSweep(
        double angle,
        double startAngle,
        double sweepAngle,
        double toleranceRadians = 1e-9)
    {
        if (Math.Abs(sweepAngle) >= TwoPi - toleranceRadians)
        {
            return true;
        }

        if (Math.Abs(sweepAngle) <= toleranceRadians)
        {
            double diff = NormalizeAngle(angle - startAngle);
            return diff <= toleranceRadians || diff >= TwoPi - toleranceRadians;
        }

        double normStart = NormalizeAngle(startAngle);
        double normAngle = NormalizeAngle(angle);

        if (sweepAngle > 0.0)
        {
            double delta = NormalizeAngle(normAngle - normStart);
            return delta <= sweepAngle + toleranceRadians || delta >= TwoPi - toleranceRadians;
        }
        else
        {
            double delta = NormalizeAngle(normStart - normAngle);
            return delta <= -sweepAngle + toleranceRadians || delta >= TwoPi - toleranceRadians;
        }
    }

    public static double RadiansToDegrees(double radians) => radians * (180.0 / Math.PI);

    public static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);

    /// <summary>
    /// Finds the intersection point between finite line segments [a1, a2] and [b1, b2], if they cross or touch.
    /// Parallel or collinear overlapping segments return false.
    /// </summary>
    public static bool TryIntersectSegments(
        Point2D a1,
        Point2D a2,
        Point2D b1,
        Point2D b2,
        out Point2D intersection)
    {
        Vector2D r = a2 - a1;
        Vector2D s = b2 - b1;
        double denom = r.Cross(s);

        if (Math.Abs(denom) <= 1e-12)
        {
            intersection = default;
            return false;
        }

        Vector2D diff = b1 - a1;
        double t = diff.Cross(s) / denom;
        double u = diff.Cross(r) / denom;

        if (t >= -1e-9 && t <= 1.0 + 1e-9 && u >= -1e-9 && u <= 1.0 + 1e-9)
        {
            double clampedT = Math.Clamp(t, 0.0, 1.0);
            intersection = a1 + r * clampedT;
            return true;
        }

        intersection = default;
        return false;
    }

    /// <summary>
    /// Returns true if finite segment [a, b] lies inside or crosses the boundary of <paramref name="box"/>.
    /// </summary>
    public static bool SegmentIntersectsBox(Point2D a, Point2D b, BoundingBox2D box)
    {
        if (box.IsEmpty)
        {
            return false;
        }

        if (box.Contains(a) || box.Contains(b))
        {
            return true;
        }

        Point2D bl = new(box.MinX, box.MinY);
        Point2D br = new(box.MaxX, box.MinY);
        Point2D tr = new(box.MaxX, box.MaxY);
        Point2D tl = new(box.MinX, box.MaxY);

        return TryIntersectSegments(a, b, bl, br, out _) ||
               TryIntersectSegments(a, b, br, tr, out _) ||
               TryIntersectSegments(a, b, tr, tl, out _) ||
               TryIntersectSegments(a, b, tl, bl, out _);
    }

    /// <summary>
    /// Computes all intersection points (0, 1, or 2) between finite segment [a, b] and a circle.
    /// </summary>
    public static IReadOnlyList<Point2D> IntersectSegmentWithCircle(
        Point2D a,
        Point2D b,
        Point2D center,
        double radius)
    {
        if (radius <= 1e-12)
        {
            return [];
        }

        Vector2D d = b - a;
        double lenSq = d.LengthSquared;
        if (lenSq <= 1e-18)
        {
            return [];
        }

        Vector2D f = a - center;
        double cCoeff = f.LengthSquared - radius * radius;
        double halfB = f.Dot(d);
        double discriminant = halfB * halfB - lenSq * cCoeff;

        if (discriminant < -1e-9)
        {
            return [];
        }

        var results = new List<Point2D>(2);
        double clampedDisc = Math.Max(0.0, discriminant);
        double sqrtDisc = Math.Sqrt(clampedDisc);

        double t1 = (-halfB - sqrtDisc) / lenSq;
        double t2 = (-halfB + sqrtDisc) / lenSq;

        if (t1 >= -1e-9 && t1 <= 1.0 + 1e-9)
        {
            results.Add(a + d * Math.Clamp(t1, 0.0, 1.0));
        }

        if (Math.Abs(t2 - t1) > 1e-9 && t2 >= -1e-9 && t2 <= 1.0 + 1e-9)
        {
            Point2D p2 = a + d * Math.Clamp(t2, 0.0, 1.0);
            if (results.Count == 0 || !results[0].ApproximatelyEquals(p2, 1e-7))
            {
                results.Add(p2);
            }
        }

        return results;
    }

    /// <summary>
    /// Computes all intersection points between finite segment [a, b] and a circular arc.
    /// </summary>
    public static IReadOnlyList<Point2D> IntersectSegmentWithArc(
        Point2D a,
        Point2D b,
        Point2D center,
        double radius,
        double startAngle,
        double sweepAngle)
    {
        IReadOnlyList<Point2D> circleHits = IntersectSegmentWithCircle(a, b, center, radius);
        if (circleHits.Count == 0)
        {
            return [];
        }

        var results = new List<Point2D>(circleHits.Count);
        foreach (Point2D pt in circleHits)
        {
            double angle = (pt - center).Angle;
            if (IsAngleWithinSweep(angle, startAngle, sweepAngle, 1e-6))
            {
                results.Add(pt);
            }
        }

        return results;
    }

    /// <summary>
    /// Computes all intersection points (0, 1, or 2) between two circles.
    /// </summary>
    public static IReadOnlyList<Point2D> IntersectCircles(
        Point2D c1,
        double r1,
        Point2D c2,
        double r2)
    {
        if (r1 <= 1e-12 || r2 <= 1e-12)
        {
            return [];
        }

        Vector2D delta = c2 - c1;
        double d = delta.Length;

        if (d <= 1e-9 || d > r1 + r2 + 1e-9 || d < Math.Abs(r1 - r2) - 1e-9)
        {
            return [];
        }

        double a = (r1 * r1 - r2 * r2 + d * d) / (2.0 * d);
        double hSq = r1 * r1 - a * a;
        if (hSq < -1e-9)
        {
            return [];
        }

        double h = Math.Sqrt(Math.Max(0.0, hSq));
        Vector2D u = delta / d;
        Point2D pMid = c1 + u * a;

        if (h <= 1e-7)
        {
            return [pMid];
        }

        Vector2D perp = u.Perpendicular();
        return [pMid + perp * h, pMid - perp * h];
    }

    /// <summary>
    /// Computes all intersection points between a circle and a circular arc.
    /// </summary>
    public static IReadOnlyList<Point2D> IntersectCircleWithArc(
        Point2D circleCenter,
        double circleRadius,
        Point2D arcCenter,
        double arcRadius,
        double arcStartAngle,
        double arcSweepAngle)
    {
        IReadOnlyList<Point2D> circleHits = IntersectCircles(circleCenter, circleRadius, arcCenter, arcRadius);
        if (circleHits.Count == 0)
        {
            return [];
        }

        var results = new List<Point2D>(circleHits.Count);
        foreach (Point2D pt in circleHits)
        {
            double angle = (pt - arcCenter).Angle;
            if (IsAngleWithinSweep(angle, arcStartAngle, arcSweepAngle, 1e-6))
            {
                results.Add(pt);
            }
        }

        return results;
    }

    /// <summary>
    /// Computes all intersection points between two circular arcs.
    /// </summary>
    public static IReadOnlyList<Point2D> IntersectArcs(
        Point2D c1,
        double r1,
        double s1,
        double sw1,
        Point2D c2,
        double r2,
        double s2,
        double sw2)
    {
        IReadOnlyList<Point2D> circleHits = IntersectCircles(c1, r1, c2, r2);
        if (circleHits.Count == 0)
        {
            return [];
        }

        var results = new List<Point2D>(circleHits.Count);
        foreach (Point2D pt in circleHits)
        {
            double a1 = (pt - c1).Angle;
            double a2 = (pt - c2).Angle;
            if (IsAngleWithinSweep(a1, s1, sw1, 1e-6) &&
                IsAngleWithinSweep(a2, s2, sw2, 1e-6))
            {
                results.Add(pt);
            }
        }

        return results;
    }

    /// <summary>
    /// Drops a perpendicular from <paramref name="fromPoint"/> onto segment [a, b].
    /// Returns true if the perpendicular foot lies on the finite segment.
    /// </summary>
    public static bool TryGetPerpendicularFootOnSegment(
        Point2D fromPoint,
        Point2D a,
        Point2D b,
        out Point2D foot)
    {
        Vector2D ab = b - a;
        double lenSq = ab.LengthSquared;
        if (lenSq <= 1e-18)
        {
            foot = default;
            return false;
        }

        double t = (fromPoint - a).Dot(ab) / lenSq;
        if (t >= -1e-9 && t <= 1.0 + 1e-9)
        {
            foot = a + ab * Math.Clamp(t, 0.0, 1.0);
            return true;
        }

        foot = default;
        return false;
    }

    /// <summary>
    /// Returns the two points on a circle whose tangents are perpendicular to the ray from <paramref name="fromPoint"/>.
    /// </summary>
    public static IReadOnlyList<Point2D> GetPerpendicularPointsOnCircle(
        Point2D fromPoint,
        Point2D center,
        double radius)
    {
        if (radius <= 1e-9)
        {
            return [];
        }

        Vector2D dir = fromPoint - center;
        if (dir.Length <= 1e-9)
        {
            return [];
        }

        Vector2D unit = dir.Normalized();
        return [center + unit * radius, center - unit * radius];
    }

    /// <summary>
    /// Locks <paramref name="cursorPoint"/> to the nearest horizontal (0°/180°) or vertical (90°/270°)
    /// axis passing through <paramref name="basePoint"/>.
    /// </summary>
    public static Point2D ApplyOrthoConstraint(Point2D basePoint, Point2D cursorPoint)
    {
        double dx = cursorPoint.X - basePoint.X;
        double dy = cursorPoint.Y - basePoint.Y;
        return Math.Abs(dx) >= Math.Abs(dy)
            ? new Point2D(cursorPoint.X, basePoint.Y)
            : new Point2D(basePoint.X, cursorPoint.Y);
    }

    /// <summary>
    /// Finds the intersection of two infinite lines passing through (a1, a2) and (b1, b2).
    /// Returns false if the lines are parallel or degenerate.
    /// </summary>
    public static bool TryIntersectInfiniteLines(
        Point2D a1,
        Point2D a2,
        Point2D b1,
        Point2D b2,
        out Point2D intersection)
    {
        Vector2D r = a2 - a1;
        Vector2D s = b2 - b1;
        double denom = r.Cross(s);

        if (Math.Abs(denom) <= 1e-12)
        {
            intersection = default;
            return false;
        }

        double t = (b1 - a1).Cross(s) / denom;
        intersection = a1 + r * t;
        return true;
    }

    /// <summary>
    /// Rotates <paramref name="point"/> counter-clockwise around <paramref name="center"/> by <paramref name="angleRadians"/>.
    /// </summary>
    public static Point2D RotatePoint(Point2D point, Point2D center, double angleRadians) =>
        center + (point - center).Rotate(angleRadians);

    /// <summary>
    /// Reflects <paramref name="point"/> across the line defined by <paramref name="axisStart"/> and <paramref name="axisEnd"/>.
    /// </summary>
    public static Point2D MirrorPoint(Point2D point, Point2D axisStart, Point2D axisEnd)
    {
        Vector2D axis = axisEnd - axisStart;
        if (axis.LengthSquared <= 1e-18)
        {
            return point;
        }

        Vector2D unit = axis.Normalized();
        Vector2D offset = point - axisStart;
        Point2D projection = axisStart + unit * offset.Dot(unit);
        return new Point2D(2.0 * projection.X - point.X, 2.0 * projection.Y - point.Y);
    }

    /// <summary>
    /// Projects <paramref name="point"/> onto the infinite line through [a, b] and returns the normalized
    /// scalar parameter t (where t = 0 at a and t = 1 at b).
    /// </summary>
    public static double ProjectParameterOnSegment(Point2D point, Point2D a, Point2D b)
    {
        Vector2D ab = b - a;
        double lenSq = ab.LengthSquared;
        return lenSq <= 1e-18 ? 0.0 : (point - a).Dot(ab) / lenSq;
    }

    /// <summary>Normalizes any angle in degrees into the half-open interval [0, 360).</summary>
    public static double NormalizeDegrees(double degrees)
    {
        double normalized = degrees % 360.0;
        if (normalized < 0.0)
        {
            normalized += 360.0;
        }

        return normalized >= 360.0 ? 0.0 : normalized;
    }

    /// <summary>
    /// Computes the signed area of a closed polygon via the shoelace formula
    /// (positive for CCW vertex ordering, negative for CW ordering).
    /// </summary>
    public static double ComputePolygonSignedArea(IReadOnlyList<Point2D> vertices)
    {
        if (vertices.Count < 3)
        {
            return 0.0;
        }

        double sum = 0.0;
        for (int i = 0; i < vertices.Count; i++)
        {
            Point2D a = vertices[i];
            Point2D b = vertices[(i + 1) % vertices.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }

        return 0.5 * sum;
    }

    /// <summary>Computes the unsigned area of a closed polygon via the shoelace formula.</summary>
    public static double ComputePolygonArea(IReadOnlyList<Point2D> vertices) =>
        Math.Abs(ComputePolygonSignedArea(vertices));

    /// <summary>
    /// Computes the geometric centroid of a closed polygon via the shoelace formula,
    /// falling back to the vertex average when the polygon is degenerate.
    /// </summary>
    public static Point2D ComputePolygonCentroid(IReadOnlyList<Point2D> vertices)
    {
        if (vertices.Count == 0)
        {
            return Point2D.Zero;
        }

        double signedArea = ComputePolygonSignedArea(vertices);
        if (vertices.Count < 3 || Math.Abs(signedArea) <= 1e-12)
        {
            double avgX = 0.0;
            double avgY = 0.0;
            foreach (Point2D v in vertices)
            {
                avgX += v.X;
                avgY += v.Y;
            }

            return new Point2D(avgX / vertices.Count, avgY / vertices.Count);
        }

        double cx = 0.0;
        double cy = 0.0;
        for (int i = 0; i < vertices.Count; i++)
        {
            Point2D a = vertices[i];
            Point2D b = vertices[(i + 1) % vertices.Count];
            double cross = a.X * b.Y - b.X * a.Y;
            cx += (a.X + b.X) * cross;
            cy += (a.Y + b.Y) * cross;
        }

        double factor = 1.0 / (6.0 * signedArea);
        return new Point2D(cx * factor, cy * factor);
    }

    /// <summary>
    /// Determines whether <paramref name="point"/> lies inside or on the boundary of a closed polygon
    /// using edge-distance checks and even-odd ray casting.
    /// </summary>
    public static bool IsPointInPolygon(Point2D point, IReadOnlyList<Point2D> vertices)
    {
        if (vertices.Count < 3)
        {
            return false;
        }

        bool inside = false;
        for (int i = 0, j = vertices.Count - 1; i < vertices.Count; j = i++)
        {
            Point2D a = vertices[j];
            Point2D b = vertices[i];

            if (DistancePointToSegment(point, a, b) <= Epsilon)
            {
                return true;
            }

            bool intersects = (a.Y > point.Y) != (b.Y > point.Y) &&
                              point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X;
            if (intersects)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>
    /// Intersects a ray starting at <paramref name="rayOrigin"/> along unit direction
    /// <paramref name="rayUnitDir"/> with finite segment [<paramref name="segA"/>, <paramref name="segB"/>].
    /// Ignores hits at distance &lt;= <paramref name="minRayDistance"/> so existing endpoint contacts are skipped.
    /// </summary>
    public static bool TryIntersectRayWithSegment(
        Point2D rayOrigin,
        Vector2D rayUnitDir,
        Point2D segA,
        Point2D segB,
        out double rayDistance,
        out Point2D intersection,
        double minRayDistance = 1e-5)
    {
        Vector2D s = segB - segA;
        double denom = rayUnitDir.Cross(s);
        if (Math.Abs(denom) <= 1e-12)
        {
            rayDistance = 0.0;
            intersection = default;
            return false;
        }

        Vector2D diff = segA - rayOrigin;
        double t = diff.Cross(s) / denom;
        double u = diff.Cross(rayUnitDir) / denom;

        if (t > minRayDistance && u >= -1e-9 && u <= 1.0 + 1e-9)
        {
            rayDistance = t;
            intersection = rayOrigin + rayUnitDir * t;
            return true;
        }

        rayDistance = 0.0;
        intersection = default;
        return false;
    }

    /// <summary>
    /// Computes all positive ray intersections (distance &gt; <paramref name="minRayDistance"/>)
    /// between a ray and a circle.
    /// </summary>
    public static IReadOnlyList<(double Distance, Point2D Point)> IntersectRayWithCircle(
        Point2D rayOrigin,
        Vector2D rayUnitDir,
        Point2D center,
        double radius,
        double minRayDistance = 1e-5)
    {
        if (radius <= 1e-12)
        {
            return [];
        }

        Vector2D f = rayOrigin - center;
        double b = f.Dot(rayUnitDir);
        double c = f.LengthSquared - radius * radius;
        double disc = b * b - c;

        if (disc < -1e-9)
        {
            return [];
        }

        double sqrtDisc = Math.Sqrt(Math.Max(0.0, disc));
        double t1 = -b - sqrtDisc;
        double t2 = -b + sqrtDisc;

        var hits = new List<(double Distance, Point2D Point)>(2);
        if (t1 > minRayDistance)
        {
            hits.Add((t1, rayOrigin + rayUnitDir * t1));
        }

        if (Math.Abs(t2 - t1) > 1e-9 && t2 > minRayDistance)
        {
            hits.Add((t2, rayOrigin + rayUnitDir * t2));
        }

        return hits;
    }

    /// <summary>
    /// Computes all positive ray intersections with a circular arc within its sweep angle.
    /// </summary>
    public static IReadOnlyList<(double Distance, Point2D Point)> IntersectRayWithArc(
        Point2D rayOrigin,
        Vector2D rayUnitDir,
        Point2D center,
        double radius,
        double startAngle,
        double sweepAngle,
        double minRayDistance = 1e-5)
    {
        IReadOnlyList<(double Distance, Point2D Point)> circleHits =
            IntersectRayWithCircle(rayOrigin, rayUnitDir, center, radius, minRayDistance);
        if (circleHits.Count == 0)
        {
            return [];
        }

        var hits = new List<(double Distance, Point2D Point)>(circleHits.Count);
        foreach ((double dist, Point2D pt) in circleHits)
        {
            double angle = (pt - center).Angle;
            if (IsAngleWithinSweep(angle, startAngle, sweepAngle, 1e-6))
            {
                hits.Add((dist, pt));
            }
        }

        return hits;
    }

    /// <summary>
    /// Solves the unique circular arc starting at <paramref name="start"/>, passing through
    /// <paramref name="through"/>, and ending at <paramref name="end"/>.
    /// Returns false if the three points are collinear or coincident.
    /// </summary>
    public static bool TryComputeArcFromThreePoints(
        Point2D start,
        Point2D through,
        Point2D end,
        out Point2D center,
        out double radius,
        out double startAngle,
        out double sweepAngle)
    {
        center = default;
        radius = 0.0;
        startAngle = 0.0;
        sweepAngle = 0.0;

        double d = 2.0 * (
            start.X * (through.Y - end.Y) +
            through.X * (end.Y - start.Y) +
            end.X * (start.Y - through.Y));

        if (Math.Abs(d) <= 1e-9)
        {
            return false;
        }

        double s1 = start.X * start.X + start.Y * start.Y;
        double s2 = through.X * through.X + through.Y * through.Y;
        double s3 = end.X * end.X + end.Y * end.Y;

        double ux = (s1 * (through.Y - end.Y) + s2 * (end.Y - start.Y) + s3 * (start.Y - through.Y)) / d;
        double uy = (s1 * (end.X - through.X) + s2 * (start.X - end.X) + s3 * (through.X - start.X)) / d;

        center = new Point2D(ux, uy);
        radius = center.DistanceTo(start);
        if (!double.IsFinite(radius) || radius <= 1e-6 || radius > 1e7)
        {
            return false;
        }

        startAngle = NormalizeAngle((start - center).Angle);
        double midAngle = NormalizeAngle((through - center).Angle);
        double endAngle = NormalizeAngle((end - center).Angle);

        double ccwMid = NormalizeAngle(midAngle - startAngle);
        double ccwEnd = NormalizeAngle(endAngle - startAngle);

        if (ccwMid <= 1e-6 || ccwEnd <= 1e-6 || Math.Abs(ccwEnd - ccwMid) <= 1e-6)
        {
            return false;
        }

        sweepAngle = ccwMid < ccwEnd ? ccwEnd : -(TwoPi - ccwEnd);
        return Math.Abs(sweepAngle) > 1e-5;
    }
}
