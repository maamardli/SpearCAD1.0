using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Array (Réseau) tool supporting both Rectangular (rows × columns)
/// and Polar (count / total angle around picked center) arrays with live preview.
/// </summary>
public sealed class ArrayTool : IDrawingTool
{
    private bool _isPolar;
    private int _rows = 2;
    private int _columns = 3;
    private double _rowSpacing = 1.0;
    private double _columnSpacing = 1.0;
    private int _polarCount = 6;
    private double _polarTotalAngle = 360.0;
    private bool _rotateItems = true;
    private Point2D? _hoverCenter;
    private List<CadEntity> _cachedSelection = [];
    private List<CadEntity> _previews = [];

    public string ToolId => "Array";
    public string NameKey => "Tool_Array";

    public string StatusPromptKey => _isPolar
        ? "Prompt_Array_PolarCenter"
        : "Prompt_Array_Rect";

    public bool UseSnapping => _isPolar;
    public bool HasActiveOperation => _previews.Count > 0;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public bool IsPolar
    {
        get => _isPolar;
        set
        {
            if (_isPolar != value)
            {
                _isPolar = value;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public int Rows
    {
        get => _rows;
        set
        {
            int clamped = Math.Clamp(value, 1, 50);
            if (_rows != clamped)
            {
                _rows = clamped;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public int Columns
    {
        get => _columns;
        set
        {
            int clamped = Math.Clamp(value, 1, 50);
            if (_columns != clamped)
            {
                _columns = clamped;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public double RowSpacing
    {
        get => _rowSpacing;
        set
        {
            if (double.IsFinite(value) && Math.Abs(_rowSpacing - value) > 1e-9)
            {
                _rowSpacing = value;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public double ColumnSpacing
    {
        get => _columnSpacing;
        set
        {
            if (double.IsFinite(value) && Math.Abs(_columnSpacing - value) > 1e-9)
            {
                _columnSpacing = value;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public int PolarCount
    {
        get => _polarCount;
        set
        {
            int clamped = Math.Clamp(value, 2, ArrayEngine.MaxArrayItems);
            if (_polarCount != clamped)
            {
                _polarCount = clamped;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public double PolarTotalAngle
    {
        get => _polarTotalAngle;
        set
        {
            if (double.IsFinite(value) && Math.Abs(value) > 1e-6 && Math.Abs(_polarTotalAngle - value) > 1e-9)
            {
                _polarTotalAngle = Math.Clamp(value, -360.0, 360.0);
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool RotateItems
    {
        get => _rotateItems;
        set
        {
            if (_rotateItems != value)
            {
                _rotateItems = value;
                RebuildPreview();
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? OptionsChanged;

    public void SyncSelection(IReadOnlyList<CadEntity> selection)
    {
        _cachedSelection = [.. selection];
        RebuildPreview();
    }

    public bool ApplyRectangular(ToolContext context)
    {
        List<CadEntity> targets = ModifyToolHelper.GetUnlockedSelection(context);
        if (targets.Count == 0 || (long)_rows * _columns < 2 || (long)_rows * _columns > ArrayEngine.MaxArrayItems)
        {
            return false;
        }

        ICommandAction cmd = ArrayEngine.CreateRectangularArrayCommand(
            context.Document,
            targets,
            _rows,
            _columns,
            _rowSpacing,
            _columnSpacing,
            "Array");
        context.ExecuteCommand(cmd);
        context.NotifyEntityModified();
        _cachedSelection = [.. targets];
        RebuildPreview();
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

        if (button != ToolMouseButton.Left)
        {
            return;
        }

        List<CadEntity> targets = ModifyToolHelper.ResolveOrPickTargets(worldPoint, context);
        if (targets.Count == 0)
        {
            return;
        }

        _cachedSelection = targets;

        if (!_isPolar)
        {
            // If user already had selection and clicked canvas in Rect mode, apply immediately;
            // otherwise the first click picked the entity and shows the live preview.
            if (context.SelectedEntities.Count > 0 && _previews.Count > 0)
            {
                ApplyRectangular(context);
            }
            else
            {
                RebuildPreview();
                context.RequestRedraw();
            }
            return;
        }

        if (_polarCount >= 2 && Math.Abs(_polarTotalAngle) > 1e-6)
        {
            ICommandAction cmd = ArrayEngine.CreatePolarArrayCommand(
                context.Document,
                targets,
                worldPoint,
                _polarCount,
                _polarTotalAngle,
                _rotateItems,
                "Array");
            context.ExecuteCommand(cmd);
            context.NotifyEntityModified();
            _previews.Clear();
            _hoverCenter = null;
            context.RequestRedraw();
        }
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        List<CadEntity> unlocked = ModifyToolHelper.GetUnlockedSelection(context);
        _cachedSelection = unlocked;
        if (unlocked.Count == 0)
        {
            _previews.Clear();
            return;
        }

        if (_isPolar)
        {
            _hoverCenter = worldPoint;
            RebuildPreview();
            context.RequestRedraw();
        }
        else if (_previews.Count == 0)
        {
            RebuildPreview();
            context.RequestRedraw();
        }
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && (_previews.Count > 0 || _hoverCenter is not null))
        {
            Cancel(context);
            return true;
        }

        if (key == Key.Enter && !_isPolar && ApplyRectangular(context))
        {
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _hoverCenter = null;
        _previews.Clear();
        context.RequestRedraw();
    }

    private void RebuildPreview()
    {
        if (_cachedSelection.Count == 0)
        {
            _previews.Clear();
            return;
        }

        if (_isPolar)
        {
            _previews = _hoverCenter is Point2D center
                ? [.. ArrayEngine.BuildPolarPreview(_cachedSelection, center, _polarCount, _polarTotalAngle, _rotateItems)]
                : [];
        }
        else
        {
            _previews = [.. ArrayEngine.BuildRectangularPreview(_cachedSelection, _rows, _columns, _rowSpacing, _columnSpacing)];
        }
    }
}
