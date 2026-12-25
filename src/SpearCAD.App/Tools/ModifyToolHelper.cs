using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Selection;

namespace SpearCAD.App.Tools;

/// <summary>
/// Shared selection-resolution helper for Modify tools (Move, Copy, Rotate, Mirror)
/// so students can either pre-select entities or pick an entity (or group) directly when invoking the tool.
/// </summary>
internal static class ModifyToolHelper
{
    public static List<CadEntity> ResolveOrPickTargets(Point2D worldPoint, ToolContext context)
    {
        List<CadEntity> unlocked = GetUnlockedSelection(context);
        if (unlocked.Count > 0)
        {
            return [.. SelectionEngine.ExpandGroups(context.Document, unlocked)];
        }

        CadEntity? hit = context.Document.HitTestTopmost(worldPoint, context.WorldHitTolerance);
        if (hit is not null)
        {
            IReadOnlyList<CadEntity> groupMembers = SelectionEngine.ExpandGroup(context.Document, hit);
            context.SetSelection(groupMembers);
            return [.. groupMembers];
        }

        if (context.SelectedEntities.Count > 0)
        {
            context.NotifyLockedLayerBlocked();
        }

        return [];
    }

    public static List<CadEntity> GetUnlockedSelection(ToolContext context)
    {
        var result = new List<CadEntity>();
        foreach (CadEntity entity in context.SelectedEntities)
        {
            CadLayer layer = context.Document.GetEffectiveLayer(entity);
            if (layer.IsVisible && !layer.IsLocked)
            {
                result.Add(entity);
            }
        }

        return result;
    }
}
