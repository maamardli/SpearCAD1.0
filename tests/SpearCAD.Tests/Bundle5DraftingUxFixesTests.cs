using System.Windows.Input;
using SpearCAD.App.Controls;
using SpearCAD.App.Tools;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Snapping;
using Xunit;

namespace SpearCAD.Tests;

public sealed class Bundle5DraftingUxFixesTests
{
    private static ToolContext CreateContext(CadDocument doc, double hitTolerance = 0.2) => new()
    {
        Document = doc,
        GetWorldHitTolerance = () => hitTolerance,
        GetSelectedEntities = () => Array.Empty<CadEntity>(),
        SetSelection = _ => { },
        ToggleSelection = _ => { },
        ClearSelection = () => { },
        IsShiftDown = () => false,
        WorldToScreen = p => p,
        ExecuteCommand = cmd => cmd.Execute(),
        CommitEntity = entity => doc.AddEntity(entity),
        NotifyEntityModified = () => { },
        RequestRedraw = () => { },
        NotifyPromptChanged = () => { },
        NotifyLockedLayerBlocked = () => { }
    };

    [Fact]
    public void CircleTool_RadiusMode_CommitsExactRadiusFromNumericInput()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc);
        var tool = new CircleTool();

        Assert.Equal(CircleInputMode.Radius, tool.InputMode);
        tool.OnMouseDown(new Point2D(2, 3), ToolMouseButton.Left, ctx);
        tool.OnMouseMove(new Point2D(3, 3), ctx);

        DynamicInputInfo? info = tool.GetDynamicInputInfo();
        Assert.NotNull(info);
        Assert.Equal(DynamicInputMode.CircleRadius, info!.Mode);
        Assert.Equal(1.0, info.PrimaryValue, 6);

        Assert.True(tool.TryCommitNumericInput(2.5, null, ctx));
        var circle = Assert.Single(doc.Entities.OfType<CircleEntity>());
        Assert.Equal(new Point2D(2, 3), circle.Center);
        Assert.Equal(2.5, circle.Radius, 6);
        Assert.False(tool.HasActiveOperation);
    }

    [Fact]
    public void CircleTool_DiameterMode_AndDKeyToggle_CommitsHalfValueAsRadius()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc);
        var tool = new CircleTool();

        // Pressing D before picking center must NOT swallow shortcut key.
        Assert.False(tool.OnKeyDown(Key.D, ctx));

        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseMove(new Point2D(1, 0), ctx);

        // Press D while active → Diameter mode
        Assert.True(tool.OnKeyDown(Key.D, ctx));
        Assert.Equal(CircleInputMode.Diameter, tool.InputMode);
        Assert.Equal("Prompt_Circle_Diameter", tool.StatusPromptKey);
        Assert.Equal(DynamicInputMode.CircleDiameter, tool.GetDynamicInputInfo()!.Mode);
        Assert.Equal(2.0, tool.GetDynamicInputInfo()!.PrimaryValue, 6);

        // Type diameter 5.0 → radius 2.5
        Assert.True(tool.TryCommitNumericInput(5.0, null, ctx));
        var circle = Assert.Single(doc.Entities.OfType<CircleEntity>());
        Assert.Equal(2.5, circle.Radius, 6);
        Assert.Equal(5.0, circle.Diameter, 6);

        // Toggle back via R key
        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        Assert.True(tool.OnKeyDown(Key.R, ctx));
        Assert.Equal(CircleInputMode.Radius, tool.InputMode);
    }

    [Fact]
    public void PolylineTool_DraftSnapPoints_SnapEngineSnapsToStartVertex()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc);
        var tool = new PolylineTool();

        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(4, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(4, 3), ToolMouseButton.Left, ctx);

        Assert.Contains(new Point2D(0, 0), tool.DraftSnapPoints);
        Assert.DoesNotContain(new Point2D(4, 3), tool.DraftSnapPoints);

        var options = new SnapOptions { IsObjectSnapEnabled = true, EnabledSnaps = SnapType.AllObjectSnaps };
        SnapResolution snap = SnapEngine.ResolvePoint(
            doc,
            new Point2D(0.08, -0.05),
            snapApertureWorld: 0.25,
            options,
            tool.BasePoint,
            excludeEntity: null,
            tool.DraftSnapPoints);

        Assert.NotNull(snap.ObjectSnap);
        Assert.Equal(SnapType.Endpoint, snap.ObjectSnap!.Value.Type);
        Assert.Equal(new Point2D(0, 0), snap.Point);
    }

    [Fact]
    public void PolylineTool_ClickingStartVertex_AutomaticallyClosesWithoutDuplicateVertex()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc, hitTolerance: 0.2);
        var tool = new PolylineTool();

        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(4, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(4, 3), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(0.05, 0.05), ToolMouseButton.Left, ctx);

        var poly = Assert.Single(doc.Entities.OfType<PolylineEntity>());
        Assert.True(poly.IsClosed);
        Assert.Equal(3, poly.Vertices.Count);
        Assert.Equal(6.0, poly.Area, 6);
        Assert.False(tool.HasActiveOperation);
    }

    [Fact]
    public void PolylineTool_NumericInputClosingLoop_AutomaticallyClosesPolyline()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc);
        var tool = new PolylineTool();

        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseMove(new Point2D(1, 0), ctx);
        Assert.True(tool.TryCommitNumericInput(4.0, null, ctx));

        tool.OnMouseMove(new Point2D(4, 1), ctx);
        Assert.True(tool.TryCommitNumericInput(3.0, null, ctx));

        tool.OnMouseMove(new Point2D(3, 3), ctx);
        Assert.True(tool.TryCommitNumericInput(4.0, null, ctx));

        tool.OnMouseMove(new Point2D(0, 2), ctx);
        Assert.True(tool.TryCommitNumericInput(3.0, null, ctx));

        var poly = Assert.Single(doc.Entities.OfType<PolylineEntity>());
        Assert.True(poly.IsClosed);
        Assert.Equal(4, poly.Vertices.Count);
        Assert.Equal(12.0, poly.Area, 6);
    }

    [Fact]
    public void PolylineTool_Backspace_RemovesLastVertex()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc);
        var tool = new PolylineTool();

        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(4, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseDown(new Point2D(4, 3), ToolMouseButton.Left, ctx);
        Assert.Equal(3, tool.VertexCount);

        Assert.True(tool.OnKeyDown(Key.Back, ctx));
        Assert.Equal(2, tool.VertexCount);
        Assert.Equal(new Point2D(4, 0), tool.BasePoint);
    }

    [Fact]
    public void ArcTool_CenterStartEnd_AcceptsNumericRadiusAndNumericAngle()
    {
        var doc = CadDocument.CreateDefault();
        var ctx = CreateContext(doc);
        var tool = new ArcTool();

        tool.OnMouseDown(new Point2D(0, 0), ToolMouseButton.Left, ctx);
        tool.OnMouseMove(new Point2D(2, 0), ctx);

        // Stage 1: type radius 0.90 m (door swing)
        Assert.Equal(DynamicInputMode.CircleRadius, tool.GetDynamicInputInfo()!.Mode);
        Assert.True(tool.TryCommitNumericInput(0.90, null, ctx));

        // Stage 2: type sweep angle 90°
        tool.OnMouseMove(new Point2D(0, 1), ctx);
        Assert.Equal(DynamicInputMode.Angle, tool.GetDynamicInputInfo()!.Mode);
        Assert.True(tool.TryCommitNumericInput(90.0, null, ctx));

        var arc = Assert.Single(doc.Entities.OfType<ArcEntity>());
        Assert.Equal(0.90, arc.Radius, 6);
        Assert.Equal(Math.PI * 0.5, arc.SweepAngle, 6);
        Assert.Equal(0.0, arc.StartAngle, 6);
    }

    [Theory]
    [InlineData("٢٫٥", DynamicInputMode.CircleRadius, 2.5, null)]
    [InlineData("٤٫٢٠", DynamicInputMode.CircleDiameter, 4.20, null)]
    [InlineData("٤.٢٠,٣.٥٠", DynamicInputMode.WidthAndHeight, 4.20, 3.50)]
    [InlineData("٩٠", DynamicInputMode.Angle, 90.0, null)]
    [InlineData("۱٫۷۵", DynamicInputMode.Length, 1.75, null)]
    public void DynamicInputParser_ArabicIndicDigitsAndDecimalSeparator_ParsesCorrectly(
        string raw,
        DynamicInputMode mode,
        double expectedPrimary,
        double? expectedSecondary)
    {
        Assert.True(DynamicInputParser.TryParse(raw, mode, out double primary, out double? secondary));
        Assert.Equal(expectedPrimary, primary, 6);
        Assert.Equal(expectedSecondary, secondary);
    }
}
