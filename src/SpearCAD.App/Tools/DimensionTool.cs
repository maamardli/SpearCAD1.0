using System.Windows.Input;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Three-click Linear / Aligned Dimension tool (Point 1 → Point 2 → Dimension line offset).
/// Supports Aligned, Horizontal, and Vertical modes (switchable via contextual bar or A / H / V keys).
/// </summary>
public sealed class DimensionTool : IDrawingTool
{
    private Point2D? _point1;
    private Point2D? _point2;
    private Point2D? _hoverPoint;
    private DimensionEntity? _preview;
    private DimensionMode _mode = DimensionMode.Aligned;

    public string ToolId => "Dimension";
    public string NameKey => "Tool_Dimension";

    public string StatusPromptKey => (_point1, _point2) switch
    {
        (null, _) => "Prompt_Dim_First",
        (_, null) => "Prompt_Dim_Second",
        _ => "Prompt_Dim_Offset"
    };

    public DimensionMode Mode
    {
        get => _mode;
        set
        {
            if (_mode != value)
            {
                _mode = value;
                UpdatePreview();
                ModeChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? ModeChanged;

    public Point2D? BasePoint => _point2 ?? _point1;
    public CadEntity? PreviewEntity => _preview;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _point1 is Point2D p1 && _point2 is null && _hoverPoint is Point2D hp
            ? [(p1, hp)]
            : [];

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

        if (_point1 is null)
        {
            _point1 = worldPoint;
            _hoverPoint = worldPoint;
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (_point2 is null)
        {
            if (_point1.Value.DistanceTo(worldPoint) <= 1e-6)
            {
                return;
            }

            _point2 = worldPoint;
            _hoverPoint = worldPoint;
            UpdatePreview();
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        var dim = new DimensionEntity(_point1.Value, _point2.Value, worldPoint, _mode)
        {
            LayerName = context.Document.ActiveLayerName
        };

        if (dim.MeasuredDistance > 1e-6)
        {
            context.CommitEntity(dim);
        }

        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_point1 is null)
        {
            return;
        }

        _hoverPoint = worldPoint;
        UpdatePreview();
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        switch (key)
        {
            case Key.A:
                Mode = DimensionMode.Aligned;
                context.RequestRedraw();
                return true;
            case Key.H:
                Mode = DimensionMode.Horizontal;
                context.RequestRedraw();
                return true;
            case Key.V:
                Mode = DimensionMode.Vertical;
                context.RequestRedraw();
                return true;
            case Key.Escape when _point1 is not null:
                Cancel(context);
                return true;
            default:
                return false;
        }
    }

    public void Cancel(ToolContext context)
    {
        Reset();
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void UpdatePreview()
    {
        if (_point1 is Point2D p1 && _point2 is Point2D p2 && _hoverPoint is Point2D hp)
        {
            _preview = new DimensionEntity(p1, p2, hp, _mode);
        }
        else
        {
            _preview = null;
        }
    }

    private void Reset()
    {
        _point1 = null;
        _point2 = null;
        _hoverPoint = null;
        _preview = null;
    }
}
