using System.Windows.Input;
using SpearCAD.App.Tools;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public class Phase8Tests
{
    [Fact]
    public void ExtendEngine_ExtendsBothEndsToClosestLineBoundary_AndSkipsAlreadyTouching()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var target = new LineEntity(new Point2D(2, 0), new Point2D(4, 0));
        var closeRight = new LineEntity(new Point2D(6, -2), new Point2D(6, 2));
        var farRight = new LineEntity(new Point2D(9, -2), new Point2D(9, 2));
        var leftBoundary = new LineEntity(new Point2D(0, -2), new Point2D(0, 2));
        var touchingRight = new LineEntity(new Point2D(4, -1), new Point2D(4, 1));

        doc.AddEntity(target);
        doc.AddEntity(closeRight);
        doc.AddEntity(farRight);
        doc.AddEntity(leftBoundary);
        doc.AddEntity(touchingRight);

        // Extend End picks closest boundary beyond End (x=6, skipping touching x=4 and farther x=9)
        Assert.True(ExtendEngine.TryExtend(doc, new Point2D(3.8, 0.0), 0.1, out ExtendResult? endResult));
        Assert.NotNull(endResult);
        Assert.Same(target, endResult!.TargetLine);
        Assert.True(endResult.ExtendEnd);
        Assert.True(endResult.OriginalEndpoint.ApproximatelyEquals(new Point2D(4, 0)));
        Assert.True(endResult.NewEndpoint.ApproximatelyEquals(new Point2D(6, 0)));

        // Extend Start picks leftBoundary at x=0
        Assert.True(ExtendEngine.TryExtend(doc, new Point2D(2.2, 0.0), 0.1, out ExtendResult? startResult));
        Assert.NotNull(startResult);
        Assert.False(startResult!.ExtendEnd);
        Assert.True(startResult.OriginalEndpoint.ApproximatelyEquals(new Point2D(2, 0)));
        Assert.True(startResult.NewEndpoint.ApproximatelyEquals(new Point2D(0, 0)));
    }

    [Fact]
    public void ExtendEngine_SupportsRectanglePolylineCircleArc_LockedRules_AndMiss()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var lineToRect = new LineEntity(new Point2D(0, 1), new Point2D(2, 1));
        var rect = new RectangleEntity(new Point2D(5, 0), 3, 2);
        doc.AddEntity(lineToRect);
        doc.AddEntity(rect);

        Assert.True(ExtendEngine.TryExtend(doc, new Point2D(1.8, 1), 0.1, out ExtendResult? rectHit));
        Assert.True(rectHit!.NewEndpoint.ApproximatelyEquals(new Point2D(5, 1)));

        // Extend to circle
        var circleDoc = CadDocument.CreateDefault();
        var lineToCircle = new LineEntity(new Point2D(0, 0), new Point2D(1, 0));
        var circle = new CircleEntity(new Point2D(5, 0), 2.0);
        circleDoc.AddEntity(lineToCircle);
        circleDoc.AddEntity(circle);

        Assert.True(ExtendEngine.TryExtend(circleDoc, new Point2D(0.9, 0), 0.1, out ExtendResult? circleHit));
        Assert.True(circleHit!.NewEndpoint.ApproximatelyEquals(new Point2D(3, 0)));

        // Extend to polyline and arc
        var mixDoc = CadDocument.CreateDefault();
        var lineToArc = new LineEntity(new Point2D(0, 0), new Point2D(1, 0));
        var arc = new ArcEntity(new Point2D(5, 0), 1.0, Math.PI * 0.5, Math.PI); // passes through (4, 0)
        mixDoc.AddEntity(lineToArc);
        mixDoc.AddEntity(arc);
        Assert.True(ExtendEngine.TryExtend(mixDoc, new Point2D(0.9, 0), 0.1, out ExtendResult? arcHit));
        Assert.True(arcHit!.NewEndpoint.ApproximatelyEquals(new Point2D(4, 0)));

        var polyDoc = CadDocument.CreateDefault();
        var lineToPoly = new LineEntity(new Point2D(0, 2), new Point2D(1, 2));
        var poly = new PolylineEntity([new Point2D(3, 0), new Point2D(3, 4)]);
        polyDoc.AddEntity(lineToPoly);
        polyDoc.AddEntity(poly);
        Assert.True(ExtendEngine.TryExtend(polyDoc, new Point2D(0.9, 2), 0.1, out ExtendResult? polyHit));
        Assert.True(polyHit!.NewEndpoint.ApproximatelyEquals(new Point2D(3, 2)));

        // No boundary miss
        var emptyDoc = CadDocument.CreateDefault();
        var loneLine = new LineEntity(new Point2D(0, 0), new Point2D(2, 0));
        emptyDoc.AddEntity(loneLine);
        Assert.False(ExtendEngine.TryExtend(emptyDoc, new Point2D(1.9, 0), 0.1, out _));

        // Locked target cannot extend, but locked visible boundary CAN be extended to
        var lockDoc = CadDocument.CreateDefault();
        lockDoc.AddLayer(new CadLayer("LockedWalls", CadColor.Amber, 0.25, isLocked: true));
        var lockedTarget = new LineEntity(new Point2D(0, 0), new Point2D(1, 0)) { LayerName = "LockedWalls" };
        var unlockedTarget = new LineEntity(new Point2D(0, 2), new Point2D(1, 2));
        var lockedBoundary = new LineEntity(new Point2D(4, -1), new Point2D(4, 5)) { LayerName = "LockedWalls" };
        lockDoc.AddEntity(lockedTarget);
        lockDoc.AddEntity(unlockedTarget);
        lockDoc.AddEntity(lockedBoundary);

        Assert.False(ExtendEngine.TryExtend(lockDoc, new Point2D(0.9, 0), 0.1, out _));
        Assert.True(ExtendEngine.TryExtend(lockDoc, new Point2D(0.9, 2), 0.1, out ExtendResult? lockedBoundHit));
        Assert.True(lockedBoundHit!.NewEndpoint.ApproximatelyEquals(new Point2D(4, 2)));
    }

    [Fact]
    public void TryComputeArcFromThreePoints_HandlesCcwCwSeamWrapOffOriginAndCollinear()
    {
        // CCW semicircle centered at (0,0), r=2
        Assert.True(GeometryMath.TryComputeArcFromThreePoints(
            new Point2D(2, 0),
            new Point2D(0, 2),
            new Point2D(-2, 0),
            out Point2D c1, out double r1, out double s1, out double sw1));
        Assert.True(c1.ApproximatelyEquals(Point2D.Zero, 1e-6));
        Assert.Equal(2.0, r1, 6);
        Assert.Equal(0.0, s1, 6);
        Assert.True(sw1 > 0);
        Assert.Equal(Math.PI, sw1, 6);

        // CW arc centered at (3,4), r=2 from East (0°) through South (270°) to West (180°)
        Assert.True(GeometryMath.TryComputeArcFromThreePoints(
            new Point2D(5, 4),
            new Point2D(3, 2),
            new Point2D(1, 4),
            out Point2D c2, out double r2, out double s2, out double sw2));
        Assert.True(c2.ApproximatelyEquals(new Point2D(3, 4), 1e-6));
        Assert.Equal(2.0, r2, 6);
        Assert.Equal(0.0, s2, 6);
        Assert.True(sw2 < 0);
        Assert.Equal(-Math.PI, sw2, 6);

        // Seam-wrapping CCW arc from 315° through 0° to 45°
        Point2D pStart = Point2D.Zero + Vector2D.FromAngle(GeometryMath.DegreesToRadians(315));
        Point2D pMid = new(1, 0);
        Point2D pEnd = Point2D.Zero + Vector2D.FromAngle(GeometryMath.DegreesToRadians(45));
        Assert.True(GeometryMath.TryComputeArcFromThreePoints(
            pStart, pMid, pEnd,
            out Point2D c3, out double r3, out double s3, out double sw3));
        Assert.True(c3.ApproximatelyEquals(Point2D.Zero, 1e-6));
        Assert.Equal(1.0, r3, 6);
        Assert.Equal(GeometryMath.DegreesToRadians(315), s3, 6);
        Assert.Equal(Math.PI * 0.5, sw3, 6);

        // Collinear rejection
        Assert.False(GeometryMath.TryComputeArcFromThreePoints(
            new Point2D(0, 0), new Point2D(2, 2), new Point2D(4, 4),
            out _, out _, out _, out _));

        // Coincident rejection
        Assert.False(GeometryMath.TryComputeArcFromThreePoints(
            new Point2D(1, 1), new Point2D(1, 1), new Point2D(3, 0),
            out _, out _, out _, out _));
    }

    [Fact]
    public void ArcTool_TabFlipsDirection_AndThreePointCreatesExactArc()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var committed = new List<CadEntity>();
        ToolContext ctx = CreateTestContext(doc, committed);

        var arcTool = new ArcTool();
        arcTool.OnMouseDown(Point2D.Zero, ToolMouseButton.Left, ctx);
        arcTool.OnMouseDown(new Point2D(0.9, 0), ToolMouseButton.Left, ctx);
        Assert.False(arcTool.IsClockwise);

        Assert.True(arcTool.OnKeyDown(Key.Tab, ctx));
        Assert.True(arcTool.IsClockwise);

        arcTool.OnMouseDown(new Point2D(0, 0.9), ToolMouseButton.Left, ctx);
        var cwArc = Assert.IsType<ArcEntity>(Assert.Single(committed));
        Assert.True(cwArc.SweepAngle < 0);
        Assert.Equal(-1.5 * Math.PI, cwArc.SweepAngle, 6);

        // 3-Point mode
        committed.Clear();
        arcTool.Mode = ArcCreationMode.ThreePoint;
        arcTool.OnMouseDown(new Point2D(2, 0), ToolMouseButton.Left, ctx);
        arcTool.OnMouseDown(new Point2D(0, 2), ToolMouseButton.Left, ctx);
        arcTool.OnMouseDown(new Point2D(-2, 0), ToolMouseButton.Left, ctx);
        var threePtArc = Assert.IsType<ArcEntity>(Assert.Single(committed));
        Assert.True(threePtArc.Center.ApproximatelyEquals(Point2D.Zero, 1e-6));
        Assert.Equal(2.0, threePtArc.Radius, 6);
    }

    [Fact]
    public void DimensionEntity_UnitSuffixFormatting_JsonRoundTrip_AndChainMode()
    {
        var dim = new DimensionEntity(new Point2D(0, 0), new Point2D(3.9, 0), new Point2D(1.95, -0.5), DimensionMode.Horizontal);
        Assert.False(dim.ShowUnitSuffix);
        Assert.Equal("3.90", dim.FormattedText);

        var withSuffix = (DimensionEntity)dim.Clone();
        withSuffix.ShowUnitSuffix = true;
        Assert.Equal("3.90 m", withSuffix.FormattedText);

        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(dim);
        doc.AddEntity(withSuffix);

        CadDocument loaded = SpearCadSerializer.Deserialize(SpearCadSerializer.Serialize(doc));
        var d1 = Assert.IsType<DimensionEntity>(loaded.Entities[0]);
        var d2 = Assert.IsType<DimensionEntity>(loaded.Entities[1]);
        Assert.False(d1.ShowUnitSuffix);
        Assert.Equal("3.90", d1.FormattedText);
        Assert.True(d2.ShowUnitSuffix);
        Assert.Equal("3.90 m", d2.FormattedText);

        // Chain mode: 1.50 | 1.20 | 2.85 on the same Y = -0.75 alignment line
        CadDocument chainDoc = CadDocument.CreateDefault();
        var committed = new List<CadEntity>();
        ToolContext ctx = CreateTestContext(chainDoc, committed);

        var dimTool = new DimensionTool { Mode = DimensionMode.Horizontal };
        Assert.True(dimTool.OnKeyDown(Key.C, ctx));
        Assert.True(dimTool.IsChainMode);

        dimTool.OnMouseDown(new Point2D(0.0, 0.0), ToolMouseButton.Left, ctx);
        dimTool.OnMouseDown(new Point2D(1.5, 0.0), ToolMouseButton.Left, ctx);
        dimTool.OnMouseDown(new Point2D(0.75, -0.75), ToolMouseButton.Left, ctx); // Commit 1.50
        dimTool.OnMouseDown(new Point2D(2.7, 0.0), ToolMouseButton.Left, ctx);   // Chain 1.20
        dimTool.OnMouseDown(new Point2D(5.55, 0.0), ToolMouseButton.Left, ctx);  // Chain 2.85

        Assert.Equal(3, committed.Count);
        var c1 = (DimensionEntity)committed[0];
        var c2 = (DimensionEntity)committed[1];
        var c3 = (DimensionEntity)committed[2];

        Assert.Equal("1.50", c1.FormattedText);
        Assert.Equal("1.20", c2.FormattedText);
        Assert.Equal("2.85", c3.FormattedText);
        Assert.Equal(-0.75, c1.ComputeLayout().DimStart.Y, 6);
        Assert.Equal(-0.75, c2.ComputeLayout().DimStart.Y, 6);
        Assert.Equal(-0.75, c3.ComputeLayout().DimStart.Y, 6);
        Assert.True(c2.Point1.ApproximatelyEquals(c1.Point2));
        Assert.True(c3.Point1.ApproximatelyEquals(c2.Point2));
    }

    [Fact]
    public void TextEntity_CenterAlignment_CentersBoundsHitTestAndRoundTripsJson()
    {
        var axisLabel = new TextEntity(
            new Point2D(5.0, 10.0),
            "A",
            textHeight: 0.40,
            rotationRadians: 0.0,
            alignment: TextAlignment.Center)
        {
            MeasuredWidthWorld = 0.30,
            LayerName = "Text"
        };

        BoundingBox2D box = axisLabel.GetBoundingBox();
        Assert.Equal(4.85, box.MinX, 6);
        Assert.Equal(5.15, box.MaxX, 6);
        Assert.Equal(9.80, box.MinY, 6);
        Assert.Equal(10.20, box.MaxY, 6);
        Assert.True(axisLabel.HitTest(new Point2D(4.9, 10.0), 0.01));
        Assert.False(axisLabel.HitTest(new Point2D(5.3, 10.0), 0.01));

        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(axisLabel);
        CadDocument loaded = SpearCadSerializer.Deserialize(SpearCadSerializer.Serialize(doc));
        var loadedText = Assert.IsType<TextEntity>(loaded.Entities[0]);
        Assert.Equal(TextAlignment.Center, loadedText.Alignment);
        Assert.Equal("A", loadedText.Content);
    }

    private static ToolContext CreateTestContext(CadDocument doc, List<CadEntity> committed) => new()
    {
        Document = doc,
        GetWorldHitTolerance = () => 0.1,
        GetSelectedEntities = () => Array.Empty<CadEntity>(),
        SetSelection = _ => { },
        ToggleSelection = _ => { },
        ClearSelection = () => { },
        IsShiftDown = () => false,
        WorldToScreen = p => p,
        ExecuteCommand = cmd => cmd.Execute(),
        CommitEntity = entity =>
        {
            doc.AddEntity(entity);
            committed.Add(entity);
        },
        NotifyEntityModified = () => { },
        RequestRedraw = () => { },
        NotifyPromptChanged = () => { },
        NotifyLockedLayerBlocked = () => { }
    };
}
