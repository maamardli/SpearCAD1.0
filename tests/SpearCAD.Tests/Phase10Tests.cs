using SpearCAD.App.Export;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Samples;
using SpearCAD.Core.Serialization;
using System.Text;
using Xunit;

namespace SpearCAD.Tests;

public class Phase10Tests
{
    [Fact]
    public void Create1ASLogementPlan_ContainsExpectedLayersGridColumnsWallsDoorsWindowsAndDimensions()
    {
        CadDocument doc = SamplePlanGenerator.Create1ASLogementPlan();

        Assert.Equal("Murs", doc.ActiveLayerName);
        Assert.NotNull(doc.GetLayer("AXES"));
        Assert.Equal(LineType.Center, doc.GetLayer("AXES")!.LineType);
        Assert.NotNull(doc.GetLayer("Poteaux"));
        Assert.NotNull(doc.GetLayer("Murs"));
        Assert.NotNull(doc.GetLayer("Menuiserie"));
        Assert.NotNull(doc.GetLayer("Cotation"));
        Assert.NotNull(doc.GetLayer("Texte"));

        // Centered axis bubbles: 1, 2, 3, A, B, C
        List<TextEntity> axisLabels = doc.Entities
            .OfType<TextEntity>()
            .Where(t => t.LayerName == "AXES")
            .ToList();
        Assert.Equal(6, axisLabels.Count);
        Assert.All(axisLabels, t => Assert.Equal(TextAlignment.Center, t.Alignment));
        Assert.Equal(["1", "2", "3", "A", "B", "C"], axisLabels.Select(t => t.Content).ToArray());

        // 9 structural columns (0.30 × 0.30 m) with solid hatches, each grouped
        List<RectangleEntity> colRects = doc.Entities
            .OfType<RectangleEntity>()
            .Where(r => r.LayerName == "Poteaux")
            .ToList();
        List<HatchEntity> colHatches = doc.Entities
            .OfType<HatchEntity>()
            .Where(h => h.LayerName == "Poteaux")
            .ToList();
        Assert.Equal(9, colRects.Count);
        Assert.Equal(9, colHatches.Count);
        Assert.All(colRects, r =>
        {
            Assert.Equal(0.30, r.Width, 6);
            Assert.Equal(0.30, r.Height, 6);
            Assert.NotNull(r.GroupId);
        });
        Assert.All(colHatches, h =>
        {
            Assert.Equal(HatchPattern.Solid, h.Pattern);
            Assert.NotNull(h.GroupId);
        });
        Assert.Equal(9, colRects.Select(r => r.GroupId).Distinct().Count());

        // Grouped doors (5 leaf + 90° swing arcs) on Menuiserie
        List<ArcEntity> doorArcs = doc.Entities
            .OfType<ArcEntity>()
            .Where(a => a.LayerName == "Menuiserie")
            .ToList();
        Assert.Equal(5, doorArcs.Count);
        Assert.All(doorArcs, a =>
        {
            Assert.NotNull(a.GroupId);
            Assert.Equal(Math.PI * 0.5, Math.Abs(a.SweepAngle), 6);
        });

        // Clean chained Cotation dimensions (no unit suffix)
        List<DimensionEntity> dims = doc.Entities
            .OfType<DimensionEntity>()
            .Where(d => d.LayerName == "Cotation")
            .ToList();
        Assert.All(dims, d => Assert.False(d.ShowUnitSuffix));
        string[] formatted = dims.Select(d => d.FormattedText).ToArray();
        Assert.Contains("3.90", formatted);
        Assert.Contains("4.20", formatted);
        Assert.Contains("8.40", formatted);
        Assert.Contains("4.00", formatted);
        Assert.Contains("4.60", formatted);
        Assert.Contains("8.90", formatted);

        // Lossless JSON round-trip
        CadDocument roundTripped = SpearCadSerializer.Deserialize(SpearCadSerializer.Serialize(doc));
        Assert.Equal(doc.Entities.Count, roundTripped.Entities.Count);
    }

    [Fact]
    public void ComputePdfLayout_CalculatesExactArchitecturalScalePointsPerMeter()
    {
        var extents = new BoundingBox2D(0, 0, 8.40, 8.90);

        PdfSheetLayout a4Landscape100 = CadExportService.ComputePdfLayout(
            extents,
            new PdfExportOptions(PdfPaperSize.A4, PdfOrientation.Landscape, PdfScaleMode.Scale1To100));
        Assert.Equal(297.0 * CadExportService.PointsPerMillimeter, a4Landscape100.PageWidthPt, precision: 2);
        Assert.Equal(210.0 * CadExportService.PointsPerMillimeter, a4Landscape100.PageHeightPt, precision: 2);
        Assert.Equal("1:100", a4Landscape100.ScaleLabel);
        // 4.00 m at 1:100 == 40.0 mm
        Assert.Equal(40.0, (4.0 * a4Landscape100.PointsPerMeter) / CadExportService.PointsPerMillimeter, precision: 4);

        PdfSheetLayout a3Landscape50 = CadExportService.ComputePdfLayout(
            extents,
            new PdfExportOptions(PdfPaperSize.A3, PdfOrientation.Landscape, PdfScaleMode.Scale1To50));
        Assert.Equal(420.0 * CadExportService.PointsPerMillimeter, a3Landscape50.PageWidthPt, precision: 2);
        Assert.Equal(297.0 * CadExportService.PointsPerMillimeter, a3Landscape50.PageHeightPt, precision: 2);
        Assert.Equal("1:50", a3Landscape50.ScaleLabel);
        // 4.00 m at 1:50 == 80.0 mm
        Assert.Equal(80.0, (4.0 * a3Landscape50.PointsPerMeter) / CadExportService.PointsPerMillimeter, precision: 4);

        PdfSheetLayout a4Portrait200 = CadExportService.ComputePdfLayout(
            extents,
            new PdfExportOptions(PdfPaperSize.A4, PdfOrientation.Portrait, PdfScaleMode.Scale1To200));
        Assert.Equal(210.0 * CadExportService.PointsPerMillimeter, a4Portrait200.PageWidthPt, precision: 2);
        Assert.Equal(297.0 * CadExportService.PointsPerMillimeter, a4Portrait200.PageHeightPt, precision: 2);
        // 4.00 m at 1:200 == 20.0 mm
        Assert.Equal(20.0, (4.0 * a4Portrait200.PointsPerMeter) / CadExportService.PointsPerMillimeter, precision: 4);
    }

    [Fact]
    public void ExportToPdf_ProducesValidPdfWithTitleBlock_ForLogementAt1To100And1To50()
    {
        CadDocument doc = SamplePlanGenerator.Create1ASLogementPlan();
        string pdf100 = Path.Combine(Path.GetTempPath(), $"spearcad_100_{Guid.NewGuid():N}.pdf");
        string pdf50 = Path.Combine(Path.GetTempPath(), $"spearcad_50_{Guid.NewGuid():N}.pdf");

        var labels = new PdfTitleBlockLabels(
            School: "الثانوية",
            Student: "التلميذ",
            Class: "القسم",
            Scale: "المقياس",
            Date: "التاريخ",
            FitScale: "ملاءمة");

        try
        {
            CadExportService.ExportToPdf(doc, pdf100, new PdfExportOptions(
                PaperSize: PdfPaperSize.A4,
                Orientation: PdfOrientation.Landscape,
                ScaleMode: PdfScaleMode.Scale1To100,
                IncludeGrid: false,
                IncludeFrameAndTitleBlock: true,
                SchoolName: "ثانوية الأمير عبد القادر",
                StudentName: "أحمد بن علي",
                ClassName: "1 ج م ع ت",
                DrawingTitle: "مخطط التوزيع — Logement",
                DateText: "2026-12-25",
                Labels: labels));

            CadExportService.ExportToPdf(doc, pdf50, new PdfExportOptions(
                PaperSize: PdfPaperSize.A3,
                Orientation: PdfOrientation.Landscape,
                ScaleMode: PdfScaleMode.Scale1To50,
                IncludeGrid: true,
                IncludeFrameAndTitleBlock: true,
                DrawingTitle: "Logement 1:50",
                Labels: labels));

            AssertValidPdf(pdf100);
            AssertValidPdf(pdf50);
        }
        finally
        {
            if (File.Exists(pdf100)) File.Delete(pdf100);
            if (File.Exists(pdf50)) File.Delete(pdf50);
        }
    }

    [Fact]
    public void MainViewModel_OpenSample1ASLogement_AndCancelPdfExport()
    {
        var vm = new MainViewModel();
        vm.OpenSample1ASLogementCommand.Execute(null);

        Assert.Contains("Logement", vm.WindowTitle);
        Assert.Equal("Murs", vm.ActiveLayerName);
        Assert.NotNull(vm.Document.GetLayer("Poteaux"));

        bool promptFileCalled = false;
        vm.PromptPdfExportOptions = _ => null;
        vm.PromptExportFile = (_, _, _) =>
        {
            promptFileCalled = true;
            return "cancelled.pdf";
        };

        vm.ExportPdfCommand.Execute(null);
        Assert.False(promptFileCalled);
    }

    private static void AssertValidPdf(string path)
    {
        Assert.True(File.Exists(path));
        byte[] bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 2000, $"Expected PDF > 2000 bytes, got {bytes.Length}.");

        string header = Encoding.ASCII.GetString(bytes, 0, Math.Min(8, bytes.Length));
        Assert.StartsWith("%PDF-", header);

        int tailLen = Math.Min(64, bytes.Length);
        string trailer = Encoding.ASCII.GetString(bytes, bytes.Length - tailLen, tailLen);
        Assert.Contains("%%EOF", trailer);
    }
}
