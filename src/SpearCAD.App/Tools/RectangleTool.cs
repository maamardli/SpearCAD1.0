using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Two-click axis-aligned rectangle tool supporting live dynamic W × H input.
/// </summary>
public sealed class RectangleTool : IDrawingTool
{
    private Point2D? _firstCorner;
    private Point2D? _hoverPoint;
    private RectangleEntity? _preview;

    public string ToolId => "Rectangle";
    public string NameKey => "Tool_Rectangle";
    public string StatusPromptKey => _firstCorner is null ? "Prompt_Rect_First" : "Prompt_Rect_Second";
    public bool HasActiveOperation => _firstCorner is not null;
    public Point2D? BasePoint => _firstCorner;
    public CadEntity? PreviewEntity => _preview;
    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides => [];

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_firstCorner is Point2D corner && _hoverPoint is Point2D hover)
        {
            return new DynamicInputInfo(
                DynamicInputMode.WidthAndHeight,
                Math.Abs(hover.X - corner.X),
                Math.Abs(hover.Y - corner.Y));
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_firstCorner is not Point2D corner || primaryValue <= 1e-6)
        {
            return false;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return false;
        }

        double height = secondaryValue is > 1e-6 ? secondaryValue.Value : primaryValue;
        double signX = _hoverPoint is Point2D hpX && hpX.X < corner.X ? -1.0 : 1.0;
        double signY = _hoverPoint is Point2D hpY && hpY.Y < corner.Y ? -1.0 : 1.0;

        Point2D opposite = new(corner.X + signX * primaryValue, corner.Y + signY * height);
        RectangleEntity entity = RectangleEntity.FromOppositeCorners(corner, opposite);
        entity.LayerName = context.Document.ActiveLayerName;
        context.CommitEntity(entity);

        _firstCorner = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
        return true;
    }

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

        if (_firstCorner is null)
        {
            _firstCorner = worldPoint;
            _hoverPoint = worldPoint;
            _preview = RectangleEntity.FromOppositeCorners(worldPoint, worldPoint);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        RectangleEntity entity = RectangleEntity.FromOppositeCorners(_firstCorner.Value, worldPoint);
        if (entity.Width > 1e-6 && entity.Height > 1e-6)
        {
            entity.LayerName = context.Document.ActiveLayerName;
            context.CommitEntity(entity);
        }

        _firstCorner = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_firstCorner is null)
        {
            return;
        }

        _hoverPoint = worldPoint;
        _preview = RectangleEntity.FromOppositeCorners(_firstCorner.Value, worldPoint);
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _firstCorner is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _firstCorner = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }
}
