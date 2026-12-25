using SpearCAD.App.Export;
using SpearCAD.App.Rendering;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Selection;
using SpearCAD.Core.Snapping;
using Xunit;

namespace SpearCAD.Tests;

public class Bundle3CoreAndPerfTests
{
    [Fact]
    public void GeometryMath_ThreePointArc_AccurateAtLargeUtmCoordinates()
    {
        var origin = new Point2D(500_000.0, 4_000_000.0);
        var start = new Point2D(origin.X + 2.0, origin.Y);
        var through = new Point2D(origin.X, origin.Y + 2.0);
        var end = new Point2D(origin.X - 2.0, origin.Y);

        Assert.True(GeometryMath.TryComputeArcFromThreePoints(
            start, through, end,
            out Point2D center, out double radius, out double startAngle, out double sweepAngle));

        Assert.Equal(origin.X, center.X, 6);
        Assert.Equal(origin.Y, center.Y, 6);
        Assert.Equal(2.0, radius, 6);
        Assert.Equal(0.0, startAngle, 6);
        Assert.Equal(Math.PI, sweepAngle, 6);
    }

    [Fact]
    public void GeometryMath_IntersectRayWithCircle_NormalizesNonUnitAndRejectsZero()
    {
        var center = new Point2D(5.0, 0.0);
        Assert.Empty(GeometryMath.IntersectRayWithCircle(center, Vector2D.Zero, center, 2.0));

        IReadOnlyList<(double Distance, Point2D Point)> hits =
            GeometryMath.IntersectRayWithCircle(Point2D.Zero, new Vector2D(10.0, 0.0), center, 2.0);
        Assert.Equal(2, hits.Count);
        Assert.Equal(3.0, hits[0].Distance, 6);
        Assert.Equal(7.0, hits[1].Distance, 6);
    }

    [Fact]
    public void BoundingBoxAndEntities_HandleNaN_StaleTextWidth_ArcCollapse_AndWideDimensions()
    {
        // BoundingBox2D NaN resilience
        var nanBox = new BoundingBox2D(double.NaN, 0, 1, 1);
        Assert.True(nanBox.IsEmpty);
        BoundingBox2D valid = BoundingBox2D.Empty.Union(new Point2D(double.NaN, 5)).Union(new Point2D(2, 3));
        Assert.False(valid.IsEmpty);
        Assert.Equal(2.0, valid.MinX, 6);

        // NaN setter guards
        var rect = new RectangleEntity(Point2D.Zero, 4.0, 3.0) { Width = double.NaN, Height = double.PositiveInfinity };
        Assert.Equal(4.0, rect.Width, 6);
        Assert.Equal(3.0, rect.Height, 6);

        var circle = new CircleEntity(Point2D.Zero, 2.5) { Radius = double.NaN };
        Assert.Equal(2.5, circle.Radius, 6);

        // TextEntity auto-invalidates MeasuredWidthWorld on Content or TextHeight edit
        var text = new TextEntity(Point2D.Zero, "Salon", 0.30) { MeasuredWidthWorld = 1.5 };
        text.Content = "Chambre Principale";
        Assert.Null(text.MeasuredWidthWorld);
        text.MeasuredWidthWorld = 3.2;
        text.TextHeight = 0.50;
        Assert.Null(text.MeasuredWidthWorld);

        // ArcEntity grip collapse does not explode to 2π
        var arc = new ArcEntity(Point2D.Zero, 2.0, 0.0, Math.PI * 0.5);
        double originalSweep = arc.SweepAngle;
        arc.MoveGripPoint(2, new Point2D(2.0, 0.0));
        Assert.Equal(originalSweep, arc.SweepAngle, 6);

        // DimensionEntity wide label included in bbox and HitTest
        var dim = new DimensionEntity(Point2D.Zero, new Point2D(12.34, 0), new Point2D(6.17, -1.0), DimensionMode.Horizontal)
        {
            TextHeight = 0.50,
            ShowUnitSuffix = true
        };
        DimensionLayout layout = dim.ComputeLayout();
        Assert.True(dim.HitTest(layout.TextAnchor + new Vector2D(1.0, 0.2), 0.05));
    }

    [Fact]
    public void ModifySelectionAndSnap_FixesMirrorTrimOffsetSelectionAndSnapBugs()
    {
        // 1. Mirror DimensionEntity across 45° swaps Horizontal <-> Vertical
        var dimH = new DimensionEntity(new Point2D(0, 0), new Point2D(4, 0), new Point2D(2, -1), DimensionMode.Horizontal);
        var mirrored45 = (DimensionEntity)GeometryTransformEngine.Mirror(dimH, Point2D.Zero, new Point2D(1, 1));
        Assert.Equal(DimensionMode.Vertical, mirrored45.Mode);
        Assert.Equal(4.0, mirrored45.MeasuredDistance, 6);

        // Mirror across 30° switches to Aligned
        var mirrored30 = (DimensionEntity)GeometryTransformEngine.Mirror(
            dimH, Point2D.Zero, Point2D.Zero + Vector2D.FromAngle(GeometryMath.DegreesToRadians(30.0), 1.0));
        Assert.Equal(DimensionMode.Aligned, mirrored30.Mode);
        Assert.Equal(4.0, mirrored30.MeasuredDistance, 6);

        // Mirror RectangleEntity across 45° stays RectangleEntity
        var rect = new RectangleEntity(new Point2D(1, 2), 3, 2);
        CadEntity mirroredRect = GeometryTransformEngine.Mirror(rect, Point2D.Zero, new Point2D(1, 1));
        Assert.IsType<RectangleEntity>(mirroredRect);

        // 2. TrimEngine preserves GroupId on trimmed CircleEntity
        var doc = CadDocument.CreateDefault();
        Guid groupId = Guid.NewGuid();
        var circle = new CircleEntity(Point2D.Zero, 2.0) { GroupId = groupId };
        doc.AddEntity(circle);
        doc.AddEntity(new LineEntity(new Point2D(-3, 0), new Point2D(3, 0)));
        Assert.True(TrimEngine.TryTrim(doc, new Point2D(0, 2), 0.2, out TrimResult? trimResult));
        ArcEntity remainingArc = Assert.IsType<ArcEntity>(Assert.Single(trimResult!.ReplacementEntities));
        Assert.Equal(groupId, remainingArc.GroupId);

        // 3. TrimEngine handles full-360° ArcEntity without artificial StartAngle seam
        var doc2 = CadDocument.CreateDefault();
        var fullArc = new ArcEntity(Point2D.Zero, 2.0, 0.0, GeometryMath.TwoPi);
        doc2.AddEntity(fullArc);
        doc2.AddEntity(new LineEntity(new Point2D(-3, 0), new Point2D(3, 0)));
        Assert.True(TrimEngine.TryTrim(doc2, new Point2D(0, 2), 0.2, out TrimResult? arcTrim));
        Assert.Single(arcTrim!.ReplacementEntities);
        Assert.Equal(Math.PI, Assert.IsType<ArcEntity>(arcTrim.ReplacementEntities[0]).SweepAngle, 4);

        // 4. OffsetEngine closed acute triangle: outward near acute tip stays outward, collapsed inward returns false
        var tri = new PolylineEntity([new Point2D(0, 0), new Point2D(10, 0), new Point2D(2, 2)], isClosed: true);
        Assert.True(OffsetEngine.TryOffset(tri, 0.2, new Point2D(11.0, 0.1), out CadEntity? outTri));
        Assert.True(Assert.IsType<PolylineEntity>(outTri).Area > tri.Area);
        Assert.False(OffsetEngine.TryOffset(tri, 5.0, new Point2D(3.0, 0.5), out _));

        // 5. SelectionEngine Crossing strictly inside text box & ExpandGroup on locked group
        var bigText = new TextEntity(new Point2D(0, 0), "GRAND SALON", textHeight: 2.0) { MeasuredWidthWorld = 10.0 };
        var selDoc = CadDocument.CreateDefault();
        selDoc.AddEntity(bigText);
        var insideBox = new BoundingBox2D(2.0, 0.2, 4.0, 0.8);
        Assert.Contains(bigText, SelectionEngine.SelectByBox(selDoc, insideBox, SelectionMode.Crossing));

        var lockedLayer = new CadLayer("Locked", CadColor.White, 0.25, LineType.Continuous, isVisible: true, isLocked: true);
        selDoc.AddLayer(lockedLayer);
        Guid lockedGroup = Guid.NewGuid();
        var l1 = new LineEntity(Point2D.Zero, new Point2D(1, 0)) { LayerName = "Locked", GroupId = lockedGroup };
        selDoc.AddEntity(l1);
        Assert.Empty(SelectionEngine.ExpandGroup(selDoc, l1));

        // 6. SnapEngine skips adjacent Polyline vertex intersection when only Intersection is enabled
        var polyDoc = CadDocument.CreateDefault();
        polyDoc.AddEntity(new PolylineEntity([new Point2D(0, 0), new Point2D(4, 0), new Point2D(4, 3)], isClosed: false));
        Assert.Null(SnapEngine.FindBestObjectSnap(polyDoc, new Point2D(4, 0), 0.5, SnapType.Intersection));

        // Ortho + Grid keeps exact anchor when rawWorldPoint == basePoint
        var snapOptions = new SnapOptions { IsObjectSnapEnabled = false, IsOrthoEnabled = true, IsGridSnapEnabled = true, GridSpacing = 1.0 };
        SnapResolution res = SnapEngine.ResolvePoint(polyDoc, new Point2D(1.37, 2.42), 0.2, snapOptions, new Point2D(1.37, 2.42));
        Assert.Equal(1.37, res.Point.X, 6);
        Assert.Equal(2.42, res.Point.Y, 6);
    }

    [Fact]
    public void Commands_Reliability_UpdateLayerUndo_CompositeRollback_AddPreExisting_AndMaxDepth()
    {
        var doc = CadDocument.CreateDefault();
        CadLayer walls = doc.GetLayer("Walls")!;
        doc.ActiveLayerName = "Walls";

        // UpdateLayerCommand.Undo without rename must NOT overwrite ActiveLayerName
        var updatedWalls = walls.Clone();
        updatedWalls.Color = CadColor.Green;
        var updateCmd = new UpdateLayerCommand(doc, walls, updatedWalls);
        updateCmd.Execute();
        doc.ActiveLayerName = "0";
        updateCmd.Undo();
        Assert.Equal("0", doc.ActiveLayerName);

        // CompositeCommandAction: Add then Remove (deferred capture) + rollback on throw
        var tempLine = new LineEntity(Point2D.Zero, new Point2D(2, 0));
        var composite = new CompositeCommandAction(
            [
                new AddEntitiesCommand(doc, [tempLine]),
                new RemoveEntitiesCommand(doc, [tempLine])
            ],
            "Add and remove");
        composite.Execute();
        Assert.Empty(doc.Entities);
        composite.Undo();
        Assert.Empty(doc.Entities);

        var preLine = new LineEntity(Point2D.Zero, new Point2D(1, 0));
        var failingComposite = new CompositeCommandAction(
            [
                new AddEntitiesCommand(doc, [preLine]),
                new ThrowingCommand()
            ],
            "Fail");
        Assert.Throws<InvalidOperationException>(() => failingComposite.Execute());
        Assert.Empty(doc.Entities);

        // AddEntitiesCommand.Undo does not delete a pre-existing entity
        doc.AddEntity(preLine);
        var duplicateAdd = new AddEntitiesCommand(doc, [preLine]);
        duplicateAdd.Execute();
        duplicateAdd.Undo();
        Assert.Contains(doc.Entities, e => e.Id == preLine.Id);

        // CommandHistoryManager.MaxHistoryDepth evicts oldest commands
        var history = new CommandHistoryManager { MaxHistoryDepth = 3 };
        for (int i = 0; i < 5; i++)
        {
            history.Execute(new AddEntitiesCommand(doc, [new LineEntity(new Point2D(i, 0), new Point2D(i, 1))]));
        }
        Assert.Equal(3, history.UndoCount);
    }

    [Fact]
    public void BiDi_PdfLargeSitePlan_AndInPlaceLayerSync()
    {
        // Arabic-Indic decimal stays intact instead of reversing around ٫
        IReadOnlyList<VisualTextRun> decimalRuns = TextShapingService.SplitVisualRuns("٤٫٥٠");
        Assert.Equal("٤٫٥٠", Assert.Single(decimalRuns).Text);

        // Mixed Arabic with parenthesized digits reverses/mirrors neutral separators properly
        IReadOnlyList<VisualTextRun> parenRuns = TextShapingService.SplitVisualRuns("غرفة (12)");
        Assert.Equal("(", parenRuns[0].Text);
        Assert.Equal("12", parenRuns[1].Text);
        Assert.Equal(") ", parenRuns[2].Text);
        Assert.Equal("غرفة", parenRuns[3].Text);

        // PDF FitToPage for a 500 × 500 m site plan drops below interactive MinZoom (2.0)
        var siteExtents = new BoundingBox2D(0, 0, 500, 500);
        PdfSheetLayout layout = CadExportService.ComputePdfLayout(
            siteExtents,
            new PdfExportOptions(PdfPaperSize.A4, PdfOrientation.Landscape, PdfScaleMode.FitToPage));
        Assert.True(layout.PointsPerMeter < ViewportCamera.MinZoom);
        Assert.False(CadExportService.EvaluatePdfFit(siteExtents, layout).OverflowsFrame);

        // MainViewModel syncs LayerItemViewModel instances in place on entity commands
        var vm = new MainViewModel();
        LayerItemViewModel wallsVmBefore = vm.Layers.Single(l => l.Name == "Walls");
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [new LineEntity(Point2D.Zero, new Point2D(2, 0))]));
        LayerItemViewModel wallsVmAfter = vm.Layers.Single(l => l.Name == "Walls");
        Assert.Same(wallsVmBefore, wallsVmAfter);
    }

    private sealed class ThrowingCommand : ICommandAction
    {
        public string Description => "Boom";
        public void Execute() => throw new InvalidOperationException("Simulated failure");
        public void Undo() { }
    }
}
