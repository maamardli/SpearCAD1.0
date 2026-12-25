using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Atomically replaces one set of entities with another (used by Trim, off-axis Rectangle transforms, and Mirror).
/// Preserves exact z-order of removed entities when undone.
/// </summary>
public sealed class ReplaceEntitiesCommand : ICommandAction
{
    private readonly CadDocument _document;
    private readonly List<CadEntity> _requestedToRemove;
    private readonly List<(int Index, CadEntity Entity)> _toRemove = [];
    private readonly List<CadEntity> _toAdd;

    public ReplaceEntitiesCommand(
        CadDocument document,
        IReadOnlyList<CadEntity> toRemove,
        IReadOnlyList<CadEntity> toAdd,
        string description = "Replace Entities")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(toRemove);
        ArgumentNullException.ThrowIfNull(toAdd);

        _document = document;
        _requestedToRemove = [.. toRemove];
        _toAdd = [.. toAdd];
        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        _toRemove.Clear();
        var seen = new HashSet<Guid>();
        foreach (CadEntity entity in _requestedToRemove)
        {
            if (!seen.Add(entity.Id))
            {
                continue;
            }

            int idx = _document.Entities.FindIndex(e => e.Id == entity.Id);
            if (idx >= 0)
            {
                _toRemove.Add((idx, _document.Entities[idx]));
            }
        }

        _toRemove.Sort((a, b) => a.Index.CompareTo(b.Index));

        foreach ((_, CadEntity entity) in _toRemove)
        {
            _document.RemoveEntity(entity.Id);
        }

        foreach (CadEntity added in _toAdd)
        {
            if (!_document.Entities.Any(e => e.Id == added.Id))
            {
                _document.AddEntity(added);
            }
        }
    }

    public void Undo()
    {
        for (int i = _toAdd.Count - 1; i >= 0; i--)
        {
            _document.RemoveEntity(_toAdd[i].Id);
        }

        foreach ((int index, CadEntity removed) in _toRemove)
        {
            if (!_document.Entities.Any(e => e.Id == removed.Id))
            {
                _document.InsertEntityAt(index, removed);
            }
        }
    }
}
