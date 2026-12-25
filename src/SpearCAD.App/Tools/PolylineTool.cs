using System.Windows.Input;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Multi-vertex polyline tool supporting chained numeric length input.
/// Left-click adds vertices; Right-click or Enter commits open; 'C' closes and commits; Esc cancels.
/// </summary>
public sealed class PolylineTool : IDrawingTool
{
    private readonly List<Point2D> _vertices = [];
    private Point2D? _hoverPoint;

    public string ToolId => "Polyline";
    public string NameKey => "Tool_Polyline";
    public string StatusPromptKey => _vertices.Count == 0 ? "Prompt_Poly_Start" : "Prompt_Poly_Next";
    public bool HasActiveOperation => _vertices.Count > 0;
    public Point2D? BasePoint => _vertices.Count > 0 ? _vertices[^1] : null;

    public CadEntity? PreviewEntity
    {
        get
        {
            if (_vertices.Count == 0)
            {
                return null;
            }

            List<Point2D> previewVerts = [.. _vertices];
            if (_hoverPoint is Point2D hover)
            {
                previewVerts.Add(hover);
            }

            return new PolylineEntity(previewVerts, isClosed: false);
        }
    }

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides => [];

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_vertices.Count > 0 && _hoverPoint is Point2D hover)
        {
            return new DynamicInputInfo(DynamicInputMode.Length, _vertices[^1].DistanceTo(hover));
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_vertices.Count == 0 || primaryValue <= 1e-6)
        {
            return false;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return false;
        }

        Point2D last = _vertices[^1];
        Vector2D dir = _hoverPoint is Point2D hover && (hover - last).Length > 1e-9
            ? (hover - last).Normalized()
            : Vector2D.UnitX;

        Point2D nextVertex = last + dir * primaryValue;
        _vertices.Add(nextVertex);
        _hoverPoint = nextVertex;
        context.NotifyPromptChanged();
        context.RequestRedraw();
        return true;
    }

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            FinishPolyline(isClosed: false, context);
            return;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        if (_vertices.Count == 0 || _vertices[^1].DistanceTo(worldPoint) > 1e-6)
        {
            _vertices.Add(worldPoint);
            _hoverPoint = worldPoint;
            context.NotifyPromptChanged();
            context.RequestRedraw();
        }
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_vertices.Count == 0)
        {
            return;
        }

        _hoverPoint = worldPoint;
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (_vertices.Count == 0)
        {
            return false;
        }

        switch (key)
        {
            case Key.Enter:
                FinishPolyline(isClosed: false, context);
                return true;
            case Key.C when _vertices.Count >= 3:
                FinishPolyline(isClosed: true, context);
                return true;
            case Key.Escape:
                Cancel(context);
                return true;
            default:
                return false;
        }
    }

    private void FinishPolyline(bool isClosed, ToolContext context)
    {
        if (_vertices.Count >= 2)
        {
            if (context.IsActiveLayerLocked())
            {
                context.NotifyLockedLayerBlocked();
                return;
            }

            var entity = new PolylineEntity(_vertices, isClosed && _vertices.Count >= 3)
            {
                LayerName = context.Document.ActiveLayerName
            };
            context.CommitEntity(entity);
        }

        _vertices.Clear();
        _hoverPoint = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void Cancel(ToolContext context)
    {
        _vertices.Clear();
        _hoverPoint = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }
}
