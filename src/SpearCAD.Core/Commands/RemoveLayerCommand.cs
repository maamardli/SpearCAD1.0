using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that removes a non-default <see cref="CadLayer"/> from the document,
/// optionally reassigning any entities on it to Layer "0".
/// </summary>
public sealed class RemoveLayerCommand : ICommandAction
{
    private readonly CadDocument _document;
    private readonly CadLayer _layer;
    private readonly bool _reassignEntitiesToDefault;
    private int _originalIndex;
    private string _previousActiveLayerName;
    private List<(CadEntity Entity, string OriginalLayerName)> _reassignedEntities = [];

    public RemoveLayerCommand(
        CadDocument document,
        string layerName,
        bool reassignEntitiesToDefault = false,
        string description = "Delete Layer")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(layerName);

        if (string.Equals(layerName, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Layer \"0\" cannot be deleted.");
        }

        int index = document.Layers.FindIndex(l => string.Equals(l.Name, layerName, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new InvalidOperationException($"Layer '{layerName}' was not found.");
        }

        _document = document;
        _originalIndex = index;
        _layer = document.Layers[index];
        _reassignEntitiesToDefault = reassignEntitiesToDefault;
        _previousActiveLayerName = document.ActiveLayerName;

        int existingCount = document.Entities.Count(e =>
            string.Equals(e.LayerName, _layer.Name, StringComparison.OrdinalIgnoreCase));
        if (existingCount > 0 && !reassignEntitiesToDefault)
        {
            throw new InvalidOperationException($"Layer '{_layer.Name}' still contains {existingCount} entities.");
        }

        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        int liveIndex = _document.Layers.IndexOf(_layer);
        if (liveIndex >= 0)
        {
            _originalIndex = liveIndex;
        }

        _previousActiveLayerName = _document.ActiveLayerName;
        _reassignedEntities = _document.Entities
            .Where(e => string.Equals(e.LayerName, _layer.Name, StringComparison.OrdinalIgnoreCase))
            .Select(e => (e, e.LayerName))
            .ToList();

        if (_reassignedEntities.Count > 0 && !_reassignEntitiesToDefault)
        {
            throw new InvalidOperationException($"Layer '{_layer.Name}' still contains {_reassignedEntities.Count} entities.");
        }

        foreach ((CadEntity entity, _) in _reassignedEntities)
        {
            entity.LayerName = CadLayer.DefaultLayerName;
        }

        _document.Layers.Remove(_layer);

        if (string.Equals(_document.ActiveLayerName, _layer.Name, StringComparison.OrdinalIgnoreCase))
        {
            _document.ActiveLayerName = CadLayer.DefaultLayerName;
        }
    }

    public void Undo()
    {
        if (_document.GetLayer(_layer.Name) is null)
        {
            int insertIndex = Math.Clamp(_originalIndex, 0, _document.Layers.Count);
            _document.Layers.Insert(insertIndex, _layer);
        }

        foreach ((CadEntity entity, string originalLayerName) in _reassignedEntities)
        {
            entity.LayerName = originalLayerName;
        }

        if (_document.GetLayer(_previousActiveLayerName) is not null)
        {
            _document.ActiveLayerName = _previousActiveLayerName;
        }
    }
}
