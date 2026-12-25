using SpearCAD.App.Commands;
using SpearCAD.App.Export;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public sealed class Bundle4AModifyAndHatchTests
{
    [Fact]
    public void Fillet_RadiusZero_TrimsAndExtendsIntersectingLinesToSharpCorner_AndUndoes()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        var l1 = new LineEntity(new Point2D(0, 0), new Point2D(6, 0));
        var l2 = new LineEntity(new Point2D(4, -2), new Point2D(4, 5));
        doc.AddEntity(l1);
        doc.AddEntity(l2);

        bool ok = FilletChamferEngine.TryFillet(
            doc, l1, new Point2D(1, 0), l2, new Point2D(4, 4), 0.0, "0", out FilletChamferResult? result);

        Assert.True(ok);
        Assert.NotNull(result);
        history.Execute(result!.Command);

        Assert.Equal(2, doc.Entities.Count);
        Assert.Equal(new Point2D(4, 0), l1.End);
        Assert.Equal(new Point2D(4, 0), l2.Start);

        history.Undo();
        Assert.Equal(new Point2D(6, 0), l1.End);
        Assert.Equal(new Point2D(4, -2), l2.Start);

        // Extend two separated non-parallel lines to a sharp corner.
        var a = new LineEntity(new Point2D(0, 10), new Point2D(3, 10));
        var b = new LineEntity(new Point2D(5, 12), new Point2D(5, 15));
        doc.AddEntity(a);
        doc.AddEntity(b);

        Assert.True(FilletChamferEngine.TryFillet(
            doc, a, new Point2D(1, 10), b, new Point2D(5, 14), 0.0, "0", out FilletChamferResult? extRes));
        history.Execute(extRes!.Command);
        Assert.Equal(new Point2D(5, 10), a.End);
        Assert.Equal(new Point2D(5, 10), b.Start);
    }

    [Fact]
    public void Fillet_PositiveRadius_CreatesExactTangentArc_AndTrimsLines()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        var l1 = new LineEntity(new Point2D(0, 0), new Point2D(5, 0));
        var l2 = new LineEntity(new Point2D(5, 0), new Point2D(5, 5));
        doc.AddEntity(l1);
        doc.AddEntity(l2);

        Assert.True(FilletChamferEngine.TryFillet(
            doc, l1, new Point2D(1, 0), l2, new Point2D(5, 4), 1.0, "0", out FilletChamferResult? res));

        history.Execute(res!.Command);
        Assert.Equal(3, doc.Entities.Count);
        Assert.True(l1.End.ApproximatelyEquals(new Point2D(4, 0), 1e-6));
        Assert.True(l2.Start.ApproximatelyEquals(new Point2D(5, 1), 1e-6));

        var arc = Assert.Single(doc.Entities.OfType<ArcEntity>());
        Assert.Equal(4.0, arc.Center.X, 6);
        Assert.Equal(1.0, arc.Center.Y, 6);
        Assert.Equal(1.0, arc.Radius, 6);
        Assert.Equal(Math.PI * 0.5, Math.Abs(arc.SweepAngle), 6);
        Assert.Equal(Math.PI * 0.5, arc.ArcLength, 6);

        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
        Assert.Equal(new Point2D(5, 0), l1.End);
        Assert.Equal(new Point2D(5, 0), l2.Start);
    }

    [Fact]
    public void Fillet_ParallelOrTooLargeRadius_ReturnsFalse()
    {
        var doc = CadDocument.CreateDefault();
        var p1 = new LineEntity(new Point2D(0, 0), new Point2D(5, 0));
        var p2 = new LineEntity(new Point2D(0, 2), new Point2D(5, 2));
        var v = new LineEntity(new Point2D(5, 0), new Point2D(5, 1));
        doc.AddEntity(p1);
        doc.AddEntity(p2);
        doc.AddEntity(v);

        Assert.False(FilletChamferEngine.TryFillet(doc, p1, new Point2D(1, 0), p2, new Point2D(1, 2), 0.5, "0", out _));
        Assert.False(FilletChamferEngine.TryFillet(doc, p1, new Point2D(1, 0), v, new Point2D(5, 0.5), 2.0, "0", out _));
    }

    [Fact]
    public void Chamfer_SymmetricAndAsymmetric_CreatesBevelLine_AndUndoes()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        var l1 = new LineEntity(new Point2D(0, 0), new Point2D(6, 0));
        var l2 = new LineEntity(new Point2D(6, 0), new Point2D(6, 6));
        doc.AddEntity(l1);
        doc.AddEntity(l2);

        Assert.True(FilletChamferEngine.TryChamfer(
            doc, l1, new Point2D(1, 0), l2, new Point2D(6, 5), 1.0, 2.0, "0", out FilletChamferResult? res));

        history.Execute(res!.Command);
        Assert.Equal(3, doc.Entities.Count);
        Assert.Equal(new Point2D(5, 0), l1.End);
        Assert.Equal(new Point2D(6, 2), l2.Start);

        LineEntity bevel = doc.Entities.OfType<LineEntity>().Single(l => l.Id != l1.Id && l.Id != l2.Id);
        Assert.Equal(Math.Sqrt(5.0), bevel.Length, 6);

        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
        Assert.Equal(new Point2D(6, 0), l1.End);
        Assert.Equal(new Point2D(6, 0), l2.Start);
    }

    [Fact]
    public void Scale_AllEightEntityTypes_ScalesProportionallyAboutBasePoint()
    {
        var basePt = new Point2D(1, 1);
        const double factor = 2.0;

        var line = (LineEntity)GeometryTransformEngine.Scale(new LineEntity(new Point2D(1, 1), new Point2D(3, 1)), basePt, factor);
        Assert.Equal(new Point2D(5, 1), line.End);

        var rect = (RectangleEntity)GeometryTransformEngine.Scale(new RectangleEntity(new Point2D(2, 2), 3, 2), basePt, factor);
        Assert.Equal(new Point2D(3, 3), rect.Corner);
        Assert.Equal(6.0, rect.Width, 6);
        Assert.Equal(4.0, rect.Height, 6);

        var poly = (PolylineEntity)GeometryTransformEngine.Scale(new PolylineEntity([new Point2D(1, 1), new Point2D(2, 3)], false), basePt, factor);
        Assert.Equal(new Point2D(3, 5), poly.Vertices[1]);

        var circle = (CircleEntity)GeometryTransformEngine.Scale(new CircleEntity(new Point2D(3, 1), 1.5), basePt, factor);
        Assert.Equal(new Point2D(5, 1), circle.Center);
        Assert.Equal(3.0, circle.Radius, 6);

        var arc = (ArcEntity)GeometryTransformEngine.Scale(new ArcEntity(new Point2D(1, 2), 2.0, 0.2, 1.1), basePt, factor);
        Assert.Equal(new Point2D(1, 3), arc.Center);
        Assert.Equal(4.0, arc.Radius, 6);

        var dim = (DimensionEntity)GeometryTransformEngine.Scale(new DimensionEntity(new Point2D(1, 1), new Point2D(4, 1), new Point2D(2, 2)), basePt, factor);
        Assert.Equal(6.0, dim.MeasuredDistance, 6);
        Assert.Equal(0.44, dim.TextHeight, 6);

        var text = (TextEntity)GeometryTransformEngine.Scale(new TextEntity(new Point2D(2, 1), "Salon", 0.30), basePt, factor);
        Assert.Equal(new Point2D(3, 1), text.InsertionPoint);
        Assert.Equal(0.60, text.TextHeight, 6);

        var hatch = (HatchEntity)GeometryTransformEngine.Scale(new HatchEntity(new Point2D(2, 2), 1.0, HatchPattern.ReinforcedConcrete, 0.15), basePt, factor);
        Assert.Equal(new Point2D(3, 3), hatch.CircleCenter!.Value);
        Assert.Equal(2.0, hatch.CircleRadius, 6);
        Assert.Equal(0.30, hatch.PatternSpacing, 6);
    }

    [Fact]
    public void Stretch_RectangleSingleSide_PreservesRectangleEntity()
    {
        var doc = CadDocument.CreateDefault();
        var rect = new RectangleEntity(new Point2D(0, 0), 4, 3);
        doc.AddEntity(rect);

        var crossing = new BoundingBox2D(3.0, -1.0, 5.0, 4.0);
        ICommandAction? cmd = StretchEngine.CreateStretchCommand(doc, [rect], crossing, new Vector2D(2.0, 0.0));
        Assert.NotNull(cmd);
        cmd!.Execute();

        var stretched = Assert.Single(doc.Entities.OfType<RectangleEntity>());
        Assert.Equal(6.0, stretched.Width, 6);
        Assert.Equal(3.0, stretched.Height, 6);
    }

    [Fact]
    public void Stretch_RectangleSingleCorner_PromotesToClosedPolyline()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        var rect = new RectangleEntity(new Point2D(0, 0), 4, 3);
        doc.AddEntity(rect);

        var crossing = new BoundingBox2D(3.5, 2.5, 5.0, 4.0);
        ICommandAction? cmd = StretchEngine.CreateStretchCommand(doc, [rect], crossing, new Vector2D(1.0, 1.0));
        Assert.NotNull(cmd);
        history.Execute(cmd!);

        Assert.Empty(doc.Entities.OfType<RectangleEntity>());
        var poly = Assert.Single(doc.Entities.OfType<PolylineEntity>());
        Assert.True(poly.IsClosed);
        Assert.Contains(new Point2D(5, 4), poly.Vertices);

        history.Undo();
        Assert.Single(doc.Entities.OfType<RectangleEntity>());
    }

    [Fact]
    public void Stretch_LineAndPolylineAndDimension_MovesOnlyVerticesInsideCrossingWindow()
    {
        var doc = CadDocument.CreateDefault();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(4, 0));
        var poly = new PolylineEntity([new Point2D(0, 2), new Point2D(2, 2), new Point2D(4, 2)], false);
        var dim = new DimensionEntity(new Point2D(0, 0), new Point2D(4, 0), new Point2D(2, -1), DimensionMode.Horizontal);
        doc.AddEntity(line);
        doc.AddEntity(poly);
        doc.AddEntity(dim);

        var crossing = new BoundingBox2D(3.5, -0.5, 4.5, 2.5);
        ICommandAction? cmd = StretchEngine.CreateStretchCommand(doc, [line, poly, dim], crossing, new Vector2D(1.5, 0.0));
        Assert.NotNull(cmd);
        cmd!.Execute();

        Assert.Equal(new Point2D(0, 0), line.Start);
        Assert.Equal(new Point2D(5.5, 0), line.End);
        Assert.Equal(new Point2D(2, 2), poly.Vertices[1]);
        Assert.Equal(new Point2D(5.5, 2), poly.Vertices[2]);
        Assert.Equal(5.5, dim.MeasuredDistance, 6);
    }

    [Fact]
    public void Array_Rectangular_CreatesExactGridWithRemappedGroups_AndUndoes()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        Guid groupId = Guid.NewGuid();
        var c1 = new CircleEntity(new Point2D(0, 0), 0.2) { GroupId = groupId };
        var c2 = new LineEntity(new Point2D(-0.2, 0), new Point2D(0.2, 0)) { GroupId = groupId };
        doc.AddEntity(c1);
        doc.AddEntity(c2);

        ICommandAction cmd = ArrayEngine.CreateRectangularArrayCommand(doc, [c1, c2], rows: 2, columns: 3, rowSpacing: 2.0, colSpacing: 3.0);
        history.Execute(cmd);

        Assert.Equal(12, doc.Entities.Count);
        var circles = doc.Entities.OfType<CircleEntity>().ToList();
        Assert.Equal(6, circles.Count);
        Assert.Equal(6, circles.Select(c => c.GroupId).Distinct().Count());
        Assert.Contains(circles, c => c.Center.ApproximatelyEquals(new Point2D(6, 2)));

        history.Undo();
        Assert.Equal(2, doc.Entities.Count);
    }

    [Fact]
    public void Array_Polar_360AndPartialAngle_WithAndWithoutRotateItems()
    {
        var doc = CadDocument.CreateDefault();
        var line = new LineEntity(new Point2D(2, -0.5), new Point2D(2, 0.5));
        doc.AddEntity(line);

        ICommandAction cmd360 = ArrayEngine.CreatePolarArrayCommand(doc, [line], Point2D.Zero, count: 4, totalAngleDegrees: 360.0, rotateItems: true);
        cmd360.Execute();
        Assert.Equal(4, doc.Entities.Count);
        Assert.Contains(doc.Entities.OfType<LineEntity>(), l => l.Start.ApproximatelyEquals(new Point2D(0.5, 2.0), 1e-6));

        var doc2 = CadDocument.CreateDefault();
        var rect = new RectangleEntity(new Point2D(2, 0), 1, 0.5);
        doc2.AddEntity(rect);

        ICommandAction cmdPartial = ArrayEngine.CreatePolarArrayCommand(doc2, [rect], Point2D.Zero, count: 3, totalAngleDegrees: 180.0, rotateItems: false);
        cmdPartial.Execute();
        Assert.Equal(3, doc2.Entities.OfType<RectangleEntity>().Count());
        Assert.Contains(doc2.Entities.OfType<RectangleEntity>(), r => r.Centroid.ApproximatelyEquals(new Point2D(-2.5, -0.25), 1e-6));
    }

    [Fact]
    public void Explode_RectanglePolylineAndHatch_DecomposesToPrimitives_AndUndoes()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        var rect = new RectangleEntity(new Point2D(0, 0), 3, 2);
        var poly = new PolylineEntity([new Point2D(5, 0), new Point2D(7, 0), new Point2D(7, 2)], isClosed: false);
        var hatch = new HatchEntity(new Point2D(10, 0), 1.0, HatchPattern.Brick, 0.15);
        doc.AddEntity(rect);
        doc.AddEntity(poly);
        doc.AddEntity(hatch);

        Assert.True(ExplodeJoinEngine.TryExplode(doc, [rect, poly, hatch], out ICommandAction? cmd, out IReadOnlyList<CadEntity> created));
        history.Execute(cmd!);

        Assert.Equal(7, created.Count); // 4 rect lines + 2 poly lines + 1 circle
        Assert.Equal(6, doc.Entities.OfType<LineEntity>().Count());
        Assert.Single(doc.Entities.OfType<CircleEntity>());

        history.Undo();
        Assert.Single(doc.Entities.OfType<RectangleEntity>());
        Assert.Single(doc.Entities.OfType<PolylineEntity>());
        Assert.Single(doc.Entities.OfType<HatchEntity>());
    }

    [Fact]
    public void Join_ContiguousLinesAndClosedLoopAndCollinearLines_MergesCorrectly()
    {
        // Closed square loop
        var doc1 = CadDocument.CreateDefault();
        var s1 = new LineEntity(new Point2D(0, 0), new Point2D(4, 0));
        var s2 = new LineEntity(new Point2D(4, 0), new Point2D(4, 3));
        var s3 = new LineEntity(new Point2D(4, 3), new Point2D(0, 3));
        var s4 = new LineEntity(new Point2D(0, 3), new Point2D(0, 0));
        doc1.AddEntity(s1); doc1.AddEntity(s2); doc1.AddEntity(s3); doc1.AddEntity(s4);

        Assert.True(ExplodeJoinEngine.TryJoin(doc1, [s1, s2, s3, s4], 1e-3, out ICommandAction? cmd1, out _));
        cmd1!.Execute();
        var closedPoly = Assert.Single(doc1.Entities.OfType<PolylineEntity>());
        Assert.True(closedPoly.IsClosed);
        Assert.Equal(4, closedPoly.Vertices.Count);
        Assert.Equal(12.0, closedPoly.Area, 6);

        // Two collinear lines merge into a single LineEntity
        var doc2 = CadDocument.CreateDefault();
        var c1 = new LineEntity(new Point2D(0, 0), new Point2D(2, 0));
        var c2 = new LineEntity(new Point2D(2, 0), new Point2D(5, 0));
        doc2.AddEntity(c1); doc2.AddEntity(c2);

        Assert.True(ExplodeJoinEngine.TryJoin(doc2, [c1, c2], 1e-3, out ICommandAction? cmd2, out _));
        cmd2!.Execute();
        var mergedLine = Assert.Single(doc2.Entities.OfType<LineEntity>());
        Assert.Equal(5.0, mergedLine.Length, 6);
    }

    [Fact]
    public void HatchBoundaryFinder_FourIntersectingWallLines_FindsExactRoomPolygon()
    {
        var doc = CadDocument.CreateDefault();
        // Deliberately overshoot all 4 lines (like un-trimmed wall lines).
        doc.AddEntity(new LineEntity(new Point2D(-1, 0), new Point2D(6, 0)));
        doc.AddEntity(new LineEntity(new Point2D(-1, 3), new Point2D(6, 3)));
        doc.AddEntity(new LineEntity(new Point2D(0, -1), new Point2D(0, 5)));
        doc.AddEntity(new LineEntity(new Point2D(4, -1), new Point2D(4, 5)));

        bool found = HatchBoundaryFinder.TryFindEnclosingPolygon(doc, new Point2D(2.0, 1.5), out List<Point2D> poly);
        Assert.True(found);
        Assert.Equal(4, poly.Count);
        Assert.Equal(12.0, GeometryMath.ComputePolygonArea(poly), 4);
    }

    [Fact]
    public void HatchBoundaryFinder_SubdividedRectangle_PicksSmallerInteriorPocket()
    {
        var doc = CadDocument.CreateDefault();
        doc.AddEntity(new RectangleEntity(new Point2D(0, 0), 6, 4));
        doc.AddEntity(new LineEntity(new Point2D(2, 0), new Point2D(2, 4)));

        Assert.True(HatchBoundaryFinder.TryFindEnclosingPolygon(doc, new Point2D(1.0, 2.0), out List<Point2D> leftPoly));
        Assert.Equal(8.0, GeometryMath.ComputePolygonArea(leftPoly), 4);

        Assert.True(HatchBoundaryFinder.TryFindEnclosingPolygon(doc, new Point2D(4.0, 2.0), out List<Point2D> rightPoly));
        Assert.Equal(16.0, GeometryMath.ComputePolygonArea(rightPoly), 4);
    }

    [Fact]
    public void HatchBoundaryFinder_OpenAreaOutsideWalls_ReturnsFalse()
    {
        var doc = CadDocument.CreateDefault();
        doc.AddEntity(new RectangleEntity(new Point2D(0, 0), 4, 3));

        Assert.False(HatchBoundaryFinder.TryFindEnclosingPolygon(doc, new Point2D(10.0, 10.0), out _));
    }

    [Fact]
    public void NfP02001HatchPatterns_SerializeRoundTrip_AndExportToPdfAndPngWithoutErrors()
    {
        var doc = CadDocument.CreateDefault();
        HatchPattern[] patterns =
        [
            HatchPattern.ReinforcedConcrete,
            HatchPattern.PlainConcrete,
            HatchPattern.Brick,
            HatchPattern.Earth,
            HatchPattern.Insulation
        ];

        for (int i = 0; i < patterns.Length; i++)
        {
            var rect = new RectangleEntity(new Point2D(i * 3.0, 0), 2.5, 2.0);
            doc.AddEntity(rect);
            doc.AddEntity(HatchEntity.FromRectangle(rect, patterns[i], 0.15, 0.0));
        }

        string json = SpearCadSerializer.Serialize(doc);
        CadDocument roundTripped = SpearCadSerializer.Deserialize(json);
        Assert.Equal(5, roundTripped.Entities.OfType<HatchEntity>().Count());
        foreach (HatchPattern p in patterns)
        {
            Assert.Contains(roundTripped.Entities.OfType<HatchEntity>(), h => h.Pattern == p);
        }

        string tempDir = Path.Combine(Path.GetTempPath(), $"spearcad_b4a_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string pngPath = Path.Combine(tempDir, "nf_hatches.png");
            string pdfPath = Path.Combine(tempDir, "nf_hatches.pdf");
            CadExportService.ExportToPng(roundTripped, pngPath, new ExportOptions(WhiteBackground: true, IncludeGrid: false, ImageWidthPx: 1200));
            CadExportService.ExportToPdf(roundTripped, pdfPath, new PdfExportOptions(DrawingTitle: "NF P 02-001 Test"));
            Assert.True(new FileInfo(pngPath).Length > 1000);
            Assert.True(new FileInfo(pdfPath).Length > 1000);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("F", ParsedCommandKind.SelectTool, "Fillet")]
    [InlineData("RACCORD", ParsedCommandKind.SelectTool, "Fillet")]
    [InlineData("توصيل", ParsedCommandKind.SelectTool, "Fillet")]
    [InlineData("CHA", ParsedCommandKind.SelectTool, "Chamfer")]
    [InlineData("CHANFREIN", ParsedCommandKind.SelectTool, "Chamfer")]
    [InlineData("شطف", ParsedCommandKind.SelectTool, "Chamfer")]
    [InlineData("SC", ParsedCommandKind.SelectTool, "Scale")]
    [InlineData("ÉCHELLE", ParsedCommandKind.SelectTool, "Scale")]
    [InlineData("مقياس", ParsedCommandKind.SelectTool, "Scale")]
    [InlineData("ST", ParsedCommandKind.SelectTool, "Stretch")]
    [InlineData("Étirer", ParsedCommandKind.SelectTool, "Stretch")]
    [InlineData("مط", ParsedCommandKind.SelectTool, "Stretch")]
    [InlineData("AR", ParsedCommandKind.SelectTool, "Array")]
    [InlineData("RÉSEAU", ParsedCommandKind.SelectTool, "Array")]
    [InlineData("مصفوفة", ParsedCommandKind.SelectTool, "Array")]
    [InlineData("EXP", ParsedCommandKind.Explode, null)]
    [InlineData("DÉCOMPOSER", ParsedCommandKind.Explode, null)]
    [InlineData("تفكيك", ParsedCommandKind.Explode, null)]
    [InlineData("J", ParsedCommandKind.Join, null)]
    [InlineData("JOINDRE", ParsedCommandKind.Join, null)]
    [InlineData("دمج", ParsedCommandKind.Join, null)]
    public void CommandParser_Wave4AAliases_EnglishFrenchArabic_AllResolve(
        string input,
        ParsedCommandKind expectedKind,
        string? expectedToolId)
    {
        Assert.True(CommandParser.TryParse(input, out ParsedCommand? parsed));
        Assert.NotNull(parsed);
        Assert.Equal(expectedKind, parsed!.Kind);
        Assert.Equal(expectedToolId, parsed.ToolId);
    }
}
