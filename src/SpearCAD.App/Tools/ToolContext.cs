using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.App.Tools;

public sealed record TextDialogInput(
    string Content,
    double TextHeight,
    double RotationDegrees,
    TextAlignment Alignment = TextAlignment.Left);

/// <summary>
/// Provides drawing tools with controlled access to the active <see cref="CadDocument"/>,
/// command history execution, multi-selection state, hit tolerance, and UI prompts.
/// </summary>
public sealed class ToolContext
{
    public required CadDocument Document { get; init; }
    public required Func<double> GetWorldHitTolerance { get; init; }
    public required Func<IReadOnlyList<CadEntity>> GetSelectedEntities { get; init; }
    public required Action<IReadOnlyList<CadEntity>> SetSelection { get; init; }
    public required Action<CadEntity> ToggleSelection { get; init; }
    public required Action ClearSelection { get; init; }
    public required Func<bool> IsShiftDown { get; init; }
    public required Func<Point2D, Point2D> WorldToScreen { get; init; }
    public required Action<ICommandAction> ExecuteCommand { get; init; }
    public required Action<CadEntity> CommitEntity { get; init; }
    public required Action NotifyEntityModified { get; init; }
    public required Action RequestRedraw { get; init; }
    public required Action NotifyPromptChanged { get; init; }
    public required Action NotifyLockedLayerBlocked { get; init; }
    public Func<bool?>? ConfirmMirrorEraseSource { get; init; }
    public Func<TextDialogInput?, TextDialogInput?>? PromptTextInput { get; init; }
    public Func<string, double, double>? MeasureTextWorldWidth { get; init; }

    public double WorldHitTolerance => GetWorldHitTolerance();
    public IReadOnlyList<CadEntity> SelectedEntities => GetSelectedEntities();

    public bool IsActiveLayerLocked()
    {
        CadLayer? activeLayer = Document.GetLayer(Document.ActiveLayerName);
        return activeLayer?.IsLocked == true;
    }
}
