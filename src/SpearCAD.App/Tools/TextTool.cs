using System.Windows.Input;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Single-click multilingual Text annotation tool supporting Arabic (HarfBuzz), French, and English labels.
/// </summary>
public sealed class TextTool : IDrawingTool
{
    public string ToolId => "Text";
    public string NameKey => "Tool_Text";
    public string StatusPromptKey => "Prompt_Text_Insert";

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button != ToolMouseButton.Left)
        {
            return;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        TextDialogInput? input = context.PromptTextInput?.Invoke(null);
        if (input is null || string.IsNullOrWhiteSpace(input.Content))
        {
            return;
        }

        double? measuredWidth = context.MeasureTextWorldWidth?.Invoke(input.Content, input.TextHeight);
        var entity = new TextEntity(
            worldPoint,
            input.Content,
            input.TextHeight,
            GeometryMath.DegreesToRadians(input.RotationDegrees),
            input.Alignment)
        {
            LayerName = context.Document.ActiveLayerName,
            MeasuredWidthWorld = measuredWidth
        };

        context.CommitEntity(entity);
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context) => false;

    public void Cancel(ToolContext context)
    {
    }
}
