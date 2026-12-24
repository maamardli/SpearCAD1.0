using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using Xunit;

namespace SpearCAD.Tests;

public class CommandHistoryTests
{
    [Fact]
    public void AddAndRemoveEntities_PreserveExactZOrderOnUndoAndRedo()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        var line1 = new LineEntity(new Point2D(0, 0), new Point2D(4, 0));
        var line2 = new LineEntity(new Point2D(0, 1), new Point2D(4, 1));
        var line3 = new LineEntity(new Point2D(0, 2), new Point2D(4, 2));

        history.Execute(new AddEntitiesCommand(doc, [line1, line2, line3]));
        Assert.Equal(3, doc.Entities.Count);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);

        // Delete middle entity (index 1)
        history.Execute(new RemoveEntitiesCommand(doc, [line2]));
        Assert.Equal(2, doc.Entities.Count);
        Assert.Equal([line1.Id, line3.Id], doc.Entities.Select(e => e.Id));

        // Undo deletion restores line2 back to index 1
        Assert.True(history.Undo());
        Assert.Equal(3, doc.Entities.Count);
        Assert.Equal([line1.Id, line2.Id, line3.Id], doc.Entities.Select(e => e.Id));
        Assert.True(history.CanRedo);

        // Redo deletion removes line2 again
        Assert.True(history.Redo());
        Assert.Equal(2, doc.Entities.Count);
        Assert.Equal([line1.Id, line3.Id], doc.Entities.Select(e => e.Id));
    }

    [Fact]
    public void UpdateEntitiesCommand_UndoAndRedo_PreserveEntityIdentityAndState()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        var wall = new LineEntity(new Point2D(0, 0), new Point2D(5, 0)) { LayerName = "Walls" };
        doc.AddEntity(wall);

        CadEntity before = wall.Clone();
        var after = (LineEntity)wall.Clone();
        after.MoveGripPoint(1, new Point2D(7, 2));

        history.Execute(new UpdateEntitiesCommand([new EntityStateChange(wall, before, after)], "Grip Edit"));
        Assert.Equal(new Point2D(7, 2), wall.End);

        Assert.True(history.Undo());
        Assert.Equal(new Point2D(5, 0), wall.End);
        Assert.Same(wall, doc.Entities[0]);

        Assert.True(history.Redo());
        Assert.Equal(new Point2D(7, 2), wall.End);
    }

    [Fact]
    public void ReplaceEntitiesCommand_AndNewActionAfterUndo_ClearsRedoStack()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        var rect = new RectangleEntity(new Point2D(0, 0), 4.0, 3.0) { LayerName = "Walls" };
        history.Execute(new AddEntitiesCommand(doc, rect));

        var seg1 = new LineEntity(new Point2D(0, 0), new Point2D(1.5, 0)) { LayerName = "Walls" };
        var seg2 = new LineEntity(new Point2D(2.5, 0), new Point2D(4.0, 0)) { LayerName = "Walls" };
        history.Execute(new ReplaceEntitiesCommand(doc, [rect], [seg1, seg2], "Trim"));

        Assert.Equal(2, doc.Entities.Count);
        Assert.True(history.Undo());
        Assert.Single(doc.Entities);
        Assert.Same(rect, doc.Entities[0]);

        // New command after Undo must clear the redo stack
        var extra = new CircleEntity(new Point2D(2, 2), 0.5);
        history.Execute(new AddEntitiesCommand(doc, extra));
        Assert.False(history.CanRedo);
        Assert.Equal(2, doc.Entities.Count);
    }

    [Fact]
    public void LayerCommands_AndCompositeAction_UndoAndRedoCleanly()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        var customLayer = new CadLayer("Furniture", CadColor.FromRgb(56, 189, 248), 0.18, LineType.Continuous);
        var line = new LineEntity(Point2D.Zero, new Point2D(2, 0)) { LayerName = "0" };
        doc.AddEntity(line);

        var composite = new CompositeCommandAction(
            [
                new AddLayerCommand(doc, customLayer),
                new ChangeEntityLayerCommand([line], "Furniture"),
                new ToggleLayerFlagCommand(customLayer, LayerFlagKind.Lock, false, true)
            ],
            "Setup Furniture");

        history.Execute(composite);
        Assert.NotNull(doc.GetLayer("Furniture"));
        Assert.Equal("Furniture", doc.ActiveLayerName);
        Assert.Equal("Furniture", line.LayerName);
        Assert.True(customLayer.IsLocked);

        Assert.True(history.Undo());
        Assert.Null(doc.GetLayer("Furniture"));
        Assert.Equal("0", doc.ActiveLayerName);
        Assert.Equal("0", line.LayerName);
        Assert.False(customLayer.IsLocked);

        Assert.True(history.Redo());
        Assert.NotNull(doc.GetLayer("Furniture"));
        Assert.Equal("Furniture", line.LayerName);
        Assert.True(customLayer.IsLocked);

        history.Clear();
        Assert.False(history.Undo());
        Assert.False(history.Redo());
    }

    [Fact]
    public void UpdateLayerCommand_UndoAndRedo_RestoresPropertiesRenamedEntitiesAndActiveLayer()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        CadLayer walls = doc.GetLayer("Walls")!;
        CadColor originalColor = walls.Color;
        double originalWeight = walls.LineWeight;
        LineType originalLineType = walls.LineType;

        var wallLine = new LineEntity(Point2D.Zero, new Point2D(5, 0)) { LayerName = "Walls" };
        doc.AddEntity(wallLine);
        doc.ActiveLayerName = "Walls";

        // Guards: Layer "0" cannot be renamed; duplicate names are rejected.
        CadLayer defaultLayer = doc.GetLayer(CadLayer.DefaultLayerName)!;
        Assert.Throws<InvalidOperationException>(() =>
            new UpdateLayerCommand(doc, defaultLayer, new CadLayer("RenamedZero", CadColor.White)));
        Assert.Throws<InvalidOperationException>(() =>
            new UpdateLayerCommand(doc, walls, new CadLayer("Dimensions", CadColor.FromRgb(239, 68, 68))));

        var red = CadColor.FromRgb(239, 68, 68);
        var updatedState = new CadLayer("MURS", red, 0.50, LineType.Center, isVisible: true, isLocked: false);
        history.Execute(new UpdateLayerCommand(doc, walls, updatedState, "Edit Layer MURS"));

        Assert.Equal("MURS", walls.Name);
        Assert.Equal(red, walls.Color);
        Assert.Equal(0.50, walls.LineWeight, 6);
        Assert.Equal(LineType.Center, walls.LineType);
        Assert.Equal("MURS", wallLine.LayerName);
        Assert.Equal("MURS", doc.ActiveLayerName);

        Assert.True(history.Undo());
        Assert.Equal("Walls", walls.Name);
        Assert.Equal(originalColor, walls.Color);
        Assert.Equal(originalWeight, walls.LineWeight, 6);
        Assert.Equal(originalLineType, walls.LineType);
        Assert.Equal("Walls", wallLine.LayerName);
        Assert.Equal("Walls", doc.ActiveLayerName);

        Assert.True(history.Redo());
        Assert.Equal("MURS", walls.Name);
        Assert.Equal("MURS", wallLine.LayerName);
        Assert.Equal("MURS", doc.ActiveLayerName);
    }

    [Fact]
    public void RemoveLayerCommand_UndoAndRedo_ReassignsEntitiesAndRestoresOrder()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var history = new CommandHistoryManager();

        int originalIndex = doc.Layers.FindIndex(l => l.Name == "Walls");
        var wallLine = new LineEntity(Point2D.Zero, new Point2D(4, 0)) { LayerName = "Walls" };
        doc.AddEntity(wallLine);
        doc.ActiveLayerName = "Walls";

        // Guards: Layer "0" cannot be deleted; non-empty layer requires reassign flag.
        Assert.Throws<InvalidOperationException>(() =>
            new RemoveLayerCommand(doc, CadLayer.DefaultLayerName));
        Assert.Throws<InvalidOperationException>(() =>
            new RemoveLayerCommand(doc, "Walls", reassignEntitiesToDefault: false));

        history.Execute(new RemoveLayerCommand(doc, "Walls", reassignEntitiesToDefault: true, "Delete Walls"));

        Assert.Null(doc.GetLayer("Walls"));
        Assert.Equal(CadLayer.DefaultLayerName, wallLine.LayerName);
        Assert.Equal(CadLayer.DefaultLayerName, doc.ActiveLayerName);

        Assert.True(history.Undo());
        Assert.NotNull(doc.GetLayer("Walls"));
        Assert.Equal(originalIndex, doc.Layers.FindIndex(l => l.Name == "Walls"));
        Assert.Equal("Walls", wallLine.LayerName);
        Assert.Equal("Walls", doc.ActiveLayerName);

        Assert.True(history.Redo());
        Assert.Null(doc.GetLayer("Walls"));
        Assert.Equal(CadLayer.DefaultLayerName, wallLine.LayerName);
        Assert.Equal(CadLayer.DefaultLayerName, doc.ActiveLayerName);
    }
}
