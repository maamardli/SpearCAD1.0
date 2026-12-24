using System.Windows.Media;
using SpearCAD.App.Dialogs;
using SpearCAD.App.Rendering;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using Xunit;

namespace SpearCAD.Tests;

public class AppViewModelAndRenderingTests
{
    [Fact]
    public void ExportPng_And_ExportSvg_WhenOptionsCancelled_DoNotInvokePromptExportFile()
    {
        var vm = new MainViewModel();
        bool promptExportFileCalled = false;

        vm.PromptExportOptions = _ => null;
        vm.PromptExportFile = (_, _, _) =>
        {
            promptExportFileCalled = true;
            return "should_not_be_used.png";
        };

        vm.ExportPngCommand.Execute(null);
        vm.ExportSvgCommand.Execute(null);

        Assert.False(promptExportFileCalled);
    }

    [Fact]
    public void OpenDocument_WhenFileIsCorrupt_SurfacesLocalizedErrorAndPreservesExistingDocument()
    {
        var vm = new MainViewModel();
        var line = new LineEntity(new Point2D(0, 0), new Point2D(3, 0));
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [line], "Add test line"));
        Assert.True(vm.CanUndo);
        int initialCount = vm.DocumentEntitiesCount;

        string tempPath = Path.Combine(Path.GetTempPath(), $"spearcad_corrupt_{Guid.NewGuid():N}.spearcad");
        File.WriteAllText(tempPath, "{ invalid json !!!");

        string? capturedTitle = null;
        string? capturedMessage = null;
        vm.PromptOpenFile = () => tempPath;
        vm.ShowErrorMessage = (title, message) =>
        {
            capturedTitle = title;
            capturedMessage = message;
        };

        try
        {
            vm.OpenDocumentCommand.Execute(null);

            Assert.Equal(initialCount, vm.DocumentEntitiesCount);
            Assert.True(vm.CanUndo);
            Assert.Equal("Error", capturedTitle);
            Assert.NotNull(capturedMessage);
            Assert.StartsWith("Failed to open file:", capturedMessage);
            Assert.Equal(capturedMessage, vm.ActiveToolPrompt);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void SelectedEntityDimensionsText_LocalizesAcrossEnFrAr_AndUpdatesOnLanguageSwitch()
    {
        var vm = new MainViewModel();
        var rect = new RectangleEntity(new Point2D(1, 2), 4, 3);
        var poly = new PolylineEntity([new Point2D(0, 0), new Point2D(2, 0), new Point2D(2, 2)], isClosed: true);
        var circle = new CircleEntity(new Point2D(2, 3), 1.5);
        var arc = new ArcEntity(new Point2D(0, 0), 1.0, 0, Math.PI * 0.5);
        var dim = new DimensionEntity(new Point2D(0, 0), new Point2D(4, 0), new Point2D(2, -0.5), DimensionMode.Horizontal);

        var changedProperties = new List<string?>();
        vm.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

        vm.UpdateSelection([rect]);
        Assert.Contains("Corner:", vm.SelectedEntityDimensionsText);

        changedProperties.Clear();
        vm.SetLanguageCommand.Execute("fr");
        Assert.Contains(nameof(MainViewModel.SelectedEntityDimensionsText), changedProperties);
        Assert.Contains("Coin:", vm.SelectedEntityDimensionsText);

        vm.UpdateSelection([poly]);
        Assert.Contains("Sommets:", vm.SelectedEntityDimensionsText);
        Assert.Contains("Fermée", vm.SelectedEntityDimensionsText);
        Assert.Contains("L totale", vm.SelectedEntityDimensionsText);

        vm.UpdateSelection([circle]);
        Assert.Contains("Centre:", vm.SelectedEntityDimensionsText);

        vm.UpdateSelection([arc]);
        Assert.Contains("Ouverture", vm.SelectedEntityDimensionsText);
        Assert.Contains("L arc", vm.SelectedEntityDimensionsText);

        vm.UpdateSelection([dim]);
        Assert.Contains("Horizontale", vm.SelectedEntityDimensionsText);

        vm.SetLanguageCommand.Execute("ar");
        Assert.Contains("أفقي", vm.SelectedEntityDimensionsText);
    }

    [Fact]
    public void TextShapingService_SplitVisualRuns_OrdersMixedArabicAndLtrCorrectly()
    {
        IReadOnlyList<VisualTextRun> room1 = TextShapingService.SplitVisualRuns("غرفة 1");
        Assert.Equal(["1", " ", "غرفة"], room1.Select(r => r.Text));
        Assert.Equal([false, true, true], room1.Select(r => r.IsRtl));

        IReadOnlyList<VisualTextRun> flatF2 = TextShapingService.SplitVisualRuns("شقة F2");
        Assert.Equal(["F2", " ", "شقة"], flatF2.Select(r => r.Text));

        IReadOnlyList<VisualTextRun> bedroom = TextShapingService.SplitVisualRuns("غرفة النوم");
        VisualTextRun singleRtl = Assert.Single(bedroom);
        Assert.Equal("غرفة النوم", singleRtl.Text);
        Assert.True(singleRtl.IsRtl);

        IReadOnlyList<VisualTextRun> roomMeters = TextShapingService.SplitVisualRuns("غرفة 1 م");
        Assert.Equal(["م", " ", "1", " ", "غرفة"], roomMeters.Select(r => r.Text));

        IReadOnlyList<VisualTextRun> mixedLtrFirst = TextShapingService.SplitVisualRuns("Salon غرفة 1");
        Assert.Equal(["Salon ", "1", " ", "غرفة"], mixedLtrFirst.Select(r => r.Text));

        IReadOnlyList<VisualTextRun> pureLtr = TextShapingService.SplitVisualRuns("3.50 m");
        VisualTextRun singleLtr = Assert.Single(pureLtr);
        Assert.Equal("3.50 m", singleLtr.Text);
        Assert.False(singleLtr.IsRtl);
    }

    [Fact]
    public void LayerItemViewModel_SwatchBrush_IsCachedAndFrozen()
    {
        var layer = new CadLayer("Walls", CadColor.FromRgb(56, 189, 248), 0.35, LineType.Continuous);
        var item = new LayerItemViewModel(layer, (_, _, _, _) => { });

        Brush first = item.SwatchBrush;
        Brush second = item.SwatchBrush;

        Assert.Same(first, second);
        Assert.True(first.IsFrozen);
    }

    [Fact]
    public void MainViewModel_IsLightCanvas_TogglesAndBumpsRenderVersion()
    {
        var vm = new MainViewModel();
        Assert.False(vm.IsLightCanvas);
        Assert.Equal("Light", vm.CanvasThemeToggleLabel);
        int initialVersion = vm.RenderVersion;

        vm.ToggleLightCanvasCommand.Execute(null);

        Assert.True(vm.IsLightCanvas);
        Assert.Equal("Dark", vm.CanvasThemeToggleLabel);
        Assert.True(vm.RenderVersion > initialVersion);

        int afterEnableVersion = vm.RenderVersion;
        vm.ToggleLightCanvasCommand.Execute(null);

        Assert.False(vm.IsLightCanvas);
        Assert.True(vm.RenderVersion > afterEnableVersion);
    }

    [Fact]
    public void MainViewModel_AddEditDeleteLayer_ExecutesReversibleCommandsViaCallbacks()
    {
        var vm = new MainViewModel();
        int initialLayerCount = vm.Layers.Count;

        // Add Layer via dialog callback
        vm.PromptLayerProperties = (_, _) =>
            new LayerDialogResult("AXES", CadColor.FromRgb(239, 68, 68), 0.25, LineType.Center, IsAdaptiveColor: false);
        vm.AddLayerCommand.Execute(null);

        Assert.Equal(initialLayerCount + 1, vm.Layers.Count);
        LayerItemViewModel axesVm = vm.Layers.Single(l => l.Name == "AXES");
        Assert.Equal(LineType.Center, axesVm.LineType);
        Assert.Equal("AXES", vm.ActiveLayerName);

        // Place an entity on AXES, then edit/rename AXES -> AXES_MAIN
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [new LineEntity(Point2D.Zero, new Point2D(2, 0)) { LayerName = "AXES" }]));
        vm.PromptLayerProperties = (_, _) =>
            new LayerDialogResult("AXES_MAIN", CadColor.Green, 0.35, LineType.Dashed, IsAdaptiveColor: false);
        vm.EditLayerCommand.Execute(axesVm);

        LayerItemViewModel renamedVm = vm.Layers.Single(l => l.Name == "AXES_MAIN");
        Assert.Equal(LineType.Dashed, renamedVm.LineType);
        Assert.Equal("AXES_MAIN", vm.ActiveLayerName);
        Assert.Equal("AXES_MAIN", vm.Document.Entities[0].LayerName);

        // Cancel delete confirmation keeps layer
        vm.PromptConfirmDeleteLayer = (_, _) => false;
        vm.DeleteLayerCommand.Execute(renamedVm);
        Assert.Contains(vm.Layers, l => l.Name == "AXES_MAIN");

        // Confirm delete reassigns entity to "0" and supports Undo
        vm.PromptConfirmDeleteLayer = (_, _) => true;
        vm.DeleteLayerCommand.Execute(renamedVm);
        Assert.DoesNotContain(vm.Layers, l => l.Name == "AXES_MAIN");
        Assert.Equal(CadLayer.DefaultLayerName, vm.Document.Entities[0].LayerName);
        Assert.Equal(CadLayer.DefaultLayerName, vm.ActiveLayerName);

        vm.UndoCommand.Execute(null);
        Assert.Contains(vm.Layers, l => l.Name == "AXES_MAIN");
        Assert.Equal("AXES_MAIN", vm.Document.Entities[0].LayerName);
        Assert.Equal("AXES_MAIN", vm.ActiveLayerName);
    }
}
