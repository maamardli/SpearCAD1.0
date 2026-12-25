using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that deletes entities while recording original list indices to restore exact z-order on Undo.
/// </summary>
public sealed class RemoveEntitiesCommand : ICommandAction
{
    private readonly CadDocument _document;
    private readonly List<CadEntity> _requestedEntities;
    private readonly List<(int Index, CadEntity Entity)> _entries = [];

    public RemoveEntitiesCommand(CadDocument document, IReadOnlyList<CadEntity> entities, string description = "Delete Entities")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entities);

        _document = document;
        _requestedEntities = [.. entities];
        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        _entries.Clear();
        var seen = new HashSet<Guid>();
        foreach (CadEntity entity in _requestedEntities)
        {
            if (!seen.Add(entity.Id))
            {
                continue;
            }

            int idx = _document.Entities.FindIndex(e => e.Id == entity.Id);
            if (idx >= 0)
            {
                _entries.Add((idx, _document.Entities[idx]));
            }
        }

        _entries.Sort((a, b) => a.Index.CompareTo(b.Index));

        foreach ((_, CadEntity entity) in _entries)
        {
            _document.RemoveEntity(entity.Id);
        }
    }

    public void Undo()
    {
        // Re-insert in ascending original-index order so every entity lands back at its exact z-order slot.
        foreach ((int index, CadEntity entity) in _entries)
        {
            if (!_document.Entities.Any(e => e.Id == entity.Id))
            {
                _document.InsertEntityAt(index, entity);
            }
        }
    }
}
