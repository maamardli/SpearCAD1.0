using System.Windows.Input;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Two-click center-and-radius circle tool with live dashed circle and radius guide line.
/// </summary>
public sealed class CircleTool : IDrawingTool
{
    private Point2D? _center;
    private Point2D? _hoverPoint;
    private CircleEntity? _preview;

    public string ToolId => "Circle";
    public string NameKey => "Tool_Circle";
    public string StatusPromptKey => _center is null ? "Prompt_Circle_Center" : "Prompt_Circle_Radius";
    public bool HasActiveOperation => _center is not null;
    public Point2D? BasePoint => _center;
    public CadEntity? PreviewEntity => _preview;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _center is Point2D c && _hoverPoint is Point2D p ? [(c, p)] : [];

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        if (_center is null)
        {
            _center = worldPoint;
            _hoverPoint = worldPoint;
            _preview = new CircleEntity(worldPoint, 0.0);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        double radius = _center.Value.DistanceTo(worldPoint);
        if (radius > 1e-6)
        {
            var entity = new CircleEntity(_center.Value, radius)
            {
                LayerName = context.Document.ActiveLayerName
            };
            context.CommitEntity(entity);
        }

        _center = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_center is null)
        {
            return;
        }

        _hoverPoint = worldPoint;
        _preview = new CircleEntity(_center.Value, _center.Value.DistanceTo(worldPoint));
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _center is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _center = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }
}
