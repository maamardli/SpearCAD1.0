using System.Windows.Input;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Mirror tool: select entities → pick two points defining the mirror axis
/// → choose Keep or Erase source entities.
/// </summary>
public sealed class MirrorTool : IDrawingTool
{
    private Point2D? _axisStart;
    private Point2D? _hoverPoint;
    private List<CadEntity> _targets = [];
    private List<CadEntity> _previews = [];

    public string ToolId => "Mirror";
    public string NameKey => "Tool_Mirror";
    public string StatusPromptKey => _axisStart is null ? "Prompt_Mirror_First" : "Prompt_Mirror_Second";

    public Point2D? BasePoint => _axisStart;
    public bool HasActiveOperation => _axisStart is not null;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _axisStart is Point2D a && _hoverPoint is Point2D b ? [(a, b)] : [];

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (_axisStart is null)
        {
            List<CadEntity> targets = ModifyToolHelper.ResolveOrPickTargets(worldPoint, context);
            if (targets.Count == 0)
            {
                return;
            }

            _targets = targets;
            _axisStart = worldPoint;
            _hoverPoint = worldPoint;
            _previews = [.. _targets.Select(e => e.Clone())];
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (_axisStart.Value.DistanceTo(worldPoint) <= 1e-6)
        {
            return;
        }

        bool? eraseSource = context.ConfirmMirrorEraseSource is not null
            ? context.ConfirmMirrorEraseSource()
            : false;

        if (eraseSource is null)
        {
            Cancel(context);
            return;
        }

        Point2D axisStart = _axisStart.Value;
        ICommandAction cmd = GeometryTransformEngine.CreateTransformCommand(
            context.Document,
            _targets,
            e => GeometryTransformEngine.Mirror(e, axisStart, worldPoint),
            keepOriginals: !eraseSource.Value,
            "Mirror");

        context.ExecuteCommand(cmd);
        context.NotifyEntityModified();

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_axisStart is null || _targets.Count == 0)
        {
            return;
        }

        _hoverPoint = worldPoint;
        if (_axisStart.Value.DistanceTo(worldPoint) > 1e-6)
        {
            Point2D axisStart = _axisStart.Value;
            _previews = _targets.Select(e => GeometryTransformEngine.Mirror(e, axisStart, worldPoint)).ToList();
        }
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _axisStart is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void Reset()
    {
        _axisStart = null;
        _hoverPoint = null;
        _targets.Clear();
        _previews.Clear();
    }
}
