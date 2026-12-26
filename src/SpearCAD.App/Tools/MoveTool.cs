using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Move tool: select entities → pick base point → pick target point
/// (with OSNAP, Ortho, and numeric displacement input).
/// </summary>
public sealed class MoveTool : IDrawingTool
{
    private Point2D? _basePoint;
    private Point2D? _hoverPoint;
    private List<CadEntity> _targets = [];
    private List<CadEntity> _previews = [];

    public string ToolId => "Move";
    public string NameKey => "Tool_Move";

    public string StatusPromptKey => _basePoint is null
        ? "Prompt_Move_Base"
        : "Prompt_Move_Target";

    public Point2D? BasePoint => _basePoint;
    public bool HasActiveOperation => _basePoint is not null;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _basePoint is Point2D bp && _hoverPoint is Point2D hp ? [(bp, hp)] : [];

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_basePoint is Point2D bp && _hoverPoint is Point2D hp)
        {
            return new DynamicInputInfo(DynamicInputMode.Length, bp.DistanceTo(hp));
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_basePoint is not Point2D bp || _targets.Count == 0 || primaryValue <= 1e-6)
        {
            return false;
        }

        Vector2D dir = _hoverPoint is Point2D hp && (hp - bp).Length > 1e-9
            ? (hp - bp).Normalized()
            : Vector2D.UnitX;

        CommitMove(dir * primaryValue, context);
        return true;
    }

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (_basePoint is null)
        {
            List<CadEntity> targets = ModifyToolHelper.ResolveOrPickTargets(worldPoint, context);
            if (targets.Count == 0)
            {
                return;
            }

            _targets = targets;
            _basePoint = worldPoint;
            _hoverPoint = worldPoint;
            UpdatePreviews(Vector2D.Zero);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        Vector2D delta = worldPoint - _basePoint.Value;
        CommitMove(delta, context);
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_basePoint is null || _targets.Count == 0)
        {
            return;
        }

        _hoverPoint = worldPoint;
        UpdatePreviews(worldPoint - _basePoint.Value);
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _basePoint is not null)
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

    private void CommitMove(Vector2D delta, ToolContext context)
    {
        if (delta.Length > 1e-9 && _targets.Count > 0)
        {
            ICommandAction cmd = GeometryTransformEngine.CreateTransformCommand(
                context.Document,
                _targets,
                e => GeometryTransformEngine.Translate(e, delta),
                keepOriginals: false,
                "Move");
            context.ExecuteCommand(cmd);
            context.NotifyEntityModified();
        }

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void UpdatePreviews(Vector2D delta)
    {
        _previews = _targets.Select(e => GeometryTransformEngine.Translate(e, delta)).ToList();
    }

    private void Reset()
    {
        _basePoint = null;
        _hoverPoint = null;
        _targets.Clear();
        _previews.Clear();
    }
}
