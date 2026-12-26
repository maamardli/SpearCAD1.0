using SpearCAD.App.Commands;
using SpearCAD.App.Export;
using SpearCAD.App.Services;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Samples;
using SpearCAD.Core.Serialization;
using System.Text;
using Xunit;

namespace SpearCAD.Tests;

public class Bundle2UiAndExportTests
{
    [Fact]
    public void TextEntity_RightAlignment_ExtendsLeftAndRoundTripsJson()
    {
        var text = new TextEntity(new Point2D(5.0, 2.0), "غرفة", textHeight: 0.40, rotationRadians: 0.0, TextAlignment.Right)
        {
            MeasuredWidthWorld = 2.0
        };

        BoundingBox2D box = text.GetBoundingBox();
        Assert.Equal(3.0, box.MinX, 6);
        Assert.Equal(5.0, box.MaxX, 6);
        Assert.True(text.HitTest(new Point2D(4.0, 2.1), 0.05));
        Assert.False(text.HitTest(new Point2D(5.5, 2.1), 0.05));

        var clone = (TextEntity)text.Clone();
        Assert.Equal(TextAlignment.Right, clone.Alignment);

        var target = new TextEntity();
        target.CopyStateFrom(text);
        Assert.Equal(TextAlignment.Right, target.Alignment);
        Assert.Equal(2.0, target.MeasuredWidthWorld);

        var doc = CadDocument.CreateDefault();
        doc.AddEntity(text);
        CadDocument loaded = SpearCadSerializer.Deserialize(SpearCadSerializer.Serialize(doc));
        TextEntity loadedText = Assert.IsType<TextEntity>(Assert.Single(loaded.Entities));
        Assert.Equal(TextAlignment.Right, loadedText.Alignment);
    }

    [Theory]
    [InlineData("دائره", ParsedCommandKind.SelectTool, "Circle")]
    [InlineData("ازاحه", ParsedCommandKind.SelectTool, "Offset")]
    [InlineData("اعاده", ParsedCommandKind.Redo, null)]
    [InlineData("تناظر", ParsedCommandKind.SelectTool, "Mirror")]
    [InlineData("ترقيم", ParsedCommandKind.SelectTool, "Dimension")]
    [InlineData("خَطّ", ParsedCommandKind.SelectTool, "Line")]
    [InlineData("خـط", ParsedCommandKind.SelectTool, "Line")]
    [InlineData("مُسْتَطِيل", ParsedCommandKind.SelectTool, "Rectangle")]
    public void CommandParser_NormalizesArabicVariantsHarakatAndTatweel(
        string input,
        ParsedCommandKind expectedKind,
        string? expectedToolId)
    {
        Assert.True(CommandParser.TryParse(input, out ParsedCommand? cmd));
        Assert.NotNull(cmd);
        Assert.Equal(expectedKind, cmd!.Kind);
        Assert.Equal(expectedToolId, cmd.ToolId);
    }

    [Fact]
    public void CadExportService_EvaluatePdfFit_AndRtlCartoucheExport()
    {
        var logementExtents = new BoundingBox2D(0, 0, 8.40, 8.90);
        PdfSheetLayout a4Fit100 = CadExportService.ComputePdfLayout(
            logementExtents,
            new PdfExportOptions(PdfPaperSize.A4, PdfOrientation.Landscape, PdfScaleMode.Scale1To100));
        PdfFitAssessment fit100 = CadExportService.EvaluatePdfFit(logementExtents, a4Fit100);
        Assert.False(fit100.OverflowsFrame);
        Assert.Equal(84.0, fit100.DrawnWidthMm, 2);
        Assert.Equal(89.0, fit100.DrawnHeightMm, 2);

        // Large 10×10 m plan at A4 Landscape 1:50 prints 200×200 mm > 190 mm frame height
        var largeExtents = new BoundingBox2D(0, 0, 10.0, 10.0);
        PdfSheetLayout a4Overflow50 = CadExportService.ComputePdfLayout(
            largeExtents,
            new PdfExportOptions(PdfPaperSize.A4, PdfOrientation.Landscape, PdfScaleMode.Scale1To50));
        PdfFitAssessment fit50 = CadExportService.EvaluatePdfFit(largeExtents, a4Overflow50);
        Assert.True(fit50.OverflowsFrame);

        // RTL PDF export with long title and Arabic fields
        CadDocument doc = SamplePlanGenerator.Create1ASLogementPlan();
        string pdfPath = Path.Combine(Path.GetTempPath(), $"spearcad_rtl_{Guid.NewGuid():N}.pdf");
        try
        {
            CadExportService.ExportToPdf(doc, pdfPath, new PdfExportOptions(
                PaperSize: PdfPaperSize.A4,
                Orientation: PdfOrientation.Landscape,
                ScaleMode: PdfScaleMode.Scale1To100,
                IncludeGrid: false,
                IncludeFrameAndTitleBlock: true,
                SchoolName: "ثانوية الأمير عبد القادر للرياضيات والهندسة المدنية",
                StudentName: "محمد بن عبد الله",
                ClassName: "1 ج م ع ت",
                DrawingTitle: "مخطط التوزيع المعماري الكامل للطابق الأرضي مع الأبعاد والمحاور والأعمدة",
                DateText: "2026-12-25",
                Labels: new PdfTitleBlockLabels("الثانوية", "التلميذ", "القسم", "المقياس", "التاريخ", "ملاءمة"),
                IsRtl: true));

            Assert.True(File.Exists(pdfPath));
            byte[] bytes = File.ReadAllBytes(pdfPath);
            Assert.True(bytes.Length > 2000);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes, 0, 8));
            int tailLen = Math.Min(64, bytes.Length);
            Assert.Contains("%%EOF", Encoding.ASCII.GetString(bytes, bytes.Length - tailLen, tailLen));
        }
        finally
        {
            if (File.Exists(pdfPath))
            {
                File.Delete(pdfPath);
            }
        }
    }

    [Fact]
    public void AppSettingsService_SavesLoadsAndHandlesMissingOrCorruptFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"spearcad_settings_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "settings.json");

        try
        {
            // Missing file returns defaults
            UserAppSettings missing = AppSettingsService.Load(path);
            Assert.Equal("en", missing.Language);
            Assert.False(missing.IsLightCanvas);

            // Round-trip
            var saved = new UserAppSettings
            {
                Language = "ar",
                IsLightCanvas = true,
                PdfSchoolName = "ثانوية النور",
                PdfStudentName = "أمين",
                PdfClassName = "1 ج م ع ت"
            };
            AppSettingsService.Save(saved, path);
            UserAppSettings loaded = AppSettingsService.Load(path);
            Assert.Equal("ar", loaded.Language);
            Assert.True(loaded.IsLightCanvas);
            Assert.Equal("ثانوية النور", loaded.PdfSchoolName);
            Assert.Equal("أمين", loaded.PdfStudentName);
            Assert.Equal("1 ج م ع ت", loaded.PdfClassName);
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));

            // Corrupt JSON falls back safely
            File.WriteAllText(path, "{ broken");
            UserAppSettings fallback = AppSettingsService.Load(path);
            Assert.Equal("en", fallback.Language);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void MainViewModel_ToggleInspector_LanguageClearsAlert_AndApplyUserSettings()
    {
        var vm = new MainViewModel();
        Assert.True(vm.IsInspectorVisible);

        vm.ToggleInspectorCommand.Execute(null);
        Assert.False(vm.IsInspectorVisible);
        vm.ToggleInspectorCommand.Execute(null);
        Assert.True(vm.IsInspectorVisible);

        // Unknown command raises IsStatusAlert; SetLanguage clears it cleanly
        Assert.False(vm.ExecuteCommandText("NO_SUCH_CMD"));
        Assert.True(vm.IsStatusAlert);

        vm.SetLanguageCommand.Execute("ar");
        Assert.False(vm.IsStatusAlert);
        Assert.Equal("ar", vm.Loc.CurrentLanguage);

        // ApplyUserSettings updates language and canvas theme
        vm.ApplyUserSettings(new UserAppSettings { Language = "fr", IsLightCanvas = true });
        Assert.Equal("fr", vm.Loc.CurrentLanguage);
        Assert.True(vm.IsLightCanvas);
    }
}
