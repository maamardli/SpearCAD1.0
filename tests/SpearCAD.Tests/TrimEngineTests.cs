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
}
