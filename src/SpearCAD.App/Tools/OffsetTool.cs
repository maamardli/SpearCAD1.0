using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Interactive 2-step Offset tool (default 0.20 m exterior / 0.10 m interior wall thickness)
/// with live preview and direct keyboard distance input.
/// </summary>
public sealed class OffsetTool : IDrawingTool
{
    private CadEntity? _sourceEntity;
    private Point2D? _hoverPoint;
    private CadEntity? _preview;
    private double _distance = 0.20;

    public string ToolId => "Offset";
    public string NameKey => "Tool_Offset";
    public string StatusPromptKey => _sourceEntity is null ? "Prompt_Offset_Select" : "Prompt_Offset_Side";
    public bool HasActiveOperation => _sourceEntity is not null;
    public bool UseSnapping => false;
    public CadEntity? PreviewEntity => _preview;

    public double Distance
    {
        get => _distance;
        set
        {
            double clamped = Math.Max(1e-4, value);
            if (Math.Abs(_distance - clamped) > 1e-9)
            {
                _distance = clamped;
                RefreshPreview();
                DistanceChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public event EventHandler? DistanceChanged;

    public DynamicInputInfo? GetDynamicInputInfo() =>
        new(DynamicInputMode.OffsetDistance, _distance);

    public bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context)
    {
        if (primaryValue <= 1e-6)
        {
            return false;
        }

        Distance = primaryValue;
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

        if (_sourceEntity is null)
        {
            CadEntity? hit = context.Document.HitTestTopmost(worldPoint, context.WorldHitTolerance);
            if (hit is LineEntity or PolylineEntity or RectangleEntity)
            {
                _sourceEntity = hit;
                _hoverPoint = worldPoint;
                context.SetSelection([hit]);
                RefreshPreview();
                context.NotifyPromptChanged();
                context.RequestRedraw();
            }
            return;
        }

        CadLayer srcLayer = context.Document.GetEffectiveLayer(_sourceEntity);
        if (!srcLayer.IsVisible || srcLayer.IsLocked)
        {
            context.NotifyLockedLayerBlocked();
            return;
        }

        if (OffsetEngine.TryOffset(_sourceEntity, _distance, worldPoint, out CadEntity? offsetEntity) &&
            offsetEntity is not null)
        {
            context.ExecuteCommand(new AddEntitiesCommand(context.Document, [offsetEntity], "Offset"));
            context.SetSelection([offsetEntity]);
            context.NotifyEntityModified();
        }

        _sourceEntity = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (_sourceEntity is null)
        {
            return;
        }

        _hoverPoint = worldPoint;
        RefreshPreview();
        context.RequestRedraw();
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape && _sourceEntity is not null)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        _sourceEntity = null;
        _hoverPoint = null;
        _preview = null;
        context.NotifyPromptChanged();
        context.RequestRedraw();
    }

    private void RefreshPreview()
    {
        if (_sourceEntity is not null &&
            _hoverPoint is Point2D side &&
            OffsetEngine.TryOffset(_sourceEntity, _distance, side, out CadEntity? offsetPreview))
        {
            _preview = offsetPreview;
        }
        else
        {
            _preview = null;
        }
    }
}
