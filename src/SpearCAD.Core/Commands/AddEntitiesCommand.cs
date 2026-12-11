using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that adds one or more entities to a <see cref="CadDocument"/>.
/// </summary>
public sealed class AddEntitiesCommand : ICommandAction
{
    private readonly CadDocument _document;
    private readonly List<CadEntity> _entities;

    public AddEntitiesCommand(CadDocument document, CadEntity entity, string description = "Add Entity")
        : this(document, [entity], description)
    {
    }

    public AddEntitiesCommand(CadDocument document, IReadOnlyList<CadEntity> entities, string description = "Add Entities")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entities);

        _document = document;
        _entities = [.. entities];
        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        foreach (CadEntity entity in _entities)
        {
            if (!_document.Entities.Any(e => e.Id == entity.Id))
            {
                _document.AddEntity(entity);
            }
        }
    }

    public void Undo()
    {
        for (int i = _entities.Count - 1; i >= 0; i--)
        {
            _document.RemoveEntity(_entities[i].Id);
        }
    }
}
