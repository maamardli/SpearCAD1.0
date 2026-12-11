using SpearCAD.Core.Entities;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Captures a reversible before/after state pair for in-place entity modification (preserving entity Id and selection).
/// </summary>
public sealed record EntityStateChange(CadEntity Target, CadEntity BeforeState, CadEntity AfterState);

/// <summary>
/// Applies or reverts in-place entity mutations (grip drags, Move, same-type Rotate/Mirror, Text edits).
/// </summary>
public sealed class UpdateEntitiesCommand : ICommandAction
{
    private readonly List<EntityStateChange> _changes;

    public UpdateEntitiesCommand(IReadOnlyList<EntityStateChange> changes, string description = "Modify Entities")
    {
        ArgumentNullException.ThrowIfNull(changes);
        _changes = [.. changes];
        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        foreach (EntityStateChange change in _changes)
        {
            change.Target.CopyStateFrom(change.AfterState);
        }
    }

    public void Undo()
    {
        for (int i = _changes.Count - 1; i >= 0; i--)
        {
            EntityStateChange change = _changes[i];
            change.Target.CopyStateFrom(change.BeforeState);
        }
    }
}
