using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive Fillet (Raccord) tool: pick first line → hover second line for live preview
/// (supports R = 0 sharp corner cleanup) → click to commit an atomic Undo/Redo corner fillet.
/// </summary>
public sealed class FilletTool : IDrawingTool
{
    private double _radius = 0.20;
    private LineEntity? _firstLine;
    private Point2D _firstClick;
    private LineEntity? _hoveredSecondLine;
    private Point2D _hoveredSecondClick;
    private List<CadEntity> _previews = [];

    public string ToolId => "Fillet";
    public string NameKey => "Tool_Fillet";
    public string StatusPromptKey => _firstLine is null ? "Prompt_Fillet_First" : "Prompt_Fillet_Second";
    public bool UseSnapping => false;
    public bool HasActiveOperation => _firstLine is not null;
    public IReadOnlyList<CadEntity> PreviewEntities => _previews;

    public double Radius
    {
        get => _radius;
        set
        {
            double clamped = double.IsFinite(value) ? Math.Max(0.0, value) : 0.0;
            if (Math.Abs(_radius - clamped) > 1e-9)
            {
                _radius = clamped;
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? OptionsChanged;

    public DynamicInputInfo? GetDynamicInputInfo() =>
        new(DynamicInputMode.FilletRadius, _radius);

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (!double.IsFinite(primaryValue) || primaryValue < 0.0)
        {
            return false;
        }

        Radius = primaryValue;
        RefreshHoverPreview(context.Document);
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

        LineEntity? picked = PickLine(context.Document, worldPoint, context.WorldHitTolerance);
        if (picked is null)
        {
            return;
        }

        CadLayer layer = context.Document.GetEffectiveLayer(picked);
        if (layer.IsLocked)
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        if (_firstLine is null)
        {
            _firstLine = picked;
            _firstClick = worldPoint;
            _previews = [picked.Clone()];
            context.NotifyPromptChanged();
            context.RequestRedraw();
            return;
        }

        if (picked.Id == _firstLine.Id)
        {
            return;
        }

        if (FilletChamferEngine.TryFillet(
                context.Document,
                _firstLine,
                _firstClick,
                picked,
                worldPoint,
                _radius,
                context.Document.ActiveLayerName,
                out FilletChamferResult? result) && result is not null)
        {
            context.ExecuteCommand(result.Command);
            context.NotifyEntityModified();
            Reset();
            context.NotifyPromptChanged();
            context.RequestRedraw();
        }
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_firstLine is null)
        {
            return;
        }

        LineEntity? hovered = PickLine(context.Document, worldPoint, context.WorldHitTolerance);
        if (hovered is not null && hovered.Id != _firstLine.Id)
        {
            _hoveredSecondLine = hovered;
            _hoveredSecondClick = worldPoint;
            RefreshHoverPreview(context.Document);
        }
        else
        {
            _hoveredSecondLine = null;
            _previews = [_firstLine.Clone()];
        }

        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _firstLine is not null)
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

    private void RefreshHoverPreview(CadDocument document)
    {
        if (_firstLine is null)
        {
            _previews.Clear();
            return;
        }

        if (_hoveredSecondLine is not null &&
            FilletChamferEngine.TryFillet(
                document,
                _firstLine,
                _firstClick,
                _hoveredSecondLine,
                _hoveredSecondClick,
                _radius,
                document.ActiveLayerName,
                out FilletChamferResult? result) && result is not null)
        {
            _previews = [.. result.PreviewEntities];
        }
        else
        {
            _previews = [_firstLine.Clone()];
        }
    }

    private static LineEntity? PickLine(CadDocument document, Point2D worldPoint, double tolerance)
    {
        for (int i = document.Entities.Count - 1; i >= 0; i--)
        {
            if (document.Entities[i] is LineEntity line &&
                document.GetEffectiveLayer(line).IsVisible &&
                line.HitTest(worldPoint, tolerance))
            {
                return line;
            }
        }

        return null;
    }

    private void Reset()
    {
        _firstLine = null;
        _hoveredSecondLine = null;
        _previews.Clear();
    }
}
