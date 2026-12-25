using System.Text.Json;
using SpearCAD.App.Controls;
using SpearCAD.App.Tools;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public class Bundle1StabilityTests
{
    [Fact]
    public void CommandHistoryManager_TracksDirtyStateAcrossExecuteUndoRedoMarkCleanAndBranch()
    {
        var doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();
        var line1 = new LineEntity(Point2D.Zero, new Point2D(1, 0));
        var line2 = new LineEntity(new Point2D(1, 0), new Point2D(2, 0));

        Assert.False(history.IsDirty);

        history.Execute(new AddEntitiesCommand(doc, [line1], "Add 1"));
        Assert.True(history.IsDirty);

        // Undo back to initial clean state
        Assert.True(history.Undo());
        Assert.False(history.IsDirty);

        // Redo dirties again, then MarkClean pins this state
        Assert.True(history.Redo());
        Assert.True(history.IsDirty);

        history.MarkClean();
        Assert.False(history.IsDirty);

        // Undo past the saved marker dirties, then executing a new branch loses the marker permanently
        Assert.True(history.Undo());
        Assert.True(history.IsDirty);

        history.Execute(new AddEntitiesCommand(doc, [line2], "Add 2"));
        Assert.True(history.IsDirty);
        Assert.True(history.Undo());
        Assert.True(history.IsDirty);

        history.Clear();
        Assert.False(history.IsDirty);
    }

    [Fact]
    public void MainViewModel_DirtyFlagAndUnsavedChangesPrompt_ProtectNewOpenAndSamples()
    {
        var vm = new MainViewModel();
        Assert.False(vm.IsDirty);
        Assert.DoesNotContain("*", vm.WindowTitle);

        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [new LineEntity(Point2D.Zero, new Point2D(3, 0))]));
        Assert.True(vm.IsDirty);
        Assert.Contains("*", vm.WindowTitle);

        // Cancel stops NewDocument and OpenSample*
        vm.PromptConfirmUnsavedChanges = () => UnsavedChangesChoice.Cancel;
        vm.NewDocumentCommand.Execute(null);
        Assert.Equal(1, vm.DocumentEntitiesCount);
        vm.OpenSampleApartmentCommand.Execute(null);
        Assert.Equal(1, vm.DocumentEntitiesCount);
        vm.OpenSample1ASLogementCommand.Execute(null);
        Assert.Equal(1, vm.DocumentEntitiesCount);

        bool openDialogInvoked = false;
        vm.PromptOpenFile = () => { openDialogInvoked = true; return null; };
        vm.OpenDocumentCommand.Execute(null);
        Assert.False(openDialogInvoked);

        // Save choice when SaveAs is cancelled aborts discarding
        vm.PromptConfirmUnsavedChanges = () => UnsavedChangesChoice.Save;
        vm.PromptSaveFile = _ => null;
        Assert.False(vm.ConfirmDiscardUnsavedChanges());
        Assert.True(vm.IsDirty);

        // Save choice with valid path saves atomically, marks clean, and proceeds
        string tempPath = Path.Combine(Path.GetTempPath(), $"spearcad_bundle1_{Guid.NewGuid():N}.spearcad");
        try
        {
            vm.PromptSaveFile = _ => tempPath;
            Assert.True(vm.ConfirmDiscardUnsavedChanges());
            Assert.False(vm.IsDirty);
            Assert.DoesNotContain("*", vm.WindowTitle);
            Assert.True(File.Exists(tempPath));

            // Make dirty again, Discard allows NewDocument
            vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [new LineEntity(Point2D.Zero, new Point2D(1, 1))]));
            Assert.True(vm.IsDirty);
            vm.PromptConfirmUnsavedChanges = () => UnsavedChangesChoice.Discard;
            vm.NewDocumentCommand.Execute(null);
            Assert.False(vm.IsDirty);
            Assert.Equal(0, vm.DocumentEntitiesCount);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Theory]
    [InlineData("4,3", DynamicInputMode.WidthAndHeight, 4.0, 3.0)]
    [InlineData("4.20, 3.50", DynamicInputMode.WidthAndHeight, 4.20, 3.50)]
    [InlineData("4x3", DynamicInputMode.WidthAndHeight, 4.0, 3.0)]
    [InlineData("4.2 3.5", DynamicInputMode.WidthAndHeight, 4.2, 3.5)]
    [InlineData("4,20;3,50", DynamicInputMode.WidthAndHeight, 4.20, 3.50)]
    [InlineData("4,20,3,50", DynamicInputMode.WidthAndHeight, 4.20, 3.50)]
    [InlineData("4.5", DynamicInputMode.WidthAndHeight, 4.5, null)]
    [InlineData("4,3", DynamicInputMode.Length, 4.3, null)]
    [InlineData("0,20", DynamicInputMode.OffsetDistance, 0.20, null)]
    [InlineData("0,15", DynamicInputMode.HatchSpacing, 0.15, null)]
    [InlineData("-45,5", DynamicInputMode.Angle, -45.5, null)]
    public void DynamicInputParser_TryParse_HandlesCommaPairsDecimalsAndAngles(
        string input,
        DynamicInputMode mode,
        double expectedPrimary,
        double? expectedSecondary)
    {
        Assert.True(DynamicInputParser.TryParse(input, mode, out double primary, out double? secondary));
        Assert.Equal(expectedPrimary, primary, 6);
        if (expectedSecondary is double sec)
        {
            Assert.NotNull(secondary);
            Assert.Equal(sec, secondary!.Value, 6);
        }
        else
        {
            Assert.Null(secondary);
        }
    }

    [Fact]
    public void DynamicInputParser_IsCharacterAllowed_FiltersSeparatorsByMode()
    {
        Assert.True(DynamicInputParser.IsCharacterAllowed('x', DynamicInputMode.WidthAndHeight, "4"));
        Assert.True(DynamicInputParser.IsCharacterAllowed(';', DynamicInputMode.WidthAndHeight, "4"));
        Assert.True(DynamicInputParser.IsCharacterAllowed(' ', DynamicInputMode.WidthAndHeight, "4"));
        Assert.False(DynamicInputParser.IsCharacterAllowed(' ', DynamicInputMode.WidthAndHeight, ""));

        Assert.False(DynamicInputParser.IsCharacterAllowed('x', DynamicInputMode.Length, "4"));
        Assert.False(DynamicInputParser.IsCharacterAllowed(';', DynamicInputMode.Length, "4"));
        Assert.False(DynamicInputParser.IsCharacterAllowed(' ', DynamicInputMode.Length, "4"));
        Assert.False(DynamicInputParser.IsCharacterAllowed('-', DynamicInputMode.Length, ""));

        Assert.True(DynamicInputParser.IsCharacterAllowed('-', DynamicInputMode.Angle, ""));
        Assert.False(DynamicInputParser.IsCharacterAllowed('-', DynamicInputMode.Angle, "4"));
        Assert.False(DynamicInputParser.IsCharacterAllowed('x', DynamicInputMode.Angle, "4"));
    }

    [Fact]
    public void MainViewModel_HandleEscape_ExitsToolBeforeClearingSelection()
    {
        var vm = new MainViewModel();
        var line = new LineEntity(Point2D.Zero, new Point2D(2, 0));
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [line]));
        vm.UpdateSelection([line]);

        vm.SelectToolCommand.Execute("Move");
        Assert.Equal("Move", vm.ActiveToolId);
        Assert.Single(vm.SelectedEntities);

        // Stage 3: exit Move back to Select, preserving selection
        vm.HandleEscape();
        Assert.Equal("Select", vm.ActiveToolId);
        Assert.Single(vm.SelectedEntities);

        // Stage 4: clear selection
        vm.HandleEscape();
        Assert.Equal("Select", vm.ActiveToolId);
        Assert.Empty(vm.SelectedEntities);
    }

    [Fact]
    public void MainViewModel_UndoClearsTransientInputAndRefreshesPrompt()
    {
        var vm = new MainViewModel();
        bool clearInputFired = false;
        vm.ClearCanvasTransientInputRequested += (_, _) => clearInputFired = true;

        var existing = new LineEntity(Point2D.Zero, new Point2D(1, 0));
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [existing]));

        vm.SelectToolCommand.Execute("Line");
        var ctx = new ToolContext
        {
            Document = vm.Document,
            GetWorldHitTolerance = () => 0.1,
            GetSelectedEntities = () => vm.SelectedEntities,
            SetSelection = vm.UpdateSelection,
            ToggleSelection = _ => { },
            ClearSelection = () => vm.UpdateSelection([]),
            IsShiftDown = () => false,
            WorldToScreen = p => p,
            ExecuteCommand = vm.ExecuteCommand,
            CommitEntity = _ => { },
            NotifyEntityModified = () => { },
            RequestRedraw = () => { },
            NotifyPromptChanged = vm.OnToolPromptChanged,
            NotifyLockedLayerBlocked = vm.OnLockedLayerBlocked
        };

        vm.ActiveTool.OnMouseDown(Point2D.Zero, ToolMouseButton.Left, ctx);
        Assert.True(vm.ActiveTool.HasActiveOperation);
        Assert.Equal(vm.Loc["Prompt_Line_End"], vm.ActiveToolPrompt);

        clearInputFired = false;
        vm.UndoCommand.Execute(null);
        Assert.True(clearInputFired);
        Assert.False(vm.ActiveTool.HasActiveOperation);
        Assert.Equal(vm.Loc["Prompt_Line_Start"], vm.ActiveToolPrompt);
    }

    [Fact]
    public void LayerVisibilityAndLockGuards_BlockHiddenAndLockedEdits()
    {
        var vm = new MainViewModel();
        CadLayer walls = vm.Document.GetLayer("Walls")!;
        var wall1 = new LineEntity(Point2D.Zero, new Point2D(4, 0)) { LayerName = "Walls" };
        var wall2 = new LineEntity(new Point2D(4, 0), new Point2D(4, 3)) { LayerName = "Walls" };
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [wall1, wall2]));
        vm.UpdateSelection([wall1, wall2]);

        // Hiding Walls prunes hidden entities from selection automatically
        vm.ExecuteCommand(new ToggleLayerFlagCommand(walls, LayerFlagKind.Visibility, true, false));
        Assert.Empty(vm.SelectedEntities);

        // SelectTool refuses grip drags and MoveTool refuses targeting entities on a hidden layer even if somehow selected
        var selectTool = new SelectTool();
        var ctx = new ToolContext
        {
            Document = vm.Document,
            GetWorldHitTolerance = () => 0.2,
            GetSelectedEntities = () => [wall1],
            SetSelection = _ => { },
            ToggleSelection = _ => { },
            ClearSelection = () => { },
            IsShiftDown = () => false,
            WorldToScreen = p => p,
            ExecuteCommand = _ => { },
            CommitEntity = _ => { },
            NotifyEntityModified = () => { },
            RequestRedraw = () => { },
            NotifyPromptChanged = () => { },
            NotifyLockedLayerBlocked = () => { }
        };
        selectTool.OnMouseDown(wall1.Start, ToolMouseButton.Left, ctx);
        Assert.Null(selectTool.ActiveGrip);

        var moveTool = new MoveTool();
        moveTool.OnMouseDown(wall1.Start, ToolMouseButton.Left, ctx);
        Assert.False(moveTool.HasActiveOperation);

        // Unhide, then lock Walls
        vm.ExecuteCommand(new ToggleLayerFlagCommand(walls, LayerFlagKind.Visibility, false, true));
        vm.ExecuteCommand(new ToggleLayerFlagCommand(walls, LayerFlagKind.Lock, false, true));
        vm.UpdateSelection([wall1, wall2]);

        // Cannot delete locked layer
        LayerItemViewModel wallsVm = vm.Layers.Single(l => l.Name == "Walls");
        vm.DeleteLayerCommand.Execute(wallsVm);
        Assert.Contains(vm.Layers, l => l.Name == "Walls");
        Assert.Equal(vm.Loc["Error_CannotDeleteLockedLayer"], vm.ActiveToolPrompt);

        // Cannot change layer of locked entity via Properties combo
        vm.SelectedEntityLayerName = "0";
        Assert.Equal("Walls", wall1.LayerName);

        // Cannot move an unlocked entity onto a locked layer
        var freeLine = new LineEntity(new Point2D(0, 5), new Point2D(2, 5)) { LayerName = "0" };
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [freeLine]));
        vm.UpdateSelection([freeLine]);
        vm.SelectedEntityLayerName = "Walls";
        Assert.Equal("0", freeLine.LayerName);

        // PolylineTool refuses FinishPolyline when active layer becomes locked mid-draw
        vm.Document.ActiveLayerName = "Walls";
        var polyTool = new PolylineTool();
        var polyCtx = new ToolContext
        {
            Document = vm.Document,
            GetWorldHitTolerance = () => 0.1,
            GetSelectedEntities = () => [],
            SetSelection = _ => { },
            ToggleSelection = _ => { },
            ClearSelection = () => { },
            IsShiftDown = () => false,
            WorldToScreen = p => p,
            ExecuteCommand = vm.ExecuteCommand,
            CommitEntity = e => vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [e])),
            NotifyEntityModified = () => { },
            RequestRedraw = () => { },
            NotifyPromptChanged = () => { },
            NotifyLockedLayerBlocked = () => { }
        };
        walls.IsLocked = false;
        polyTool.OnMouseDown(Point2D.Zero, ToolMouseButton.Left, polyCtx);
        polyTool.OnMouseDown(new Point2D(2, 0), ToolMouseButton.Left, polyCtx);
        walls.IsLocked = true;
        int beforeCount = vm.Document.Entities.Count;
        polyTool.OnMouseDown(new Point2D(2, 2), ToolMouseButton.Right, polyCtx);
        Assert.Equal(beforeCount, vm.Document.Entities.Count);
        Assert.True(polyTool.HasActiveOperation);
    }

    [Fact]
    public void MainViewModel_NumericOptionsPreserveRawTypingAndAddLayerHandlesEmptyList()
    {
        var vm = new MainViewModel();
        int initialVersion = vm.RenderVersion;

        // Raw typing "0.1" must not immediately snap back to "0.10"
        vm.OffsetDistanceText = "0.1";
        Assert.Equal("0.1", vm.OffsetDistanceText);
        Assert.True(vm.RenderVersion > initialVersion);

        vm.CommitNumericOptionFormatting();
        Assert.Equal("0.10", vm.OffsetDistanceText);

        // Empty layers list fallback in AddLayer must not throw negative modulo exception
        vm.Document.Layers.Clear();
        vm.Layers.Clear();
        vm.AddLayerCommand.Execute(null);
        Assert.Single(vm.Document.Layers);
    }

    [Fact]
    public void Serializer_AtomicSaveAndDefensiveDeserialization_HandleMalformedInputs()
    {
        // Null collections, duplicate layer names, empty/duplicate entity IDs
        string dupId = Guid.NewGuid().ToString();
        string rawJson = $$"""
            {
              "formatVersion": 1,
              "units": "m",
              "activeLayerName": "Missing",
              "layers": [
                { "name": " Walls ", "color": "#FF38BDF8", "lineWeight": 0.35, "lineType": "Continuous" },
                { "name": "walls", "color": "#FFFFFFFF", "lineWeight": 0.20, "lineType": "Dashed" }
              ],
              "entities": [
                { "$type": "line", "id": "{{dupId}}", "layerName": "Walls", "start": {"x":0,"y":0}, "end": {"x":1,"y":0} },
                { "$type": "line", "id": "{{dupId}}", "layerName": "Walls", "start": {"x":1,"y":0}, "end": {"x":2,"y":0} },
                { "$type": "line", "id": "00000000-0000-0000-0000-000000000000", "layerName": "0", "start": {"x":2,"y":0}, "end": {"x":3,"y":0} }
              ]
            }
            """;

        CadDocument doc = SpearCadSerializer.Deserialize(rawJson);
        Assert.NotNull(doc.GetLayer("0"));
        Assert.Single(doc.Layers, l => string.Equals(l.Name, "Walls", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("0", doc.ActiveLayerName);
        Assert.Equal(3, doc.Entities.Select(e => e.Id).Distinct().Count());
        Assert.DoesNotContain(doc.Entities, e => e.Id == Guid.Empty);

        // Null lists
        CadDocument nullListsDoc = SpearCadSerializer.Deserialize("""{ "layers": null, "entities": null }""");
        Assert.NotNull(nullListsDoc.Layers);
        Assert.NotNull(nullListsDoc.Entities);
        Assert.NotNull(nullListsDoc.GetLayer("0"));

        // Invalid color throws JsonException (not FormatException)
        Assert.Throws<JsonException>(() =>
            SpearCadSerializer.Deserialize("""{ "layers": [ { "name": "0", "color": "#ZZZZZZ" } ] }"""));

        // Atomic Save leaves no .tmp files
        string dir = Path.Combine(Path.GetTempPath(), $"spearcad_atomic_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string targetPath = Path.Combine(dir, "plan.spearcad");
        try
        {
            SpearCadSerializer.SaveToFile(doc, targetPath);
            Assert.True(File.Exists(targetPath));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
