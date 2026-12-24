using SpearCAD.App.Export;
using SpearCAD.App.Tools;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Selection;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public class HatchAndGroupingTests
{
    [Fact]
    public void HatchEntity_JsonRoundTrip_PreservesPolygonCirclePatternsAndGroupId()
    {
        Guid groupId = Guid.NewGuid();
        var polyHatch = new HatchEntity(
            [new Point2D(0, 0), new Point2D(0.30, 0), new Point2D(0.30, 0.30), new Point2D(0, 0.30)],
            HatchPattern.Diagonal45,
            patternSpacing: 0.12,
            patternAngleDegrees: 15.0)
        {
            LayerName = "Walls",
            GroupId = groupId
        };

        var circleHatch = new HatchEntity(
            new Point2D(3.0, 4.0),
            circleRadius: 0.50,
            HatchPattern.CrossGrid,
            patternSpacing: 0.20,
            patternAngleDegrees: 30.0)
        {
            LayerName = "0",
            GroupId = groupId
        };

        var solidHatch = new HatchEntity(
            [new Point2D(1, 1), new Point2D(2, 1), new Point2D(2, 2), new Point2D(1, 2)],
            HatchPattern.Solid)
        {
            LayerName = "Walls"
        };

        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(polyHatch);
        doc.AddEntity(circleHatch);
        doc.AddEntity(solidHatch);

        string json = SpearCadSerializer.Serialize(doc);
        Assert.Contains("\"$type\": \"hatch\"", json);

        CadDocument loaded = SpearCadSerializer.Deserialize(json);
        Assert.Equal(3, loaded.Entities.Count);

        var loadedPoly = Assert.IsType<HatchEntity>(loaded.Entities[0]);
        Assert.False(loadedPoly.IsCircular);
        Assert.Equal(HatchPattern.Diagonal45, loadedPoly.Pattern);
        Assert.Equal(0.12, loadedPoly.PatternSpacing, precision: 6);
        Assert.Equal(15.0, loadedPoly.PatternAngleDegrees, precision: 6);
        Assert.Equal(groupId, loadedPoly.GroupId);
        Assert.Equal(4, loadedPoly.BoundaryVertices.Count);
        Assert.Equal(0.09, loadedPoly.Area, precision: 6);

        var loadedCircle = Assert.IsType<HatchEntity>(loaded.Entities[1]);
        Assert.True(loadedCircle.IsCircular);
        Assert.Equal(HatchPattern.CrossGrid, loadedCircle.Pattern);
        Assert.Equal(0.20, loadedCircle.PatternSpacing, precision: 6);
        Assert.Equal(30.0, loadedCircle.PatternAngleDegrees, precision: 6);
        Assert.Equal(groupId, loadedCircle.GroupId);
        Assert.Equal(new Point2D(3.0, 4.0), loadedCircle.CircleCenter);
        Assert.Equal(0.50, loadedCircle.CircleRadius, precision: 6);

        var loadedSolid = Assert.IsType<HatchEntity>(loaded.Entities[2]);
        Assert.Equal(HatchPattern.Solid, loadedSolid.Pattern);
        Assert.Null(loadedSolid.GroupId);
    }

    [Fact]
    public void HatchEntity_HitTest_And_SelectionEngine_WorkForConcavePolygonAndCircle()
    {
        // Concave L-shape: 4x4 square minus top-right 2x2 quadrant
        var lShape = new HatchEntity(
            [
                new Point2D(0, 0),
                new Point2D(4, 0),
                new Point2D(4, 2),
                new Point2D(2, 2),
                new Point2D(2, 4),
                new Point2D(0, 4)
            ],
            HatchPattern.Diagonal45);

        Assert.True(lShape.HitTest(new Point2D(1, 1), 0.05));      // Inside bottom-left
        Assert.True(lShape.HitTest(new Point2D(1, 3), 0.05));      // Inside top arm
        Assert.True(lShape.HitTest(new Point2D(3, 1), 0.05));      // Inside right arm
        Assert.False(lShape.HitTest(new Point2D(3, 3), 0.05));     // Inside concave notch
        Assert.True(lShape.HitTest(new Point2D(2.03, 3.0), 0.05)); // Within edge tolerance
        Assert.False(lShape.HitTest(new Point2D(5, 5), 0.05));     // Outside

        var circleHatch = new HatchEntity(new Point2D(10, 10), 1.5, HatchPattern.Solid);
        Assert.True(circleHatch.HitTest(new Point2D(10, 10), 0.05));
        Assert.True(circleHatch.HitTest(new Point2D(11.52, 10), 0.05));
        Assert.False(circleHatch.HitTest(new Point2D(12.0, 10), 0.05));

        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(lShape);
        doc.AddEntity(circleHatch);

        // Crossing box wholly inside the concave notch must NOT select the L-shape
        var notchBox = new BoundingBox2D(2.5, 2.5, 3.5, 3.5);
        Assert.Empty(SelectionEngine.SelectByBox(doc, notchBox, SelectionMode.Crossing));

        // Crossing box wholly inside the L-shape interior MUST select it
        var interiorBox = new BoundingBox2D(0.5, 0.5, 1.5, 1.5);
        Assert.Single(SelectionEngine.SelectByBox(doc, interiorBox, SelectionMode.Crossing));

        // Crossing box inside the circular hatch MUST select it
        var insideCircleBox = new BoundingBox2D(9.8, 9.8, 10.2, 10.2);
        Assert.Same(circleHatch, Assert.Single(SelectionEngine.SelectByBox(doc, insideCircleBox, SelectionMode.Crossing)));
    }

    [Fact]
    public void AreaAndCentroid_AreAccurateForRectangleCirclePolylineAndHatch()
    {
        var rect = new RectangleEntity(new Point2D(1, 2), 4, 3);
        Assert.Equal(12.0, rect.Area, precision: 6);
        Assert.True(rect.Centroid.ApproximatelyEquals(new Point2D(3, 3.5)));

        var circle = new CircleEntity(new Point2D(5, -2), 2.0);
        Assert.Equal(Math.PI * 4.0, circle.Area, precision: 6);
        Assert.True(circle.Centroid.ApproximatelyEquals(new Point2D(5, -2)));

        // L-shape area = 4*2 + 2*2 = 12; centroid = ((2,1)*8 + (1,3)*4)/12 = (20/12, 20/12) = (5/3, 5/3)
        Point2D[] lVerts =
        [
            new Point2D(0, 0),
            new Point2D(4, 0),
            new Point2D(4, 2),
            new Point2D(2, 2),
            new Point2D(2, 4),
            new Point2D(0, 4)
        ];
        var closedPoly = new PolylineEntity(lVerts, isClosed: true);
        Assert.Equal(12.0, closedPoly.Area, precision: 6);
        Assert.NotNull(closedPoly.Centroid);
        Assert.True(closedPoly.Centroid!.Value.ApproximatelyEquals(new Point2D(5.0 / 3.0, 5.0 / 3.0), 1e-6));

        var openPoly = new PolylineEntity(lVerts, isClosed: false);
        Assert.Equal(0.0, openPoly.Area, precision: 6);
        Assert.Null(openPoly.Centroid);

        var polyHatch = HatchEntity.FromClosedPolyline(closedPoly, HatchPattern.CrossGrid);
        Assert.Equal(12.0, polyHatch.Area, precision: 6);
        Assert.True(polyHatch.Centroid.ApproximatelyEquals(new Point2D(5.0 / 3.0, 5.0 / 3.0), 1e-6));

        var circleHatch = HatchEntity.FromCircle(circle, HatchPattern.Solid);
        Assert.Equal(Math.PI * 4.0, circleHatch.Area, precision: 6);
        Assert.True(circleHatch.Centroid.ApproximatelyEquals(new Point2D(5, -2)));
    }

    [Fact]
    public void HatchEntity_Transforms_TranslateRotateAndMirrorCorrectly()
    {
        var rect = new RectangleEntity(new Point2D(0, 0), 2, 1);
        var hatch = HatchEntity.FromRectangle(rect, HatchPattern.Diagonal45, 0.15, patternAngleDegrees: 10.0);

        var translated = Assert.IsType<HatchEntity>(GeometryTransformEngine.Translate(hatch, new Vector2D(3, 4)));
        Assert.True(translated.Centroid.ApproximatelyEquals(new Point2D(4.0, 4.5)));
        Assert.Equal(10.0, translated.PatternAngleDegrees, precision: 6);

        var rotated = Assert.IsType<HatchEntity>(GeometryTransformEngine.Rotate(hatch, Point2D.Zero, Math.PI * 0.5));
        Assert.True(rotated.Centroid.ApproximatelyEquals(new Point2D(-0.5, 1.0)));
        Assert.Equal(100.0, rotated.PatternAngleDegrees, precision: 6);

        // Mirror Diagonal45 (effective angle 45 + 10 = 55°) across vertical Y-axis (alpha = 90°):
        // reflected line angle = 2*90 - 55 = 125° => PatternAngleDegrees = 125 - 45 = 80°
        var mirrored = Assert.IsType<HatchEntity>(GeometryTransformEngine.Mirror(hatch, Point2D.Zero, new Point2D(0, 5)));
        Assert.True(mirrored.Centroid.ApproximatelyEquals(new Point2D(-1.0, 0.5)));
        Assert.Equal(80.0, mirrored.PatternAngleDegrees, precision: 6);

        var gridHatch = new HatchEntity(new Point2D(2, 1), 0.5, HatchPattern.CrossGrid, 0.15, patternAngleDegrees: 15.0);
        var mirroredGrid = Assert.IsType<HatchEntity>(GeometryTransformEngine.Mirror(gridHatch, Point2D.Zero, new Point2D(0, 5)));
        Assert.True(mirroredGrid.CircleCenter!.Value.ApproximatelyEquals(new Point2D(-2, 1)));
        Assert.Equal(165.0, mirroredGrid.PatternAngleDegrees, precision: 6);
    }

    [Fact]
    public void Grouping_CommandUndoRedo_SelectionExpansion_AndCopyRemapping()
    {
        var vm = new MainViewModel();
        var colRect = new RectangleEntity(new Point2D(0, 0), 0.30, 0.30) { LayerName = "Walls" };
        var colHatch = HatchEntity.FromRectangle(colRect, HatchPattern.Solid);
        colHatch.LayerName = "Walls";

        var lockedLayer = new CadLayer("LockedRef", CadColor.Amber, 0.20, isLocked: true);
        vm.Document.AddLayer(lockedLayer);
        var lockedNote = new TextEntity(new Point2D(0.1, 0.1), "P1") { LayerName = "LockedRef" };

        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [colRect, colHatch, lockedNote]));
        vm.UpdateSelection([colRect, colHatch]);

        Assert.True(vm.CanGroupSelected);
        Assert.False(vm.CanUngroupSelected);

        vm.GroupSelectedCommand.Execute(null);
        Assert.NotNull(colRect.GroupId);
        Assert.Equal(colRect.GroupId, colHatch.GroupId);
        Guid originalGroupId = colRect.GroupId!.Value;
        Assert.False(vm.CanGroupSelected);
        Assert.True(vm.CanUngroupSelected);

        // Assign locked member to same group to verify ExpandGroup skips locked entities
        lockedNote.GroupId = originalGroupId;
        IReadOnlyList<CadEntity> expanded = SelectionEngine.ExpandGroup(vm.Document, colRect);
        Assert.Equal(2, expanded.Count);
        Assert.Contains(colRect, expanded);
        Assert.Contains(colHatch, expanded);
        Assert.DoesNotContain(lockedNote, expanded);

        // Copy group: copies must share a FRESH independent GroupId
        ICommandAction copyCmd = GeometryTransformEngine.CreateTransformCommand(
            vm.Document,
            [colRect, colHatch],
            e => GeometryTransformEngine.Translate(e, new Vector2D(3.0, 0.0)),
            keepOriginals: true,
            "Copy Group");
        vm.ExecuteCommand(copyCmd);

        CadEntity copiedRect = vm.Document.Entities[3];
        CadEntity copiedHatch = vm.Document.Entities[4];
        Assert.NotNull(copiedRect.GroupId);
        Assert.Equal(copiedRect.GroupId, copiedHatch.GroupId);
        Assert.NotEqual(originalGroupId, copiedRect.GroupId);

        // In-place off-axis Rotate preserves original GroupId even when Rectangle promotes to Polyline
        ICommandAction rotateCmd = GeometryTransformEngine.CreateTransformCommand(
            vm.Document,
            [colRect, colHatch],
            e => GeometryTransformEngine.Rotate(e, Point2D.Zero, GeometryMath.DegreesToRadians(30.0)),
            keepOriginals: false,
            "Rotate Group");
        vm.ExecuteCommand(rotateCmd);

        CadEntity promotedPoly = vm.Document.Entities.Single(e => e is PolylineEntity);
        Assert.Equal(originalGroupId, promotedPoly.GroupId);
        Assert.Equal(originalGroupId, colHatch.GroupId);

        // Undo rotate -> Undo copy -> Undo group restores ungrouped state cleanly
        vm.UndoCommand.Execute(null); // undo rotate
        vm.UndoCommand.Execute(null); // undo copy
        vm.UndoCommand.Execute(null); // undo group
        Assert.Null(colRect.GroupId);
        Assert.Null(colHatch.GroupId);

        vm.RedoCommand.Execute(null); // redo group
        Assert.Equal(originalGroupId, colRect.GroupId);
        Assert.Equal(originalGroupId, colHatch.GroupId);

        // Ungroup & Undo
        vm.UpdateSelection([colRect, colHatch]);
        vm.UngroupSelectedCommand.Execute(null);
        Assert.Null(colRect.GroupId);
        Assert.Null(colHatch.GroupId);
        vm.UndoCommand.Execute(null);
        Assert.Equal(originalGroupId, colRect.GroupId);
    }

    [Fact]
    public void HatchTool_FindTargetBoundary_PicksSmallestNestedBoundary()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var room = new RectangleEntity(new Point2D(0, 0), 6.0, 8.0) { LayerName = "Walls" };
        var column = new RectangleEntity(new Point2D(2.0, 2.0), 0.30, 0.30) { LayerName = "Walls" };
        doc.AddEntity(room);
        doc.AddEntity(column);

        CadEntity? hitColumn = HatchTool.FindTargetBoundary(doc, new Point2D(2.15, 2.15), 0.05);
        Assert.Same(column, hitColumn);

        CadEntity? hitRoom = HatchTool.FindTargetBoundary(doc, new Point2D(5.0, 7.0), 0.05);
        Assert.Same(room, hitRoom);
    }

    [Fact]
    public void Inspector_LocalizesAreaAndCentroid_AcrossEnFrAr()
    {
        var vm = new MainViewModel();
        var rect = new RectangleEntity(new Point2D(0, 0), 4, 3);
        var hatch = HatchEntity.FromRectangle(rect, HatchPattern.Diagonal45, 0.20);

        vm.UpdateSelection([rect]);
        Assert.Contains("Area: 12.00 m²", vm.SelectedEntityDimensionsText);
        Assert.Contains("Centroid: (2.00, 1.50)", vm.SelectedEntityDimensionsText);

        vm.SetLanguageCommand.Execute("fr");
        Assert.Contains("Surface: 12.00 m²", vm.SelectedEntityDimensionsText);
        Assert.Contains("Centre de gravité: (2.00, 1.50)", vm.SelectedEntityDimensionsText);

        vm.UpdateSelection([hatch]);
        Assert.Contains("Motif: 45° (0.20 m)", vm.SelectedEntityDimensionsText);
        Assert.Contains("Surface: 12.00 m²", vm.SelectedEntityDimensionsText);

        vm.SetLanguageCommand.Execute("ar");
        Assert.Contains("النمط: 45° (0.20 m)", vm.SelectedEntityDimensionsText);
        Assert.Contains("المساحة: 12.00 m²", vm.SelectedEntityDimensionsText);
        Assert.Contains("مركز الثقل: (2.00, 1.50)", vm.SelectedEntityDimensionsText);
    }

    [Fact]
    public void CadExportService_ExportsPngAndSvg_WithAllHatchPatterns()
    {
        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(new HatchEntity(
            [new Point2D(0, 0), new Point2D(1, 0), new Point2D(1, 1), new Point2D(0, 1)],
            HatchPattern.Solid)
        { LayerName = "Walls" });
        doc.AddEntity(new HatchEntity(
            [new Point2D(2, 0), new Point2D(4, 0), new Point2D(4, 2), new Point2D(2, 2)],
            HatchPattern.Diagonal45,
            0.15)
        { LayerName = "Doors_Windows" });
        doc.AddEntity(new HatchEntity(new Point2D(6, 1), 1.0, HatchPattern.CrossGrid, 0.20)
        { LayerName = "Dimensions" });

        string pngPath = Path.Combine(Path.GetTempPath(), $"spearcad_hatch_{Guid.NewGuid():N}.png");
        string svgPath = Path.Combine(Path.GetTempPath(), $"spearcad_hatch_{Guid.NewGuid():N}.svg");

        try
        {
            CadExportService.ExportToPng(doc, pngPath, new ExportOptions(WhiteBackground: true, IncludeGrid: false, ImageWidthPx: 800));
            CadExportService.ExportToSvg(doc, svgPath, new ExportOptions(WhiteBackground: true, IncludeGrid: false));

            Assert.True(File.Exists(pngPath));
            Assert.True(new FileInfo(pngPath).Length > 1000);

            Assert.True(File.Exists(svgPath));
            string svg = File.ReadAllText(svgPath);
            Assert.Contains("<svg", svg);
            Assert.Contains("<clipPath", svg);
        }
        finally
        {
            if (File.Exists(pngPath)) File.Delete(pngPath);
            if (File.Exists(svgPath)) File.Delete(svgPath);
        }
    }
}
