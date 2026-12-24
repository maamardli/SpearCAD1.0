using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Snapping;
using Xunit;

namespace SpearCAD.Tests;

public class SnapEngineTests
{
    [Fact]
    public void FindBestObjectSnap_Endpoint_SnapsToLineAndRectangleCorners()
    {
        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(new LineEntity(new Point2D(1.0, 2.0), new Point2D(5.0, 2.0)));
        doc.AddEntity(new RectangleEntity(new Point2D(6.0, 1.0), 4.0, 3.0));

        SnapResult? lineEnd = SnapEngine.FindBestObjectSnap(doc, new Point2D(1.08, 2.05), 0.20, SnapType.Endpoint);
        Assert.NotNull(lineEnd);
        Assert.Equal(SnapType.Endpoint, lineEnd.Value.Type);
        Assert.True(lineEnd.Value.Point.ApproximatelyEquals(new Point2D(1.0, 2.0)));

        SnapResult? rectCorner = SnapEngine.FindBestObjectSnap(doc, new Point2D(9.95, 3.92), 0.20, SnapType.Endpoint);
        Assert.NotNull(rectCorner);
        Assert.Equal(SnapType.Endpoint, rectCorner.Value.Type);
        Assert.True(rectCorner.Value.Point.ApproximatelyEquals(new Point2D(10.0, 4.0)));
    }

    [Fact]
    public void FindBestObjectSnap_Midpoint_SnapsToLinePolylineAndArcMidpoints()
    {
        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(new LineEntity(new Point2D(0.0, 0.0), new Point2D(6.0, 0.0)));
        doc.AddEntity(new PolylineEntity([new Point2D(0, 2), new Point2D(0, 6)], isClosed: false));
        doc.AddEntity(new ArcEntity(new Point2D(10, 0), 2.0, 0.0, Math.PI));

        SnapResult? lineMid = SnapEngine.FindBestObjectSnap(doc, new Point2D(3.05, 0.04), 0.20, SnapType.Midpoint);
        Assert.NotNull(lineMid);
        Assert.Equal(SnapType.Midpoint, lineMid.Value.Type);
        Assert.True(lineMid.Value.Point.ApproximatelyEquals(new Point2D(3.0, 0.0)));

        SnapResult? polyMid = SnapEngine.FindBestObjectSnap(doc, new Point2D(0.05, 3.95), 0.20, SnapType.Midpoint);
        Assert.NotNull(polyMid);
        Assert.True(polyMid.Value.Point.ApproximatelyEquals(new Point2D(0.0, 4.0)));

        SnapResult? arcMid = SnapEngine.FindBestObjectSnap(doc, new Point2D(10.04, 1.95), 0.20, SnapType.Midpoint);
        Assert.NotNull(arcMid);
        Assert.True(arcMid.Value.Point.ApproximatelyEquals(new Point2D(10.0, 2.0)));
    }

    [Fact]
    public void FindBestObjectSnap_Intersection_DetectsLineLineAndLineCircleIntersections()
    {
        CadDocument doc = CadDocument.CreateDefault();
        // Line-Line crossing at (3, 3)
        doc.AddEntity(new LineEntity(new Point2D(0, 0), new Point2D(6, 6)));
        doc.AddEntity(new LineEntity(new Point2D(0, 6), new Point2D(6, 0)));

        // Line-Circle crossing at (14, 0) and (6, 0) for circle at (10, 0) R=4
        doc.AddEntity(new CircleEntity(new Point2D(10, 0), 4.0));
        doc.AddEntity(new LineEntity(new Point2D(4, 0), new Point2D(16, 0)));

        SnapResult? lineLine = SnapEngine.FindBestObjectSnap(doc, new Point2D(3.05, 2.94), 0.25, SnapType.Intersection);
        Assert.NotNull(lineLine);
        Assert.Equal(SnapType.Intersection, lineLine.Value.Type);
        Assert.True(lineLine.Value.Point.ApproximatelyEquals(new Point2D(3.0, 3.0), 1e-6));

        SnapResult? lineCircle = SnapEngine.FindBestObjectSnap(doc, new Point2D(13.92, 0.06), 0.25, SnapType.Intersection);
        Assert.NotNull(lineCircle);
        Assert.Equal(SnapType.Intersection, lineCircle.Value.Type);
        Assert.True(lineCircle.Value.Point.ApproximatelyEquals(new Point2D(14.0, 0.0), 1e-6));
    }

    [Fact]
    public void FindBestObjectSnap_Intersection_RespectsArcSweepBounds()
    {
        CadDocument doc = CadDocument.CreateDefault();
        // Upper semicircle (0..π) centered at (0, 0) R=2
        doc.AddEntity(new ArcEntity(Point2D.Zero, 2.0, 0.0, Math.PI));
        // Vertical line at x=0 from y=-3 to y=+3 (hits at (0, +2), NOT at (0, -2))
        doc.AddEntity(new LineEntity(new Point2D(0, -3), new Point2D(0, 3)));

        SnapResult? upperHit = SnapEngine.FindBestObjectSnap(doc, new Point2D(0.05, 1.95), 0.25, SnapType.Intersection);
        Assert.NotNull(upperHit);
        Assert.True(upperHit.Value.Point.ApproximatelyEquals(new Point2D(0.0, 2.0), 1e-6));

        SnapResult? lowerMiss = SnapEngine.FindBestObjectSnap(doc, new Point2D(0.05, -1.95), 0.25, SnapType.Intersection);
        Assert.Null(lowerMiss);
    }

    [Fact]
    public void FindBestObjectSnap_CenterQuadrantAndPerpendicular_WorkAndRespectExclusions()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var circle = new CircleEntity(new Point2D(5, 5), 2.0);
        var baseLine = new LineEntity(new Point2D(0, 0), new Point2D(10, 0));
        var hiddenLine = new LineEntity(new Point2D(0, 10), new Point2D(10, 10)) { LayerName = "Walls" };

        doc.AddEntity(circle);
        doc.AddEntity(baseLine);
        doc.AddEntity(hiddenLine);
        doc.GetLayer("Walls")!.IsVisible = false;

        SnapResult? center = SnapEngine.FindBestObjectSnap(doc, new Point2D(5.05, 4.95), 0.20, SnapType.Center);
        Assert.NotNull(center);
        Assert.True(center.Value.Point.ApproximatelyEquals(new Point2D(5, 5)));

        SnapResult? quad = SnapEngine.FindBestObjectSnap(doc, new Point2D(5.04, 6.95), 0.20, SnapType.Quadrant);
        Assert.NotNull(quad);
        Assert.True(quad.Value.Point.ApproximatelyEquals(new Point2D(5, 7)));

        SnapResult? perp = SnapEngine.FindBestObjectSnap(
            doc,
            new Point2D(4.05, 0.08),
            0.25,
            SnapType.Perpendicular,
            basePoint: new Point2D(4.0, 5.0));
        Assert.NotNull(perp);
        Assert.Equal(SnapType.Perpendicular, perp.Value.Type);
        Assert.True(perp.Value.Point.ApproximatelyEquals(new Point2D(4.0, 0.0)));

        // Hidden layer must not snap; excluded entity must not snap
        Assert.Null(SnapEngine.FindBestObjectSnap(doc, new Point2D(0, 10), 0.25));
        Assert.Null(SnapEngine.FindBestObjectSnap(doc, new Point2D(0, 0), 0.25, SnapType.Endpoint, excludeEntity: baseLine));
    }

    [Fact]
    public void ResolvePoint_AppliesOrthoAndGridSnapInPrecedence()
    {
        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(new LineEntity(new Point2D(2.0, 2.0), new Point2D(6.0, 2.0)));

        var options = new SnapOptions
        {
            IsObjectSnapEnabled = true,
            IsOrthoEnabled = true,
            IsGridSnapEnabled = true,
            GridSpacing = 0.50
        };

        // 1. OSNAP overrides Ortho and Grid Snap when within aperture
        SnapResolution osnapHit = SnapEngine.ResolvePoint(
            doc,
            new Point2D(2.04, 2.03),
            0.15,
            options,
            basePoint: new Point2D(0.0, 0.0));
        Assert.NotNull(osnapHit.ObjectSnap);
        Assert.True(osnapHit.Point.ApproximatelyEquals(new Point2D(2.0, 2.0)));

        // 2. Outside OSNAP: Ortho locks Y to basePoint (0.25), Grid Snap rounds free X to 0.50 step (3.50)
        SnapResolution orthoGrid = SnapEngine.ResolvePoint(
            doc,
            new Point2D(3.42, 0.90),
            0.15,
            options,
            basePoint: new Point2D(1.25, 0.25));
        Assert.Null(orthoGrid.ObjectSnap);
        Assert.True(orthoGrid.UsedOrtho);
        Assert.True(orthoGrid.UsedGridSnap);
        Assert.True(orthoGrid.Point.ApproximatelyEquals(new Point2D(3.50, 0.25)));
    }

    [Fact]
    public void FindBestObjectSnap_Intersection_DetectsCircleCircleAndCircleArcIntersections()
    {
        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(new CircleEntity(new Point2D(0, 0), 5.0));
        doc.AddEntity(new CircleEntity(new Point2D(6, 0), 5.0));
        doc.AddEntity(new ArcEntity(new Point2D(0, 6), 5.0, -Math.PI, Math.PI));

        SnapResult? circleCircle = SnapEngine.FindBestObjectSnap(doc, new Point2D(3.05, -3.95), 0.25, SnapType.Intersection);
        Assert.NotNull(circleCircle);
        Assert.Equal(SnapType.Intersection, circleCircle.Value.Type);
        Assert.True(circleCircle.Value.Point.ApproximatelyEquals(new Point2D(3.0, -4.0), 1e-6));

        SnapResult? circleArc = SnapEngine.FindBestObjectSnap(doc, new Point2D(3.95, 2.95), 0.25, SnapType.Intersection);
        Assert.NotNull(circleArc);
        Assert.Equal(SnapType.Intersection, circleArc.Value.Type);
        Assert.True(circleArc.Value.Point.ApproximatelyEquals(new Point2D(4.0, 3.0), 1e-6));
    }
}
