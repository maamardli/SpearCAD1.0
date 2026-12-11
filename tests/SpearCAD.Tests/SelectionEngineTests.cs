using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Selection;
using Xunit;

namespace SpearCAD.Tests;

public class SelectionEngineTests
{
    [Fact]
    public void WindowSelection_SelectsOnlyCompletelyEnclosedEntities()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var insideLine = new LineEntity(new Point2D(1, 1), new Point2D(3, 3));
        var partialLine = new LineEntity(new Point2D(2, 2), new Point2D(8, 2));
        var insideCircle = new CircleEntity(new Point2D(2.5, 2.5), 1.0);
        var overlappingRect = new RectangleEntity(new Point2D(4, 1), 3, 2);

        doc.AddEntity(insideLine);
        doc.AddEntity(partialLine);
        doc.AddEntity(insideCircle);
        doc.AddEntity(overlappingRect);

        var box = new BoundingBox2D(0, 0, 5, 5);
        IReadOnlyList<CadEntity> windowHits = SelectionEngine.SelectByBox(doc, box, SelectionMode.Window);

        Assert.Equal(2, windowHits.Count);
        Assert.Contains(insideLine, windowHits);
        Assert.Contains(insideCircle, windowHits);
        Assert.DoesNotContain(partialLine, windowHits);
        Assert.DoesNotContain(overlappingRect, windowHits);
    }

    [Fact]
    public void CrossingSelection_SelectsEnclosedAndIntersectedEntities_WithoutFalseBoundingBoxPositives()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var insideLine = new LineEntity(new Point2D(2, 2), new Point2D(3, 3));
        var crossingLine = new LineEntity(new Point2D(4, 2), new Point2D(9, 2));
        // Diagonal line from (0, 10) to (10, 0) (x + y = 10): its bbox [0..10, 0..10] overlaps
        // [0.5..4.5, 0.5..4.5] (where max x + y = 9 < 10), yet the segment never touches the marquee!
        var nonTouchingDiagonal = new LineEntity(new Point2D(0, 10), new Point2D(10, 0));
        // Large outer rectangle enclosing the marquee box without any edge touching the marquee
        var enclosingHollowRect = new RectangleEntity(new Point2D(-5, -5), 20, 20);
        // Large circle enclosing the marquee box without circumference touching the marquee
        var enclosingCircle = new CircleEntity(new Point2D(2.5, 2.5), 10.0);

        doc.AddEntity(insideLine);
        doc.AddEntity(crossingLine);
        doc.AddEntity(nonTouchingDiagonal);
        doc.AddEntity(enclosingHollowRect);
        doc.AddEntity(enclosingCircle);

        var marquee = new BoundingBox2D(0.5, 0.5, 4.5, 4.5);
        IReadOnlyList<CadEntity> crossingHits = SelectionEngine.SelectByBox(doc, marquee, SelectionMode.Crossing);

        Assert.Equal(2, crossingHits.Count);
        Assert.Contains(insideLine, crossingHits);
        Assert.Contains(crossingLine, crossingHits);
        Assert.DoesNotContain(nonTouchingDiagonal, crossingHits);
        Assert.DoesNotContain(enclosingHollowRect, crossingHits);
        Assert.DoesNotContain(enclosingCircle, crossingHits);
    }

    [Fact]
    public void SelectByBox_SkipsLockedAndHiddenLayers()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var normalLine = new LineEntity(new Point2D(1, 1), new Point2D(2, 2)) { LayerName = "0" };
        var lockedLine = new LineEntity(new Point2D(1, 1), new Point2D(2, 2)) { LayerName = "Walls" };
        var hiddenLine = new LineEntity(new Point2D(1, 1), new Point2D(2, 2)) { LayerName = "Dimensions" };

        doc.AddEntity(normalLine);
        doc.AddEntity(lockedLine);
        doc.AddEntity(hiddenLine);

        doc.GetLayer("Walls")!.IsLocked = true;
        doc.GetLayer("Dimensions")!.IsVisible = false;

        var box = new BoundingBox2D(0, 0, 5, 5);
        IReadOnlyList<CadEntity> hits = SelectionEngine.SelectByBox(doc, box, SelectionMode.Window);

        Assert.Single(hits);
        Assert.Same(normalLine, hits[0]);
    }

    [Fact]
    public void CrossingSelection_DetectsArcAndPolylineIntersections()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var arc = new ArcEntity(new Point2D(0, 0), 5.0, 0.0, Math.PI * 0.5);
        var poly = new PolylineEntity([new Point2D(10, 0), new Point2D(14, 4), new Point2D(18, 0)], isClosed: false);

        doc.AddEntity(arc);
        doc.AddEntity(poly);

        // Box crossing the arc's upper-right curve near (3.53, 3.53)
        var arcBox = new BoundingBox2D(2.5, 2.5, 4.5, 4.5);
        Assert.Single(SelectionEngine.SelectByBox(doc, arcBox, SelectionMode.Crossing));
        Assert.Empty(SelectionEngine.SelectByBox(doc, arcBox, SelectionMode.Window));

        // Box crossing only the polyline segment
        var polyBox = new BoundingBox2D(11, 0.5, 13, 2.5);
        IReadOnlyList<CadEntity> polyHits = SelectionEngine.SelectByBox(doc, polyBox, SelectionMode.Crossing);
        Assert.Single(polyHits);
        Assert.Same(poly, polyHits[0]);
    }
}
