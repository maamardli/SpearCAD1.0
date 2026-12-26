using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Rotate tool: select entities → pick center → click reference angle or type degrees (+ / -).
/// </summary>
public sealed class RotateTool : IDrawingTool
{
    private Point2D? _center;
    private Point2D? _hoverPoint;
    private List<CadEntity> _targets = [];
    private List<CadEntity> _previews = [];

    public string ToolId => "Rotate";
    public string NameKey => "Tool_Rotate";
    public string StatusPromptKey => _center is null ? "Prompt_Rotate_Center" : "Prompt_Rotate_Angle";

    public Point2D? BasePoint => _center;
    public bool HasActiveOperation => _center is not null;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _center is Point2D c && _hoverPoint is Point2D hp ? [(c, hp)] : [];

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_center is Point2D c && _hoverPoint is Point2D hp)
        {
            double angleDeg = GeometryMath.RadiansToDegrees(CurrentAngleRadians(c, hp));
            return new DynamicInputInfo(DynamicInputMode.Angle, angleDeg);
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_center is not Point2D c || _targets.Count == 0)
        {
            return false;
        }

        double radians = GeometryMath.DegreesToRadians(primaryValue);
        CommitRotation(c, radians, context);
        return true;
    }

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            Cancel(context);
            return;
        }

        if (_center is null)
        {
            List<CadEntity> targets = ModifyToolHelper.ResolveOrPickTargets(worldPoint, context);
            if (targets.Count == 0)
            {
                return;
            }

            _targets = targets;
            _center = worldPoint;
            _hoverPoint = worldPoint;
            UpdatePreviews(worldPoint, 0.0);
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        double angleRad = CurrentAngleRadians(_center.Value, worldPoint);
        CommitRotation(_center.Value, angleRad, context);
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_center is null || _targets.Count == 0)
        {
            return;
        }

        _hoverPoint = worldPoint;
        double angleRad = CurrentAngleRadians(_center.Value, worldPoint);
        UpdatePreviews(_center.Value, angleRad);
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
        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void CommitRotation(Point2D center, double angleRadians, ToolContext context)
    {
        if (Math.Abs(angleRadians) > 1e-9 && _targets.Count > 0)
        {
            ICommandAction cmd = GeometryTransformEngine.CreateTransformCommand(
                context.Document,
                _targets,
                e => GeometryTransformEngine.Rotate(e, center, angleRadians),
                keepOriginals: false,
                "Rotate");
            context.ExecuteCommand(cmd);
            context.NotifyEntityModified();
        }

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void UpdatePreviews(Point2D center, double angleRadians)
    {
        _previews = _targets.Select(e => GeometryTransformEngine.Rotate(e, center, angleRadians)).ToList();
    }

    private static double CurrentAngleRadians(Point2D center, Point2D hover)
    {
        Vector2D v = hover - center;
        return v.Length > 1e-9 ? v.Angle : 0.0;
    }

    private void Reset()
    {
        _center = null;
        _hoverPoint = null;
        _targets.Clear();
        _previews.Clear();
    }
}
