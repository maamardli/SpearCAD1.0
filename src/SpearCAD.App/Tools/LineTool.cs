using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Two-click straight line tool with dashed rubber-band preview and numeric length input.
/// </summary>
public sealed class LineTool : IDrawingTool
{
    private Point2D? _startPoint;
    private Point2D? _hoverPoint;
    private LineEntity? _preview;

    public string ToolId => "Line";
    public string NameKey => "Tool_Line";
    public string StatusPromptKey => _startPoint is null ? "Prompt_Line_Start" : "Prompt_Line_End";
    public bool HasActiveOperation => _startPoint is not null;
    public Point2D? BasePoint => _startPoint;
    public CadEntity? PreviewEntity => _preview;
    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides => [];

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_startPoint is Point2D start && _hoverPoint is Point2D hover)
        {
            return new DynamicInputInfo(DynamicInputMode.Length, start.DistanceTo(hover));
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_startPoint is not Point2D start || primaryValue <= 1e-6)
        {
            return false;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return false;
        }

        Vector2D dir = _hoverPoint is Point2D hover && (hover - start).Length > 1e-9
            ? (hover - start).Normalized()
            : Vector2D.UnitX;

        Point2D endPoint = start + dir * primaryValue;
        var entity = new LineEntity(start, endPoint)
        {
            LayerName = context.Document.ActiveLayerName
        };
        context.CommitEntity(entity);

        _startPoint = null;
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

        if (_startPoint is null)
        {
            _startPoint = worldPoint;
            _hoverPoint = worldPoint;
            _preview = new LineEntity(worldPoint, worldPoint);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (_startPoint.Value.DistanceTo(worldPoint) > 1e-6)
        {
            var entity = new LineEntity(_startPoint.Value, worldPoint)
            {
                LayerName = context.Document.ActiveLayerName
            };
            context.CommitEntity(entity);
        }

        _startPoint = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_startPoint is null)
        {
            return;
        }

        _hoverPoint = worldPoint;
        _preview = new LineEntity(_startPoint.Value, worldPoint);
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _startPoint is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _startPoint = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }
}
