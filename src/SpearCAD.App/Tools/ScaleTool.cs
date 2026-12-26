using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive uniform Scale (Échelle) tool: select entities → pick base point →
/// drag to scale visually with live preview or type exact scale factor via Dynamic Input.
/// </summary>
public sealed class ScaleTool : IDrawingTool
{
    private Point2D? _basePoint;
    private Point2D? _hoverPoint;
    private double _referenceDistance = 1.0;
    private double _currentFactor = 1.0;
    private List<CadEntity> _targets = [];
    private List<CadEntity> _previews = [];

    public string ToolId => "Scale";
    public string NameKey => "Tool_Scale";
    public string StatusPromptKey => _basePoint is null ? "Prompt_Scale_Base" : "Prompt_Scale_Factor";
    public Point2D? BasePoint => _basePoint;
    public bool HasActiveOperation => _basePoint is not null;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _basePoint is Point2D bp && _hoverPoint is Point2D hp ? [(bp, hp)] : [];

    public DynamicInputInfo? GetDynamicInputInfo() =>
        _basePoint is not null
            ? new DynamicInputInfo(DynamicInputMode.ScaleFactor, _currentFactor)
            : null;

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_basePoint is not Point2D bp || _targets.Count == 0 || !double.IsFinite(primaryValue) || primaryValue <= 1e-4)
        {
            return false;
        }

        CommitScale(bp, primaryValue, context);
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
            _referenceDistance = ComputeReferenceDistance(targets);
            _currentFactor = 1.0;
            UpdatePreviews(worldPoint, 1.0);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        double factor = ComputeFactorFromCursor(_basePoint.Value, worldPoint);
        CommitScale(_basePoint.Value, factor, context);
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_basePoint is null || _targets.Count == 0)
        {
            return;
        }

        _hoverPoint = worldPoint;
        _currentFactor = ComputeFactorFromCursor(_basePoint.Value, worldPoint);
        UpdatePreviews(_basePoint.Value, _currentFactor);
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

    private void CommitScale(Point2D basePoint, double factor, ToolContext context)
    {
        if (Math.Abs(factor - 1.0) > 1e-6 && _targets.Count > 0)
        {
            ICommandAction cmd = GeometryTransformEngine.CreateTransformCommand(
                context.Document,
                _targets,
                e => GeometryTransformEngine.Scale(e, basePoint, factor),
                keepOriginals: false,
                "Scale");
            context.ExecuteCommand(cmd);
            context.NotifyEntityModified();
        }

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private double ComputeFactorFromCursor(Point2D basePoint, Point2D cursor)
    {
        double dist = basePoint.DistanceTo(cursor);
        if (dist <= 1e-6)
        {
            return 1.0;
        }

        return Math.Clamp(dist / _referenceDistance, 0.05, 50.0);
    }

    private static double ComputeReferenceDistance(IReadOnlyList<CadEntity> targets)
    {
        BoundingBox2D combined = BoundingBox2D.Empty;
        foreach (CadEntity entity in targets)
        {
            BoundingBox2D box = entity.GetBoundingBox();
            if (!box.IsEmpty)
            {
                combined = combined.Union(box);
            }
        }

        if (combined.IsEmpty)
        {
            return 1.0;
        }

        double diag = Math.Sqrt(combined.Width * combined.Width + combined.Height * combined.Height);
        return Math.Max(0.25, diag * 0.5);
    }

    private void UpdatePreviews(Point2D basePoint, double factor)
    {
        _previews = _targets.Select(e => GeometryTransformEngine.Scale(e, basePoint, factor)).ToList();
    }

    private void Reset()
    {
        _basePoint = null;
        _hoverPoint = null;
        _referenceDistance = 1.0;
        _currentFactor = 1.0;
        _targets.Clear();
        _previews.Clear();
    }
}
