using SpearCAD.Core.Geometry;
using Xunit;

namespace SpearCAD.Tests;

public class GeometryPrimitivesTests
{
    [Fact]
    public void Point2D_DistanceMidpointAndOperators_ReturnExpectedValues()
    {
        var a = new Point2D(1.0, 2.0);
        var b = new Point2D(4.0, 6.0);

        Assert.Equal(5.0, a.DistanceTo(b), 9);
        Assert.Equal(25.0, a.DistanceSquaredTo(b), 9);
        Assert.Equal(new Point2D(2.5, 4.0), a.MidpointTo(b));

        Vector2D delta = b - a;
        Assert.Equal(new Vector2D(3.0, 4.0), delta);
        Assert.Equal(b, a + delta);
        Assert.Equal(a, b - delta);
    }

    [Fact]
    public void Vector2D_NormalizedDotCrossAndRotate_BehaveCorrectly()
    {
        var v = new Vector2D(3.0, 4.0);
        Assert.Equal(5.0, v.Length, 9);

        Vector2D unit = v.Normalized();
        Assert.Equal(1.0, unit.Length, 9);
        Assert.True(Vector2D.Zero.Normalized().ApproximatelyEquals(Vector2D.Zero));

        Vector2D perp = Vector2D.UnitX.Perpendicular();
        Assert.True(perp.ApproximatelyEquals(Vector2D.UnitY));
        Assert.Equal(0.0, Vector2D.UnitX.Dot(Vector2D.UnitY), 9);
        Assert.Equal(1.0, Vector2D.UnitX.Cross(Vector2D.UnitY), 9);

        Vector2D rotated = Vector2D.UnitX.Rotate(Math.PI * 0.5);
        Assert.True(rotated.ApproximatelyEquals(Vector2D.UnitY));
    }

    [Fact]
    public void BoundingBox2D_UnionInflateAndIntersects_WorkCorrectly()
    {
        BoundingBox2D empty = BoundingBox2D.Empty;
        Assert.True(empty.IsEmpty);
        Assert.Equal(0.0, empty.Width);

        BoundingBox2D box = BoundingBox2D.FromPoints(new Point2D(1, 2), new Point2D(5, 8));
        Assert.False(box.IsEmpty);
        Assert.Equal(4.0, box.Width, 9);
        Assert.Equal(6.0, box.Height, 9);
        Assert.Equal(new Point2D(3, 5), box.Center);
        Assert.True(box.Contains(new Point2D(3, 5)));

        BoundingBox2D expanded = box.Inflate(1.0);
        Assert.Equal(new BoundingBox2D(0, 1, 6, 9), expanded);

        var overlapping = new BoundingBox2D(4, 7, 10, 10);
        var disjoint = new BoundingBox2D(10, 10, 12, 12);
        Assert.True(box.Intersects(overlapping));
        Assert.False(box.Intersects(disjoint));
    }

    [Fact]
    public void GeometryMath_DistancePointToSegment_HandlesProjectionEndpointsAndDegenerate()
    {
        var a = new Point2D(0, 0);
        var b = new Point2D(10, 0);

        Assert.Equal(3.0, GeometryMath.DistancePointToSegment(new Point2D(4, 3), a, b), 9);
        Assert.Equal(5.0, GeometryMath.DistancePointToSegment(new Point2D(-3, 4), a, b), 9);
        Assert.Equal(5.0, GeometryMath.DistancePointToSegment(new Point2D(13, 4), a, b), 9);
        Assert.Equal(5.0, GeometryMath.DistancePointToSegment(new Point2D(3, 4), a, a), 9);
    }

    [Theory]
    [InlineData(0.2, 0.0, Math.PI * 0.5, true)]
    [InlineData(Math.PI, 0.0, Math.PI * 0.5, false)]
    [InlineData(0.1, 1.75 * Math.PI, Math.PI * 0.5, true)]   // Crosses 0/2π seam CCW
    [InlineData(1.9 * Math.PI, 0.25 * Math.PI, -Math.PI * 0.5, true)] // Crosses 0/2π seam CW
    [InlineData(Math.PI, 0.25 * Math.PI, -Math.PI * 0.5, false)]
    public void GeometryMath_IsAngleWithinSweep_HandlesCcwCwAndSeamWrap(
        double testAngle,
        double startAngle,
        double sweepAngle,
        bool expected)
    {
        Assert.Equal(expected, GeometryMath.IsAngleWithinSweep(testAngle, startAngle, sweepAngle));
    }

    [Fact]
    public void GeometryMath_IntersectCircles_AndArcs_HandleSecantTangentDisjointAndConcentric()
    {
        // Two equal circles of radius 5 centered at (0,0) and (6,0) intersect at (3, +4) and (3, -4).
        IReadOnlyList<Point2D> secant = GeometryMath.IntersectCircles(new Point2D(0, 0), 5.0, new Point2D(6, 0), 5.0);
        Assert.Equal(2, secant.Count);
        Assert.Contains(secant, p => p.ApproximatelyEquals(new Point2D(3, 4), 1e-6));
        Assert.Contains(secant, p => p.ApproximatelyEquals(new Point2D(3, -4), 1e-6));

        // Externally tangent at (5, 0)
        IReadOnlyList<Point2D> tangent = GeometryMath.IntersectCircles(new Point2D(0, 0), 5.0, new Point2D(8, 0), 3.0);
        Point2D tangentHit = Assert.Single(tangent);
        Assert.True(tangentHit.ApproximatelyEquals(new Point2D(5, 0), 1e-6));

        // Disjoint, concentric, and contained circles return empty
        Assert.Empty(GeometryMath.IntersectCircles(new Point2D(0, 0), 2.0, new Point2D(10, 0), 2.0));
        Assert.Empty(GeometryMath.IntersectCircles(new Point2D(0, 0), 2.0, new Point2D(0, 0), 5.0));
        Assert.Empty(GeometryMath.IntersectCircles(new Point2D(0, 0), 10.0, new Point2D(1, 0), 2.0));

        // Circle with upper-half arc at (6,0) R=5 only keeps (3, 4)
        IReadOnlyList<Point2D> circleArc = GeometryMath.IntersectCircleWithArc(
            new Point2D(0, 0), 5.0,
            new Point2D(6, 0), 5.0, 0.0, Math.PI);
        Point2D upperOnly = Assert.Single(circleArc);
        Assert.True(upperOnly.ApproximatelyEquals(new Point2D(3, 4), 1e-6));

        // Arc-Arc with lower-half arc at (0,0) excludes (3, 4)
        Assert.Empty(GeometryMath.IntersectArcs(
            new Point2D(0, 0), 5.0, Math.PI, Math.PI,
            new Point2D(6, 0), 5.0, 0.0, Math.PI));
    }
}
