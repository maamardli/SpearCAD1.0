using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Selection;
using System.Windows.Input;

namespace SpearCAD.App.Tools;

/// <summary>
/// Selection and direct grip-editing tool supporting:
/// - Single pick (6px) and Shift+Click multi-select toggle
/// - Window (L→R) and Crossing (R→L) marquee box selection
/// - Non-destructive grip drag with red highlight, live preview, and reversible Undo/Redo commit
/// </summary>
public sealed class SelectTool : IDrawingTool
{
    private CadEntity? _gripPreviewEntity;
    private CadEntity? _gripBeforeSnapshot;
    private Point2D? _marqueeAnchorWorld;
    private Point2D? _marqueeAnchorScreen;

    public string ToolId => "Select";
    public string NameKey => "Tool_Select";
    public string StatusPromptKey => "Prompt_Select";

    public SelectionMarquee? ActiveMarquee { get; private set; }
    public ActiveGripDrag? ActiveGrip { get; private set; }

    public bool HasActiveOperation => ActiveGrip is not null || ActiveMarquee is not null || _marqueeAnchorWorld is not null;
    public bool NeedsMouseCapture => ActiveGrip is not null || _marqueeAnchorWorld is not null;

    public Point2D? BasePoint => ActiveGrip?.OriginalGripPoint;
    public CadEntity? SnapExcludedEntity => ActiveGrip?.TargetEntity;
    public CadEntity? PreviewEntity => _gripPreviewEntity;

    public IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides =>
        ActiveGrip is ActiveGripDrag drag
            ? [(drag.OriginalGripPoint, drag.CurrentPreviewPoint)]
            : [];

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button == ToolMouseButton.Right)
        {
            if (ActiveGrip is not null || ActiveMarquee is not null)
            {
                AbortTransientInteraction(context);
            }
            return;
        }

        if (button != ToolMouseButton.Left)
        {
            return;
        }

        double tolerance = context.WorldHitTolerance;

        // 1. Check grip handles on currently selected unlocked entities (when Shift isn't held).
        if (!context.IsShiftDown())
        {
            double gripTolerance = tolerance * 1.4;
            foreach (CadEntity selected in context.SelectedEntities)
            {
                CadLayer layer = context.Document.GetEffectiveLayer(selected);
                if (!layer.IsVisible || layer.IsLocked)
                {
                    continue;
                }

                IReadOnlyList<Point2D> grips = selected.GetGripPoints();
                for (int i = 0; i < grips.Count; i++)
                {
                    if (worldPoint.DistanceTo(grips[i]) <= gripTolerance)
                    {
                        _gripBeforeSnapshot = selected.Clone();
                        _gripPreviewEntity = selected.Clone();
                        ActiveGrip = new ActiveGripDrag(selected, i, grips[i], grips[i]);
                        context.RequestRedraw();
                        return;
                    }
                }
            }
        }

        // 2. Single-pick hit-test (6px tolerance), expanding lightweight groups automatically.
        CadEntity? hit = context.Document.HitTestTopmost(worldPoint, tolerance);
        if (hit is not null)
        {
            IReadOnlyList<CadEntity> groupMembers = SelectionEngine.ExpandGroup(context.Document, hit);
            if (context.IsShiftDown())
            {
                var next = new List<CadEntity>(context.SelectedEntities);
                var existingIds = new HashSet<Guid>(next.Select(e => e.Id));
                bool allSelected = groupMembers.All(m => existingIds.Contains(m.Id));

                if (allSelected)
                {
                    var removeIds = new HashSet<Guid>(groupMembers.Select(m => m.Id));
                    next.RemoveAll(e => removeIds.Contains(e.Id));
                }
                else
                {
                    foreach (CadEntity member in groupMembers)
                    {
                        if (existingIds.Add(member.Id))
                        {
                            next.Add(member);
                        }
                    }
                }

                context.SetSelection(next);
            }
            else
            {
                context.SetSelection(groupMembers);
            }

            context.RequestRedraw();
            return;
        }

        // 3. Empty space: begin tracking for a Window/Crossing marquee drag (or click-to-clear).
        _marqueeAnchorWorld = worldPoint;
        _marqueeAnchorScreen = context.WorldToScreen(worldPoint);
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
        if (ActiveGrip is ActiveGripDrag drag)
        {
            CadEntity preview = drag.TargetEntity.Clone();
            preview.MoveGripPoint(drag.GripIndex, worldPoint);
            _gripPreviewEntity = preview;
            ActiveGrip = drag with { CurrentPreviewPoint = worldPoint };
            context.RequestRedraw();
            return;
        }

        if (_marqueeAnchorWorld is Point2D anchorWorld && _marqueeAnchorScreen is Point2D anchorScreen)
        {
            Point2D currentScreen = context.WorldToScreen(worldPoint);
            if (ActiveMarquee is not null || currentScreen.DistanceTo(anchorScreen) >= 4.0)
            {
                SelectionMode mode = currentScreen.X >= anchorScreen.X
                    ? SelectionMode.Window
                    : SelectionMode.Crossing;
                ActiveMarquee = new SelectionMarquee(anchorWorld, worldPoint, mode);
                context.RequestRedraw();
            }
        }
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
        if (button != ToolMouseButton.Left)
        {
            return;
        }

        if (ActiveGrip is ActiveGripDrag drag)
        {
            CadEntity afterSnapshot = drag.TargetEntity.Clone();
            afterSnapshot.MoveGripPoint(drag.GripIndex, worldPoint);

            if (_gripBeforeSnapshot is not null && !worldPoint.ApproximatelyEquals(drag.OriginalGripPoint))
            {
                context.ExecuteCommand(new UpdateEntitiesCommand(
                    [new EntityStateChange(drag.TargetEntity, _gripBeforeSnapshot, afterSnapshot)],
                    "Grip Edit"));
            }

            ActiveGrip = null;
            _gripPreviewEntity = null;
            _gripBeforeSnapshot = null;
            context.NotifyEntityModified();
            context.RequestRedraw();
            return;
        }

        if (ActiveMarquee is SelectionMarquee marquee)
        {
            BoundingBox2D box = BoundingBox2D.FromPoints(marquee.StartWorld, marquee.CurrentWorld);
            IReadOnlyList<CadEntity> rawHits = SelectionEngine.SelectByBox(context.Document, box, marquee.Mode);
            IReadOnlyList<CadEntity> hits = SelectionEngine.ExpandGroups(context.Document, rawHits);

            if (context.IsShiftDown())
            {
                var merged = new List<CadEntity>(context.SelectedEntities);
                var existingIds = new HashSet<Guid>(merged.Select(e => e.Id));
                foreach (CadEntity hit in hits)
                {
                    if (existingIds.Add(hit.Id))
                    {
                        merged.Add(hit);
                    }
                }
                context.SetSelection(merged);
            }
            else
            {
                context.SetSelection(hits);
            }

            ActiveMarquee = null;
            _marqueeAnchorWorld = null;
            _marqueeAnchorScreen = null;
            context.RequestRedraw();
            return;
        }

        if (_marqueeAnchorWorld is not null)
        {
            if (!context.IsShiftDown())
            {
                context.ClearSelection();
            }

            _marqueeAnchorWorld = null;
            _marqueeAnchorScreen = null;
            context.RequestRedraw();
        }
    }

    public bool OnKeyDown(Key key, ToolContext context)
    {
        if (key == Key.Escape)
        {
            Cancel(context);
            return true;
        }

        return false;
    }

    public void Cancel(ToolContext context)
    {
        AbortTransientInteraction(context);
    }

    private void AbortTransientInteraction(ToolContext context)
    {
        ActiveGrip = null;
        _gripPreviewEntity = null;
        _gripBeforeSnapshot = null;
        ActiveMarquee = null;
        _marqueeAnchorWorld = null;
        _marqueeAnchorScreen = null;
        context.RequestRedraw();
    }
}
