using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Three-click Linear / Aligned Dimension tool (Point 1 → Point 2 → Dimension line offset).
/// Supports Aligned, Horizontal, and Vertical modes (A / H / V), clean unit-less formatting
/// (with optional "m" suffix), and rapid Continue / Chain mode (C).
/// </summary>
public sealed class DimensionTool : IDrawingTool
{
    private Point2D? _point1;
    private Point2D? _point2;
    private Point2D? _chainedDimLinePoint;
    private Point2D? _hoverPoint;
    private DimensionEntity? _preview;
    private DimensionMode _mode = DimensionMode.Aligned;
    private bool _showUnitSuffix;
    private bool _isChainMode;

    public string ToolId => "Dimension";
    public string NameKey => "Tool_Dimension";

    public string StatusPromptKey
    {
        get
        {
            if (_point1 is not null && _chainedDimLinePoint is not null)
            {
                return "Prompt_Dim_ChainNext";
            }

            return (_point1, _point2) switch
            {
                (null, _) => "Prompt_Dim_First",
                (_, null) => "Prompt_Dim_Second",
                _ => "Prompt_Dim_Offset"
            };
        }
    }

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
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool ShowUnitSuffix
    {
        get => _showUnitSuffix;
        set
        {
            if (_showUnitSuffix != value)
            {
                _showUnitSuffix = value;
                UpdatePreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool IsChainMode
    {
        get => _isChainMode;
        set
        {
            if (_isChainMode != value)
            {
                _isChainMode = value;
                if (!_isChainMode)
                {
                    _chainedDimLinePoint = null;
                }

                UpdatePreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? ModeChanged;
    public event EventHandler? OptionsChanged;

    public Point2D? BasePoint => _point2 ?? _point1;
    public bool HasActiveOperation => _point1 is not null || _point2 is not null || _chainedDimLinePoint is not null;
    public CadEntity? PreviewEntity => _preview;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        _point1 is Point2D p1 && _point2 is null && _chainedDimLinePoint is null && _hoverPoint is Point2D hp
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

        // Chained mode: single-click next extension point along the same alignment line.
        if (_isChainMode && _point1 is Point2D chainStart && _chainedDimLinePoint is Point2D chainDimLinePt)
        {
            if (worldPoint.DistanceTo(chainStart) <= 1e-6)
            {
                return;
            }

            var chainedDim = new DimensionEntity(chainStart, worldPoint, chainDimLinePt, _mode)
            {
                LayerName = context.Document.ActiveLayerName,
                ShowUnitSuffix = _showUnitSuffix
            };

            if (chainedDim.MeasuredDistance > 1e-6)
            {
                context.CommitEntity(chainedDim);
                _point1 = worldPoint;
                _chainedDimLinePoint = chainedDim.ComputeLayout().DimEnd;
                _hoverPoint = worldPoint;
                _preview = null;
                context.NotifyPromptChanged();
                context.RequestRedraw();
            }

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
            LayerName = context.Document.ActiveLayerName,
            ShowUnitSuffix = _showUnitSuffix
        };

        if (dim.MeasuredDistance > 1e-6)
        {
            context.CommitEntity(dim);

            if (_isChainMode)
            {
                _point1 = dim.Point2;
                _point2 = null;
                _chainedDimLinePoint = dim.ComputeLayout().DimEnd;
                _hoverPoint = dim.Point2;
                _preview = null;
                context.NotifyPromptChanged();
                context.RequestRedraw();
                return;
            }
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
            case Key.C:
                IsChainMode = !IsChainMode;
                context.NotifyPromptChanged();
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
        if (_point1 is Point2D p1 && _chainedDimLinePoint is Point2D chainPt && _hoverPoint is Point2D chainHover)
        {
            _preview = new DimensionEntity(p1, chainHover, chainPt, _mode)
            {
                ShowUnitSuffix = _showUnitSuffix
            };
        }
        else if (_point1 is Point2D start && _point2 is Point2D end && _hoverPoint is Point2D hp)
        {
            _preview = new DimensionEntity(start, end, hp, _mode)
            {
                ShowUnitSuffix = _showUnitSuffix
            };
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
        _chainedDimLinePoint = null;
        _hoverPoint = null;
        _preview = null;
    }
}
