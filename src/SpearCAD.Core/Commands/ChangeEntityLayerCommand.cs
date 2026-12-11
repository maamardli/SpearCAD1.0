using SpearCAD.Core.Entities;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that reassigns the <see cref="CadEntity.LayerName"/> of one or more entities.
/// </summary>
public sealed class ChangeEntityLayerCommand : ICommandAction
{
    private readonly List<(CadEntity Entity, string OldLayerName)> _entries;
    private readonly string _newLayerName;

    public ChangeEntityLayerCommand(
        IReadOnlyList<CadEntity> entities,
        string newLayerName,
        string description = "Change Layer")
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentException.ThrowIfNullOrWhiteSpace(newLayerName);

        _newLayerName = newLayerName;
        Description = description;
        _entries = entities.Select(e => (e, e.LayerName)).ToList();
    }

    public string Description { get; }

    public void Execute()
    {
        foreach ((CadEntity entity, _) in _entries)
        {
            entity.LayerName = _newLayerName;
        }
    }

    public void Undo()
    {
        foreach ((CadEntity entity, string oldLayerName) in _entries)
        {
            entity.LayerName = oldLayerName;
        }
    }
}
