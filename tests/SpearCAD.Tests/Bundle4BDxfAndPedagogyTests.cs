using SpearCAD.App.Commands;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Analysis;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Samples;
using SpearCAD.Core.Serialization;
using System.Text;
using Xunit;

namespace SpearCAD.Tests;

public sealed class Bundle4BDxfAndPedagogyTests
{
    [Fact]
    public void DxfSerializer_RoundTrip_AllEntityTypesLayersAndArabicText_PreservesGeometryAndMetadata()
    {
        var doc = CadDocument.CreateDefault();
        var customLayer = new CadLayer("Structure", CadColor.FromRgb(239, 68, 68), 0.35, LineType.Dashed, isVisible: false, isLocked: true, isAdaptiveColor: false);
        doc.Layers.Add(customLayer);

        doc.AddEntity(new LineEntity(new Point2D(0, 0), new Point2D(5, 2)) { LayerName = "Walls" });
        doc.AddEntity(new RectangleEntity(new Point2D(1, 1), 4, 3) { LayerName = "Walls" });
        doc.AddEntity(new PolylineEntity([new Point2D(0, 5), new Point2D(2, 6), new Point2D(4, 5)], isClosed: false) { LayerName = "0" });
        doc.AddEntity(new CircleEntity(new Point2D(8, 2), 1.25) { LayerName = "Doors_Windows" });

        // Positive CCW arc AND negative CW arc (door swing)
        var ccwArc = new ArcEntity(new Point2D(2, 2), 0.9, 0.0, Math.PI * 0.5) { LayerName = "Doors_Windows" };
        var cwArc = new ArcEntity(new Point2D(4, 2), 0.9, Math.PI * 0.5, -Math.PI * 0.5) { LayerName = "Doors_Windows" };
        doc.AddEntity(ccwArc);
        doc.AddEntity(cwArc);

        doc.AddEntity(new TextEntity(new Point2D(3, 2.5), "غرفة النوم", 0.30, GeometryMath.DegreesToRadians(15.0), TextAlignment.Center) { LayerName = "Text" });
        doc.AddEntity(new TextEntity(new Point2D(6, 2.5), "المطبخ", 0.25, 0.0, TextAlignment.Right) { LayerName = "Text" });
        doc.AddEntity(new DimensionEntity(new Point2D(0, 0), new Point2D(5, 0), new Point2D(2.5, -1.0), DimensionMode.Horizontal) { LayerName = "Dimensions" });
        doc.AddEntity(new DimensionEntity(new Point2D(0, 0), new Point2D(0, 3), new Point2D(-1.0, 1.5), DimensionMode.Vertical) { LayerName = "Dimensions" });

        doc.AddEntity(HatchEntity.FromRectangle(new RectangleEntity(new Point2D(10, 0), 2, 2), HatchPattern.ReinforcedConcrete, 0.15, 30.0));
        doc.AddEntity(new HatchEntity(new Point2D(14, 1), 0.8, HatchPattern.Brick, 0.12, 0.0));

        string dxf = DxfSerializer.ExportToDxf(doc);
        Assert.Contains("$INSUNITS", dxf);
        Assert.Contains("AC1015", dxf);
        Assert.Contains("غرفة النوم", dxf);

        DxfImportResult result = DxfSerializer.ImportFromDxf(dxf);
        Assert.Equal(0, result.SkippedEntityCount);
        Assert.Equal(doc.Entities.Count, result.ImportedEntityCount);

        CadLayer? importedCustom = result.Document.GetLayer("Structure");
        Assert.NotNull(importedCustom);
        Assert.False(importedCustom!.IsVisible);
        Assert.True(importedCustom.IsLocked);
        Assert.Equal(LineType.Dashed, importedCustom.LineType);
        Assert.Equal(239, importedCustom.Color.R);

        // Verify CW arc preserves exact same endpoints & midpoint as DXF CCW representation.
        var importedArcs = result.Document.Entities.OfType<ArcEntity>().ToList();
        Assert.Equal(2, importedArcs.Count);
        Assert.True(importedArcs[0].StartPoint.ApproximatelyEquals(ccwArc.StartPoint, 1e-4));
        Assert.True(importedArcs[0].MidPoint.ApproximatelyEquals(ccwArc.MidPoint, 1e-4));
        Assert.True(importedArcs[0].EndPoint.ApproximatelyEquals(ccwArc.EndPoint, 1e-4));
        Assert.True(importedArcs[1].MidPoint.ApproximatelyEquals(cwArc.MidPoint, 1e-4));
        Assert.True(importedArcs[1].StartPoint.ApproximatelyEquals(cwArc.EndPoint, 1e-4));
        Assert.True(importedArcs[1].EndPoint.ApproximatelyEquals(cwArc.StartPoint, 1e-4));

        // Verify Arabic text, alignments, and hatches round-tripped cleanly.
        var texts = result.Document.Entities.OfType<TextEntity>().ToList();
        Assert.Contains(texts, t => t.Content == "غرفة النوم" && t.Alignment == TextAlignment.Center);
        Assert.Contains(texts, t => t.Content == "المطبخ" && t.Alignment == TextAlignment.Right);

        var hatches = result.Document.Entities.OfType<HatchEntity>().ToList();
        Assert.Equal(2, hatches.Count);
        Assert.Contains(hatches, h => !h.IsCircular && h.Pattern == HatchPattern.ReinforcedConcrete && Math.Abs(h.Area - 4.0) < 1e-4);
        Assert.Contains(hatches, h => h.IsCircular && h.Pattern == HatchPattern.Brick && Math.Abs(h.CircleRadius - 0.8) < 1e-4);
    }

    [Fact]
    public void DxfSerializer_RoundTrip_Sample1ASLogement_ImportsAllSupportedEntities()
    {
        CadDocument sample = SamplePlanGenerator.Create1ASLogementPlan();
        string dxf = DxfSerializer.ExportToDxf(sample);
        DxfImportResult imported = DxfSerializer.ImportFromDxf(dxf);

        Assert.Equal(0, imported.SkippedEntityCount);
        Assert.Equal(sample.Entities.Count, imported.ImportedEntityCount);
        Assert.Equal(sample.Entities.OfType<DimensionEntity>().Count(), imported.Document.Entities.OfType<DimensionEntity>().Count());
        Assert.Equal(sample.Entities.OfType<TextEntity>().Count(), imported.Document.Entities.OfType<TextEntity>().Count());
    }

    [Fact]
    public void DxfSerializer_Import_R12PolylineVertexAndMTextAndUnknownEntities_ParsesCleanlyAndCountsSkipped()
    {
        const string sampleR12 =
            "0\r\nSECTION\r\n2\r\nENTITIES\r\n" +
            "0\r\nPOLYLINE\r\n8\r\nWalls\r\n70\r\n1\r\n" +
            "0\r\nVERTEX\r\n8\r\nWalls\r\n10\r\n0\r\n20\r\n0\r\n" +
            "0\r\nVERTEX\r\n8\r\nWalls\r\n10\r\n4\r\n20\r\n0\r\n" +
            "0\r\nVERTEX\r\n8\r\nWalls\r\n10\r\n4\r\n20\r\n3\r\n" +
            "0\r\nSEQEND\r\n" +
            "0\r\nMTEXT\r\n8\r\nText\r\n10\r\n1\r\n20\r\n1\r\n40\r\n0.3\r\n1\r\n{\\fArial;Salon\\PMain}\r\n" +
            "0\r\nSPLINE\r\n8\r\n0\r\n10\r\n0\r\n20\r\n0\r\n" +
            "0\r\nENDSEC\r\n0\r\nEOF\r\n";

        DxfImportResult result = DxfSerializer.ImportFromDxf(sampleR12);
        Assert.Equal(2, result.ImportedEntityCount);
        Assert.Equal(1, result.SkippedEntityCount);

        var poly = Assert.Single(result.Document.Entities.OfType<PolylineEntity>());
        Assert.True(poly.IsClosed);
        Assert.Equal(3, poly.Vertices.Count);

        var text = Assert.Single(result.Document.Entities.OfType<TextEntity>());
        Assert.Equal("Salon Main", text.Content);
    }

    [Fact]
    public void DxfSerializer_SaveAndLoadFile_CreatesValidAsciiDxfFile()
    {
        var doc = CadDocument.CreateDefault();
        doc.AddEntity(new LineEntity(new Point2D(0, 0), new Point2D(3, 4)));

        string tempPath = Path.Combine(Path.GetTempPath(), $"spearcad_test_{Guid.NewGuid():N}.dxf");
        try
        {
            DxfSerializer.SaveToFile(doc, tempPath);
            Assert.True(File.Exists(tempPath));

            DxfImportResult loaded = DxfSerializer.LoadFromFile(tempPath);
            Assert.Equal(1, loaded.ImportedEntityCount);
            Assert.Equal(5.0, Assert.Single(loaded.Document.Entities.OfType<LineEntity>()).Length, 6);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void QuantityTakeoffEngine_ComputesExactLengthsClosedAreasAndHatchedAreasWithoutDoubleCounting()
    {
        var doc = CadDocument.CreateDefault();
        var rect = new RectangleEntity(new Point2D(0, 0), 4, 3) { LayerName = "Walls" }; // perimeter 14, area 12
        var line = new LineEntity(new Point2D(0, 0), new Point2D(5, 0)) { LayerName = "Walls" }; // length 5
        var circle = new CircleEntity(new Point2D(10, 0), 1.0) { LayerName = "Doors_Windows" }; // circ 2pi, area pi
        var arc = new ArcEntity(new Point2D(0, 0), 1.0, 0, Math.PI * 0.5) { LayerName = "Doors_Windows" }; // len pi/2
        var hatch = HatchEntity.FromRectangle(rect, HatchPattern.ReinforcedConcrete, 0.15);
        hatch.LayerName = "Walls"; // hatched area 12, MUST stay separate from closed area 12!
        var text = new TextEntity(new Point2D(1, 1), "Room", 0.25) { LayerName = "Text" };

        doc.AddEntity(rect);
        doc.AddEntity(line);
        doc.AddEntity(circle);
        doc.AddEntity(arc);
        doc.AddEntity(hatch);
        doc.AddEntity(text);

        QuantityTakeoffReport report = QuantityTakeoffEngine.Compute(doc);
        Assert.Equal(6, report.TotalEntities);

        LayerQuantityRow walls = report.Rows.Single(r => r.LayerName == "Walls");
        Assert.Equal(3, walls.EntityCount);
        Assert.Equal(19.0, walls.TotalLengthMeters, 6);
        Assert.Equal(12.0, walls.ClosedAreaSquareMeters, 6);
        Assert.Equal(12.0, walls.HatchedAreaSquareMeters, 6);

        LayerQuantityRow dw = report.Rows.Single(r => r.LayerName == "Doors_Windows");
        Assert.Equal(2.5 * Math.PI, dw.TotalLengthMeters, 6);
        Assert.Equal(Math.PI, dw.ClosedAreaSquareMeters, 6);
        Assert.Equal(0.0, dw.HatchedAreaSquareMeters, 6);

        Assert.Equal(19.0 + 2.5 * Math.PI, report.GrandTotalLengthMeters, 6);
        Assert.Equal(12.0 + Math.PI, report.GrandTotalClosedAreaSquareMeters, 6);
        Assert.Equal(12.0, report.GrandTotalHatchedAreaSquareMeters, 6);
    }

    [Fact]
    public void QuantityTakeoffEngine_SaveCsvToFile_WritesUtf8BomAndValidLocalizedRows()
    {
        var doc = CadDocument.CreateDefault();
        doc.AddEntity(new RectangleEntity(new Point2D(0, 0), 4, 2.5) { LayerName = "Walls" });
        QuantityTakeoffReport report = QuantityTakeoffEngine.Compute(doc);

        string tempPath = Path.Combine(Path.GetTempPath(), $"spearcad_metre_{Guid.NewGuid():N}.csv");
        try
        {
            var headers = new QuantityCsvHeaders("المنسوخ", "العناصر", "الطول (م)", "مساحة مغلقة (م²)", "مساحة مهشرة (م²)", "الإجمالي");
            QuantityTakeoffEngine.SaveCsvToFile(report, tempPath, headers);

            byte[] bytes = File.ReadAllBytes(tempPath);
            Assert.True(bytes.Length > 3);
            Assert.Equal(0xEF, bytes[0]);
            Assert.Equal(0xBB, bytes[1]);
            Assert.Equal(0xBF, bytes[2]);

            string text = Encoding.UTF8.GetString(bytes[3..]);
            Assert.Contains("المنسوخ", text);
            Assert.Contains("Walls,1,13.00,10.00,0.00", text);
            Assert.Contains("الإجمالي,1,13.00,10.00,0.00", text);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Theory]
    [InlineData("METRE", ParsedCommandKind.ShowMetre)]
    [InlineData("MÉTRÉ", ParsedCommandKind.ShowMetre)]
    [InlineData("QTY", ParsedCommandKind.ShowMetre)]
    [InlineData("متري", ParsedCommandKind.ShowMetre)]
    [InlineData("كشف", ParsedCommandKind.ShowMetre)]
    [InlineData("HELP", ParsedCommandKind.ShowHelp)]
    [InlineData("AIDE", ParsedCommandKind.ShowHelp)]
    [InlineData("?", ParsedCommandKind.ShowHelp)]
    [InlineData("مساعدة", ParsedCommandKind.ShowHelp)]
    [InlineData("اختصارات", ParsedCommandKind.ShowHelp)]
    public void CommandParser_Wave4BAliases_MetreAndHelp_ResolveInAllThreeLanguages(
        string input,
        ParsedCommandKind expectedKind)
    {
        Assert.True(CommandParser.TryParse(input, out ParsedCommand? parsed));
        Assert.NotNull(parsed);
        Assert.Equal(expectedKind, parsed!.Kind);
    }

    [Fact]
    public void MainViewModel_ImportDxfAndShowMetreAndShowHelp_WireCorrectly()
    {
        var vm = new MainViewModel();
        bool helpOpened = false;
        QuantityTakeoffReport? capturedReport = null;
        vm.ShowHelpDialog = () => helpOpened = true;
        vm.ShowMetreSummaryDialog = r => capturedReport = r;

        Assert.True(vm.ExecuteCommandText("HELP"));
        Assert.True(helpOpened);

        var src = CadDocument.CreateDefault();
        src.AddEntity(new RectangleEntity(new Point2D(0, 0), 3, 2) { LayerName = "Walls" });
        string tempDxf = Path.Combine(Path.GetTempPath(), $"spearcad_vm_{Guid.NewGuid():N}.dxf");
        try
        {
            DxfSerializer.SaveToFile(src, tempDxf);
            vm.PromptImportDxfFile = () => tempDxf;
            vm.ImportDxfCommand.Execute(null);

            Assert.Single(vm.Document.Entities);
            Assert.Null(vm.CurrentFilePath); // Prevent accidental JSON overwrite of .dxf
            Assert.False(vm.IsDirty);

            Assert.True(vm.ExecuteCommandText("METRE"));
            Assert.NotNull(capturedReport);
            Assert.Equal(6.0, capturedReport!.GrandTotalClosedAreaSquareMeters, 6);
        }
        finally
        {
            if (File.Exists(tempDxf)) File.Delete(tempDxf);
        }
    }
}
