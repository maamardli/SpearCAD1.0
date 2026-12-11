using System.Windows.Input;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Trim tool: hover highlights the exact cut segment in red, and clicking splits
/// Lines, Rectangles, or Polylines (auto-converting multi-segment shapes into LineEntities) to create door/window openings.
/// </summary>
public sealed class TrimTool : IDrawingTool
{
    private TrimResult? _hoverTrim;

    public string ToolId => "Trim";
    public string NameKey => "Tool_Trim";
    public string StatusPromptKey => "Prompt_Trim";
    public bool UseSnapping => false;

    public (Point2D Start, Point2D End)? HighlightedCutSegment =>
        _hoverTrim is TrimResult t ? (t.CutStart, t.CutEnd) : null;

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (TrimEngine.TryTrim(context.Document, worldPoint, context.WorldHitTolerance, out TrimResult? result) &&
            result is not null)
        {
            context.ExecuteCommand(new ReplaceEntitiesCommand(
                context.Document,
                [result.TargetEntity],
                result.ReplacementEntities,
                "Trim"));

            context.ClearSelection();
            context.NotifyEntityModified();
            _hoverTrim = null;
            context.RequestRedraw();
        }
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        TrimEngine.TryTrim(context.Document, worldPoint, context.WorldHitTolerance, out _hoverTrim);
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _hoverTrim is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _hoverTrim = null;
        context.RequestRedraw();
    }
}
