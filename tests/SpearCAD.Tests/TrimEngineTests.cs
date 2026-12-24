using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using Xunit;

namespace SpearCAD.Tests;

public class TrimEngineTests
{
    [Fact]
    public void TrimLine_BetweenTwoJambLines_SplitsIntoTwoSegmentsWithDoorOpening()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var wall = new LineEntity(new Point2D(0, 0), new Point2D(6, 0)) { LayerName = "Walls" };
        var jamb1 = new LineEntity(new Point2D(2.0, -0.5), new Point2D(2.0, 0.5)) { LayerName = "Doors_Windows" };
        var jamb2 = new LineEntity(new Point2D(2.9, -0.5), new Point2D(2.9, 0.5)) { LayerName = "Doors_Windows" };

        doc.AddEntity(wall);
        doc.AddEntity(jamb1);
        doc.AddEntity(jamb2);

        Assert.True(TrimEngine.TryTrim(doc, new Point2D(2.45, 0.02), 0.1, out TrimResult? result));
        Assert.NotNull(result);
        Assert.Same(wall, result.TargetEntity);
        Assert.True(result.CutStart.ApproximatelyEquals(new Point2D(2.0, 0)));
        Assert.True(result.CutEnd.ApproximatelyEquals(new Point2D(2.9, 0)));

        Assert.Equal(2, result.ReplacementEntities.Count);
        var leftSeg = Assert.IsType<LineEntity>(result.ReplacementEntities[0]);
        var rightSeg = Assert.IsType<LineEntity>(result.ReplacementEntities[1]);

        Assert.True(leftSeg.Start.ApproximatelyEquals(new Point2D(0, 0)));
        Assert.True(leftSeg.End.ApproximatelyEquals(new Point2D(2.0, 0)));
        Assert.True(rightSeg.Start.ApproximatelyEquals(new Point2D(2.9, 0)));
        Assert.True(rightSeg.End.ApproximatelyEquals(new Point2D(6.0, 0)));
        Assert.Equal("Walls", leftSeg.LayerName);
    }

    [Fact]
    public void TrimLine_OverhangingStub_LeavesSingleTrimmedSegment()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var horizontal = new LineEntity(new Point2D(0, 2), new Point2D(5, 2));
        var verticalCutter = new LineEntity(new Point2D(3, 0), new Point2D(3, 4));
        doc.AddEntity(horizontal);
        doc.AddEntity(verticalCutter);

        // Click on overhanging right stub (x = 4.2)
        Assert.True(TrimEngine.TryTrim(doc, new Point2D(4.2, 2.0), 0.1, out TrimResult? result));
        Assert.NotNull(result);
        var kept = Assert.Single(result.ReplacementEntities);
        var keptLine = Assert.IsType<LineEntity>(kept);

        Assert.True(keptLine.Start.ApproximatelyEquals(new Point2D(0, 2)));
        Assert.True(keptLine.End.ApproximatelyEquals(new Point2D(3, 2)));
    }

    [Fact]
    public void TrimRectangle_AutoConvertsToFourLinesWithCutOpening_AndUndoRestoresRectangle()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        var roomWall = new RectangleEntity(new Point2D(0, 0), 5.0, 4.0) { LayerName = "Walls" };
        var jamb1 = new LineEntity(new Point2D(1.5, -0.5), new Point2D(1.5, 0.5)) { LayerName = "Doors_Windows" };
        var jamb2 = new LineEntity(new Point2D(2.4, -0.5), new Point2D(2.4, 0.5)) { LayerName = "Doors_Windows" };

        history.Execute(new AddEntitiesCommand(doc, [roomWall, jamb1, jamb2]));

        // Trim bottom edge between x=1.5 and x=2.4
        Assert.True(TrimEngine.TryTrim(doc, new Point2D(1.95, 0.0), 0.1, out TrimResult? result));
        Assert.NotNull(result);
        Assert.Same(roomWall, result.TargetEntity);
        Assert.Equal(5, result.ReplacementEntities.Count); // 3 untouched edges + 2 split bottom segments
        Assert.All(result.ReplacementEntities, e => Assert.IsType<LineEntity>(e));

        history.Execute(new ReplaceEntitiesCommand(doc, [result.TargetEntity], result.ReplacementEntities, "Trim"));
        Assert.Equal(7, doc.Entities.Count); // 2 jambs + 5 wall line segments
        Assert.DoesNotContain(roomWall, doc.Entities);

        // Undo must restore the exact original RectangleEntity
        Assert.True(history.Undo());
        Assert.Equal(3, doc.Entities.Count);
        Assert.Same(roomWall, doc.Entities[0]);
    }

    [Fact]
    public void Trim_RespectsLockedTargetRule_WhileUsingLockedVisibleCutter()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var lockedLine = new LineEntity(new Point2D(0, 0), new Point2D(4, 0)) { LayerName = "Walls" };
        var openLine = new LineEntity(new Point2D(2, -2), new Point2D(2, 2)) { LayerName = "0" };
        doc.AddEntity(lockedLine);
        doc.AddEntity(openLine);

        doc.GetLayer("Walls")!.IsLocked = true;

        // Locked target cannot be trimmed
        Assert.False(TrimEngine.TryTrim(doc, new Point2D(1, 0), 0.1, out _));

        // Unlocked line CAN be trimmed using the locked visible line as a cutting edge
        Assert.True(TrimEngine.TryTrim(doc, new Point2D(2, 1), 0.1, out TrimResult? result));
        Assert.NotNull(result);
        var kept = Assert.IsType<LineEntity>(Assert.Single(result.ReplacementEntities));
        Assert.True(kept.Start.ApproximatelyEquals(new Point2D(2, -2)));
        Assert.True(kept.End.ApproximatelyEquals(new Point2D(2, 0)));
    }

    [Fact]
    public void TrimPolyline_OpenAndClosedSegmentsBetweenJambs_SplitsClickedSegmentAndSupportsUndo()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        var openWall = new PolylineEntity(
            [new Point2D(0, 0), new Point2D(6, 0), new Point2D(6, 4)],
            isClosed: false)
        {
            LayerName = "Walls"
        };
        var jamb1 = new LineEntity(new Point2D(2.0, -0.5), new Point2D(2.0, 0.5)) { LayerName = "Doors_Windows" };
        var jamb2 = new LineEntity(new Point2D(2.9, -0.5), new Point2D(2.9, 0.5)) { LayerName = "Doors_Windows" };

        history.Execute(new AddEntitiesCommand(doc, [openWall, jamb1, jamb2]));

        Assert.True(TrimEngine.TryTrim(doc, new Point2D(2.45, 0.02), 0.1, out TrimResult? openResult));
        Assert.NotNull(openResult);
        Assert.Same(openWall, openResult.TargetEntity);
        Assert.True(openResult.CutStart.ApproximatelyEquals(new Point2D(2.0, 0)));
        Assert.True(openResult.CutEnd.ApproximatelyEquals(new Point2D(2.9, 0)));
        Assert.Equal(3, openResult.ReplacementEntities.Count);
        Assert.All(openResult.ReplacementEntities, e =>
        {
            var line = Assert.IsType<LineEntity>(e);
            Assert.Equal("Walls", line.LayerName);
        });

        history.Execute(new ReplaceEntitiesCommand(doc, [openResult.TargetEntity], openResult.ReplacementEntities, "Trim"));
        Assert.Equal(5, doc.Entities.Count);
        Assert.DoesNotContain(openWall, doc.Entities);

        // Undo restores the original PolylineEntity
        Assert.True(history.Undo());
        Assert.Equal(3, doc.Entities.Count);
        Assert.Same(openWall, doc.Entities[0]);

        // Closed polyline: trim the closing segment (from (0, 4) back to (0, 0))
        CadDocument closedDoc = CadDocument.CreateDefault();
        var closedWall = new PolylineEntity(
            [new Point2D(0, 0), new Point2D(5, 0), new Point2D(5, 4), new Point2D(0, 4)],
            isClosed: true)
        {
            LayerName = "Walls"
        };
        var cutA = new LineEntity(new Point2D(-0.5, 1.5), new Point2D(0.5, 1.5));
        var cutB = new LineEntity(new Point2D(-0.5, 2.5), new Point2D(0.5, 2.5));
        closedDoc.AddEntity(closedWall);
        closedDoc.AddEntity(cutA);
        closedDoc.AddEntity(cutB);

        Assert.True(TrimEngine.TryTrim(closedDoc, new Point2D(0.0, 2.0), 0.1, out TrimResult? closedResult));
        Assert.NotNull(closedResult);
        Assert.Equal(5, closedResult.ReplacementEntities.Count);
        Assert.All(closedResult.ReplacementEntities, e => Assert.IsType<LineEntity>(e));
    }

    [Fact]
    public void TrimCircle_BetweenTwoIntersections_ConvertsToArcWithCurvedPreviewAndUndo()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        // Circle at origin R=2 cut horizontally at y=0 -> intersections at (-2, 0) [π] and (2, 0) [0]
        var circle = new CircleEntity(Point2D.Zero, 2.0) { LayerName = "Doors_Windows" };
        var cutterLine = new LineEntity(new Point2D(-3, 0), new Point2D(3, 0)) { LayerName = "Walls" };
        history.Execute(new AddEntitiesCommand(doc, [circle, cutterLine]));

        // Click top semicircle at (0, 2) -> removes [0..π], keeps lower semicircle [π..2π]
        Assert.True(TrimEngine.TryTrim(doc, new Point2D(0.0, 2.02), 0.1, out TrimResult? result));
        Assert.NotNull(result);
        Assert.Same(circle, result.TargetEntity);
        var previewArc = Assert.IsType<ArcEntity>(result.CutPreviewEntity);
        Assert.Equal(Math.PI, previewArc.SweepAngle, 6);

        var remaining = Assert.IsType<ArcEntity>(Assert.Single(result.ReplacementEntities));
        Assert.Equal("Doors_Windows", remaining.LayerName);
        Assert.Equal(2.0, remaining.Radius, 6);
        Assert.Equal(Math.PI, remaining.StartAngle, 6);
        Assert.Equal(Math.PI, remaining.SweepAngle, 6);

        history.Execute(new ReplaceEntitiesCommand(doc, [result.TargetEntity], result.ReplacementEntities, "Trim"));
        Assert.Contains(remaining, doc.Entities);
        Assert.DoesNotContain(circle, doc.Entities);

        // Undo restores the original CircleEntity
        Assert.True(history.Undo());
        Assert.Contains(circle, doc.Entities);

        // Trim across the 0/2π seam: circle cut by vertical x=1 (hits at ±π/3) -> click (2, 0)
        CadDocument seamDoc = CadDocument.CreateDefault();
        var seamCircle = new CircleEntity(Point2D.Zero, 2.0);
        var verticalCut = new LineEntity(new Point2D(1.0, -3.0), new Point2D(1.0, 3.0));
        seamDoc.AddEntity(seamCircle);
        seamDoc.AddEntity(verticalCut);

        Assert.True(TrimEngine.TryTrim(seamDoc, new Point2D(2.0, 0.0), 0.1, out TrimResult? seamResult));
        Assert.NotNull(seamResult);
        var seamRemaining = Assert.IsType<ArcEntity>(Assert.Single(seamResult.ReplacementEntities));
        Assert.Equal(Math.PI / 3.0, seamRemaining.StartAngle, 6);
        Assert.Equal(4.0 * Math.PI / 3.0, seamRemaining.SweepAngle, 6);

        // Circle trimmed by another intersecting circle
        CadDocument ccDoc = CadDocument.CreateDefault();
        var c1 = new CircleEntity(new Point2D(0, 0), 5.0);
        var c2 = new CircleEntity(new Point2D(6, 0), 5.0);
        ccDoc.AddEntity(c1);
        ccDoc.AddEntity(c2);

        Assert.True(TrimEngine.TryTrim(ccDoc, new Point2D(5.0, 0.0), 0.1, out TrimResult? ccResult));
        Assert.NotNull(ccResult);
        var ccArc = Assert.IsType<ArcEntity>(Assert.Single(ccResult.ReplacementEntities));
        Assert.True(ccArc.SweepAngle > Math.PI);
    }

    [Fact]
    public void TrimCircle_WithSingleIntersection_ReturnsFalse()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var circle = new CircleEntity(Point2D.Zero, 2.0);
        // Tangent line at x = 2 touches only at (2, 0)
        var tangentLine = new LineEntity(new Point2D(2.0, -3.0), new Point2D(2.0, 3.0));
        doc.AddEntity(circle);
        doc.AddEntity(tangentLine);

        Assert.False(TrimEngine.TryTrim(doc, new Point2D(-2.0, 0.0), 0.1, out _));
    }

    [Fact]
    public void TrimArc_CcwCwAndSequentialFromCircleTrim_SplitsCleanly()
    {
        // 1. Interior cut on a CCW semicircle (0..π) by lines at x=1 and x=-1 -> splits into 2 arcs
        CadDocument doc = CadDocument.CreateDefault();
        var arc = new ArcEntity(Point2D.Zero, 2.0, 0.0, Math.PI) { LayerName = "Walls" };
        var rightCut = new LineEntity(new Point2D(1.0, 0.0), new Point2D(1.0, 3.0));
        var leftCut = new LineEntity(new Point2D(-1.0, 0.0), new Point2D(-1.0, 3.0));
        doc.AddEntity(arc);
        doc.AddEntity(rightCut);
        doc.AddEntity(leftCut);

        Assert.True(TrimEngine.TryTrim(doc, new Point2D(0.0, 2.0), 0.1, out TrimResult? interiorResult));
        Assert.NotNull(interiorResult);
        Assert.Equal(2, interiorResult.ReplacementEntities.Count);
        var firstArc = Assert.IsType<ArcEntity>(interiorResult.ReplacementEntities[0]);
        var secondArc = Assert.IsType<ArcEntity>(interiorResult.ReplacementEntities[1]);
        Assert.Equal("Walls", firstArc.LayerName);
        Assert.Equal(0.0, firstArc.StartAngle, 6);
        Assert.Equal(Math.PI / 3.0, firstArc.SweepAngle, 6);
        Assert.Equal(2.0 * Math.PI / 3.0, secondArc.StartAngle, 6);
        Assert.Equal(Math.PI / 3.0, secondArc.SweepAngle, 6);

        // 2. Clockwise (negative sweep) overhanging end trim -> leaves 1 CW arc
        CadDocument cwDoc = CadDocument.CreateDefault();
        var cwArc = new ArcEntity(Point2D.Zero, 2.0, Math.PI * 0.5, -Math.PI);
        var horizCut = new LineEntity(new Point2D(-1.0, 0.0), new Point2D(3.0, 0.0));
        cwDoc.AddEntity(cwArc);
        cwDoc.AddEntity(horizCut);

        // Click lower CW quarter (angle -π/4) -> trims [0..-π/2], leaving [π/2..0]
        Assert.True(TrimEngine.TryTrim(cwDoc, new Point2D(Math.Sqrt(2.0), -Math.Sqrt(2.0)), 0.1, out TrimResult? cwResult));
        Assert.NotNull(cwResult);
        var keptCw = Assert.IsType<ArcEntity>(Assert.Single(cwResult.ReplacementEntities));
        Assert.Equal(Math.PI * 0.5, keptCw.StartAngle, 6);
        Assert.Equal(-Math.PI * 0.5, keptCw.SweepAngle, 6);

        // 3. Sequential trim: circle -> arc, then trim overhanging half of that arc
        CadDocument seqDoc = CadDocument.CreateDefault();
        var seqCircle = new CircleEntity(Point2D.Zero, 2.0);
        var cutX = new LineEntity(new Point2D(-3, 0), new Point2D(3, 0));
        var cutY = new LineEntity(new Point2D(0, -3), new Point2D(0, 3));
        seqDoc.AddEntity(seqCircle);
        seqDoc.AddEntity(cutX);
        seqDoc.AddEntity(cutY);

        Assert.True(TrimEngine.TryTrim(seqDoc, new Point2D(Math.Sqrt(2.0), Math.Sqrt(2.0)), 0.1, out TrimResult? step1));
        Assert.NotNull(step1);
        seqDoc.RemoveEntity(seqCircle.Id);
        foreach (CadEntity e in step1.ReplacementEntities) seqDoc.AddEntity(e);

        // Now trim the [π/2..π] quadrant of the remaining 270° arc by clicking (-√2, √2)
        Assert.True(TrimEngine.TryTrim(seqDoc, new Point2D(-Math.Sqrt(2.0), Math.Sqrt(2.0)), 0.1, out TrimResult? step2));
        Assert.NotNull(step2);
        var finalArc = Assert.IsType<ArcEntity>(Assert.Single(step2.ReplacementEntities));
        Assert.Equal(Math.PI, finalArc.SweepAngle, 6);
    }
}
