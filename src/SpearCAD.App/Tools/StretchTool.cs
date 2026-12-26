using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Selection;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive vertex-level Stretch (Étirer) tool:
/// 1) Click two opposite corners to draw a green Crossing window,
/// 2) Pick base point,
/// 3) Pick target point (or type displacement distance) with live preview.
/// </summary>
public sealed class StretchTool : IDrawingTool
{
    private enum Stage
    {
        PickWindow1,
        PickWindow2,
        PickBase,
        PickTarget
    }

    private Stage _stage = Stage.PickWindow1;
    private Point2D _windowCorner1;
    private Point2D _windowCorner2;
    private BoundingBox2D _crossingBox = BoundingBox2D.Empty;
    private Point2D _basePoint;
    private Point2D _hoverPoint;
    private List<CadEntity> _candidates = [];
    private List<CadEntity> _previews = [];

    public string ToolId => "Stretch";
    public string NameKey => "Tool_Stretch";

    public string StatusPromptKey => _stage switch
    {
        Stage.PickWindow1 => "Prompt_Stretch_Window1",
        Stage.PickWindow2 => "Prompt_Stretch_Window2",
        Stage.PickBase => "Prompt_Stretch_Base",
        _ => "Prompt_Stretch_Target"
    };

    public bool UseSnapping => _stage is Stage.PickBase or Stage.PickTarget;
    public bool HasActiveOperation => _stage != Stage.PickWindow1;
    public Point2D? BasePoint => _stage == Stage.PickTarget ? _basePoint : null;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public SelectionMarquee? ActiveMarquee =>
        _stage == Stage.PickWindow2
            ? new SelectionMarquee(_windowCorner1, _windowCorner2, SelectionMode.Crossing)
            : null;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _stage == Stage.PickTarget ? [(_basePoint, _hoverPoint)] : [];

    public DynamicInputInfo? GetDynamicInputInfo() =>
        _stage == Stage.PickTarget
            ? new DynamicInputInfo(DynamicInputMode.Length, _basePoint.DistanceTo(_hoverPoint))
            : null;

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_stage != Stage.PickTarget || _candidates.Count == 0 || primaryValue <= 1e-6)
        {
            return false;
        }

        Vector2D dir = (_hoverPoint - _basePoint).Length > 1e-9
            ? (_hoverPoint - _basePoint).Normalized()
            : Vector2D.UnitX;

        CommitStretch(dir * primaryValue, context);
        return true;
    }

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

        switch (_stage)
        {
            case Stage.PickWindow1:
                _windowCorner1 = worldPoint;
                _windowCorner2 = worldPoint;
                _stage = Stage.PickWindow2;
                context.NotifyPromptChanged();
                context.RequestRedraw();
                break;

            case Stage.PickWindow2:
                _windowCorner2 = worldPoint;
                _crossingBox = BoundingBox2D.FromPoints(_windowCorner1, _windowCorner2);
                _candidates = [.. StretchEngine.FindCrossingCandidates(context.Document, _crossingBox)];
                if (_candidates.Count == 0)
                {
                    Reset();
                }
                else
                {
                    context.SetSelection(_candidates);
                    _stage = Stage.PickBase;
                }

                context.NotifyPromptChanged();
                context.RequestRedraw();
                break;

            case Stage.PickBase:
                _basePoint = worldPoint;
                _hoverPoint = worldPoint;
                _stage = Stage.PickTarget;
                _previews.Clear();
                context.NotifyPromptChanged();
                context.RequestRedraw();
                break;

            case Stage.PickTarget:
                CommitStretch(worldPoint - _basePoint, context);
                break;
        }
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        switch (_stage)
        {
            case Stage.PickWindow2:
                _windowCorner2 = worldPoint;
                context.RequestRedraw();
                break;

            case Stage.PickTarget:
                _hoverPoint = worldPoint;
                _previews = [.. StretchEngine.BuildPreviewEntities(
                    context.Document,
                    _candidates,
                    _crossingBox,
                    worldPoint - _basePoint)];
                context.RequestRedraw();
                break;
        }
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _stage != Stage.PickWindow1)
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

    private void CommitStretch(Vector2D delta, ToolContext context)
    {
        ICommandAction? cmd = StretchEngine.CreateStretchCommand(
            context.Document,
            _candidates,
            _crossingBox,
            delta,
            "Stretch");

        if (cmd is not null)
        {
            context.ExecuteCommand(cmd);
            context.NotifyEntityModified();
        }

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void Reset()
    {
        _stage = Stage.PickWindow1;
        _crossingBox = BoundingBox2D.Empty;
        _candidates.Clear();
        _previews.Clear();
    }
}
