using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using Xunit;

namespace SpearCAD.Tests;

public class EntityGeometryTests
{
    [Fact]
    public void LineEntity_HitTestGripsAndClone_WorkCorrectly()
    {
        var line = new LineEntity(new Point2D(0, 0), new Point2D(4, 0))
        {
            LayerName = "Walls",
            ColorOverride = CadColor.Amber
        };

        Assert.Equal(4.0, line.Length, 9);
        Assert.True(line.HitTest(new Point2D(2, 0.05), 0.1));
        Assert.False(line.HitTest(new Point2D(2, 0.2), 0.1));

        // Drag midpoint grip (index 2) up by +3m
        line.MoveGripPoint(2, new Point2D(2, 3));
        Assert.True(line.Start.ApproximatelyEquals(new Point2D(0, 3)));
        Assert.True(line.End.ApproximatelyEquals(new Point2D(4, 3)));

        var clone = (LineEntity)line.Clone();
        Assert.NotEqual(line.Id, clone.Id);
        Assert.Equal("Walls", clone.LayerName);
        Assert.Equal(CadColor.Amber, clone.ColorOverride);

        clone.MoveGripPoint(0, new Point2D(-1, -1));
        Assert.True(line.Start.ApproximatelyEquals(new Point2D(0, 3))); // Original unaffected
    }

    [Fact]
    public void RectangleEntity_PreservesCornerWidthHeight_AndNormalizesFlippedGrips()
    {
        RectangleEntity rect = RectangleEntity.FromOppositeCorners(new Point2D(5, 4), new Point2D(1, 1));
        Assert.Equal(new Point2D(1, 1), rect.Corner);
        Assert.Equal(4.0, rect.Width, 9);
        Assert.Equal(3.0, rect.Height, 9);
        Assert.Equal(4, rect.GetGripPoints().Count);

        // Hit-testing perimeter works, center interior does not hit wireframe outline
        Assert.True(rect.HitTest(new Point2D(3, 1.04), 0.05));
        Assert.False(rect.HitTest(new Point2D(3, 2.5), 0.05));

        // Dragging TopRight grip (index 2) past BottomLeft flips and re-normalizes cleanly
        rect.MoveGripPoint(2, new Point2D(-2, -1));
        Assert.Equal(new Point2D(-2, -1), rect.Corner);
        Assert.Equal(3.0, rect.Width, 9);
        Assert.Equal(2.0, rect.Height, 9);
    }

    [Fact]
    public void PolylineEntity_OpenAndClosed_ComputeLengthAndHitTest()
    {
        var poly = new PolylineEntity([new Point2D(0, 0), new Point2D(3, 0), new Point2D(3, 4)], isClosed: false);
        Assert.Equal(2, poly.SegmentCount);
        Assert.Equal(7.0, poly.TotalLength, 9);
        Assert.False(poly.HitTest(new Point2D(1.5, 2.0), 0.1)); // Closing hypotenuse not active yet

        poly.IsClosed = true;
        Assert.Equal(3, poly.SegmentCount);
        Assert.Equal(12.0, poly.TotalLength, 9);
        Assert.True(poly.HitTest(new Point2D(1.5, 2.0), 0.1)); // Closing edge (3,4)->(0,0) passes through (1.5,2)

        poly.MoveGripPoint(1, new Point2D(6, 0));
        Assert.Equal(new Point2D(6, 0), poly.Vertices[1]);
    }

    [Fact]
    public void CircleEntity_BoundingBoxHitTestAndRadiusGrip_WorkCorrectly()
    {
        var circle = new CircleEntity(new Point2D(2, 3), 5.0);
        Assert.Equal(new BoundingBox2D(-3, -2, 7, 8), circle.GetBoundingBox());
        Assert.True(circle.HitTest(new Point2D(7.05, 3), 0.1));
        Assert.False(circle.HitTest(new Point2D(2, 3), 0.1)); // Center is not on circumference

        // Drag East grip (index 1) to (10, 3) => radius becomes 8
        circle.MoveGripPoint(1, new Point2D(10, 3));
        Assert.Equal(8.0, circle.Radius, 9);
    }

    [Fact]
    public void ArcEntity_BoundingBoxIncludesCardinalExtrema_AndGripsUpdateAngles()
    {
        // Arc from 45° to 135° (crosses +Y cardinal extrema at 90°)
        var arc = new ArcEntity(Point2D.Zero, 2.0, Math.PI * 0.25, Math.PI * 0.5);
        BoundingBox2D box = arc.GetBoundingBox();

        Assert.Equal(2.0, box.MaxY, 6); // Includes (0, 2) at 90°!
        Assert.Equal(Math.Sqrt(2.0), box.MaxX, 6);
        Assert.Equal(-Math.Sqrt(2.0), box.MinX, 6);

        Assert.True(arc.HitTest(new Point2D(0, 2.04), 0.05));
        Assert.False(arc.HitTest(new Point2D(0, -2.0), 0.05));
        Assert.Equal(3, arc.GetGripPoints().Count);

        // Drag midpoint grip (index 1) to radius 4
        arc.MoveGripPoint(1, new Point2D(0, 4));
        Assert.Equal(4.0, arc.Radius, 9);

        // Drag endpoint grip (index 2) to 180° (π rad)
        arc.MoveGripPoint(2, new Point2D(-4, 0));
        Assert.Equal(Math.PI * 0.75, arc.SweepAngle, 6);
    }
}
