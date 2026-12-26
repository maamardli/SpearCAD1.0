using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

public enum CircleInputMode
{
    Radius,
    Diameter
}

/// <summary>
/// Two-click center-and-radius (or diameter) circle tool with live dashed preview,
/// numeric dynamic input (R / Ø), and AutoCAD-style D/R mode switching while drawing.
/// </summary>
public sealed class CircleTool : IDrawingTool
{
    private CircleInputMode _inputMode = CircleInputMode.Radius;
    private Point2D? _center;
    private Point2D? _hoverPoint;
    private CircleEntity? _preview;

    public string ToolId => "Circle";
    public string NameKey => "Tool_Circle";

    public CircleInputMode InputMode
    {
        get => _inputMode;
        set
        {
            if (_inputMode != value)
            {
                _inputMode = value;
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? OptionsChanged;

    public string StatusPromptKey => _center is null
        ? "Prompt_Circle_Center"
        : _inputMode == CircleInputMode.Diameter
            ? "Prompt_Circle_Diameter"
            : "Prompt_Circle_Radius";

    public bool HasActiveOperation => _center is not null;
    public Point2D? BasePoint => _center;
    public CadEntity? PreviewEntity => _preview;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _center is Point2D c && _hoverPoint is Point2D p ? [(c, p)] : [];

    public DynamicInputInfo? GetDynamicInputInfo()
    {
        if (_center is Point2D c && _hoverPoint is Point2D hp)
        {
            double radius = c.DistanceTo(hp);
            return _inputMode == CircleInputMode.Diameter
                ? new DynamicInputInfo(DynamicInputMode.CircleDiameter, radius * 2.0)
                : new DynamicInputInfo(DynamicInputMode.CircleRadius, radius);
        }

        return null;
    }

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (_center is not Point2D c || !double.IsFinite(primaryValue) || primaryValue <= 1e-6)
        {
            return false;
        }

        if (context.IsActiveLayerLocked())
        {
            context.NotifyLockedLayerBlocked();
            return false;
        }

        double radius = _inputMode == CircleInputMode.Diameter
            ? primaryValue * 0.5
            : primaryValue;

        var entity = new CircleEntity(c, radius)
        {
            LayerName = context.Document.ActiveLayerName
        };
        context.CommitEntity(entity);

        _center = null;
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
        if (_center is null)
        {
            return false;
        }

        switch (key)
        {
            case Key.D:
                InputMode = CircleInputMode.Diameter;
                context.NotifyPromptChanged();
                context.RequestRedraw();
                return true;

            case Key.R:
                InputMode = CircleInputMode.Radius;
                context.NotifyPromptChanged();
                context.RequestRedraw();
                return true;

            case Key.Escape:
                Cancel(context);
                return true;

            default:
                return false;
        }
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
