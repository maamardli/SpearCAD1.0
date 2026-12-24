using System.Windows.Input;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Extend tool (Prolonger / تمديد): hover previews the green dashed extension segment
/// to the closest visible boundary, and clicking commits a reversible endpoint update.
/// </summary>
public sealed class ExtendTool : IDrawingTool
{
    private ExtendResult? _hoverExtend;

    public string ToolId => "Extend";
    public string NameKey => "Tool_Extend";
    public string StatusPromptKey => "Prompt_Extend";
    public bool UseSnapping => false;

    public (Point2D Start, Point2D End)? HighlightedExtendSegment =>
        _hoverExtend is ExtendResult ext ? (ext.OriginalEndpoint, ext.NewEndpoint) : null;

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (button != ToolMouseButton.Left)
        {
            return;
        }

        if (ExtendEngine.TryExtend(context.Document, worldPoint, context.WorldHitTolerance, out ExtendResult? result) &&
            result is not null)
        {
            var before = (LineEntity)result.TargetLine.Clone();
            var after = (LineEntity)result.TargetLine.Clone();
            if (result.ExtendEnd)
            {
                after.End = result.NewEndpoint;
            }
            else
            {
                after.Start = result.NewEndpoint;
            }

            context.ExecuteCommand(new UpdateEntitiesCommand(
                [new EntityStateChange(result.TargetLine, before, after)],
                "Extend"));

            context.ClearSelection();
            context.NotifyEntityModified();
            _hoverExtend = null;
            context.RequestRedraw();
        }
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        ExtendEngine.TryExtend(context.Document, worldPoint, context.WorldHitTolerance, out _hoverExtend);
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _hoverExtend is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _hoverExtend = null;
        context.RequestRedraw();
    }
}
