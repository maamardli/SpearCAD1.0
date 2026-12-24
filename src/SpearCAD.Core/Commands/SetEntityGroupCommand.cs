using SpearCAD.Core.Entities;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that assigns or clears <see cref="CadEntity.GroupId"/> on one or more entities
/// (used by Ctrl+G Group and Ctrl+Shift+G Ungroup).
/// </summary>
public sealed class SetEntityGroupCommand : ICommandAction
{
    private readonly List<(CadEntity Entity, Guid? PreviousGroupId)> _changes = [];
    private readonly Guid? _newGroupId;

    public SetEntityGroupCommand(
        IEnumerable<CadEntity> entities,
        Guid? newGroupId,
        string description = "Set Entity Group")
    {
        ArgumentNullException.ThrowIfNull(entities);
        _newGroupId = newGroupId;
        Description = description;

        var seen = new HashSet<Guid>();
        foreach (CadEntity entity in entities)
        {
            if (seen.Add(entity.Id))
            {
                _changes.Add((entity, entity.GroupId));
            }
        }
    }

    public string Description { get; }

    public void Execute()
    {
        foreach ((CadEntity entity, _) in _changes)
        {
            entity.GroupId = _newGroupId;
        }
    }

    public void Undo()
    {
        for (int i = _changes.Count - 1; i >= 0; i--)
        {
            (CadEntity entity, Guid? previousGroupId) = _changes[i];
            entity.GroupId = previousGroupId;
        }
    }
}
