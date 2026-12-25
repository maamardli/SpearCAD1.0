using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that edits a <see cref="CadLayer"/>'s name, color, adaptive flag,
/// line weight, and line type, propagating renames to entities and <see cref="CadDocument.ActiveLayerName"/>.
/// </summary>
public sealed class UpdateLayerCommand : ICommandAction
{
    private readonly CadDocument _document;
    private readonly CadLayer _targetLayer;
    private readonly CadLayer _before;
    private readonly CadLayer _after;
    private bool _hasCaptured;
    private bool _wasActiveLayer;
    private List<(CadEntity Entity, string OriginalLayerName)> _affectedEntities = [];

    public UpdateLayerCommand(
        CadDocument document,
        CadLayer targetLayer,
        CadLayer updatedState,
        string description = "Update Layer")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(targetLayer);
        ArgumentNullException.ThrowIfNull(updatedState);

        string trimmedNewName = updatedState.Name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedNewName))
        {
            throw new ArgumentException("Layer name cannot be empty.", nameof(updatedState));
        }

        bool isDefaultLayer = string.Equals(targetLayer.Name, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase);
        if (isDefaultLayer && !string.Equals(trimmedNewName, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Layer \"0\" cannot be renamed.");
        }

        bool duplicateExists = document.Layers.Any(l =>
            !ReferenceEquals(l, targetLayer) &&
            string.Equals(l.Name, trimmedNewName, StringComparison.OrdinalIgnoreCase));
        if (duplicateExists)
        {
            throw new InvalidOperationException($"A layer named '{trimmedNewName}' already exists.");
        }

        _document = document;
        _targetLayer = targetLayer;
        _before = targetLayer.Clone();
        _after = updatedState.Clone();
        _after.Name = trimmedNewName;

        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        if (!_hasCaptured)
        {
            _wasActiveLayer = string.Equals(_document.ActiveLayerName, _before.Name, StringComparison.OrdinalIgnoreCase);
            _affectedEntities = _document.Entities
                .Where(e => string.Equals(e.LayerName, _before.Name, StringComparison.OrdinalIgnoreCase))
                .Select(e => (e, e.LayerName))
                .ToList();
            _hasCaptured = true;
        }

        CopyProperties(_after, _targetLayer);

        if (!string.Equals(_before.Name, _after.Name, StringComparison.Ordinal))
        {
            foreach ((CadEntity entity, _) in _affectedEntities)
            {
                entity.LayerName = _after.Name;
            }

            if (_wasActiveLayer || string.Equals(_document.ActiveLayerName, _before.Name, StringComparison.OrdinalIgnoreCase))
            {
                _document.ActiveLayerName = _after.Name;
            }
        }
    }

    public void Undo()
    {
        CopyProperties(_before, _targetLayer);

        if (!string.Equals(_before.Name, _after.Name, StringComparison.Ordinal))
        {
            foreach ((CadEntity entity, string originalLayerName) in _affectedEntities)
            {
                entity.LayerName = originalLayerName;
            }

            if (_wasActiveLayer || string.Equals(_document.ActiveLayerName, _after.Name, StringComparison.OrdinalIgnoreCase))
            {
                _document.ActiveLayerName = _before.Name;
            }
        }
    }

    private static void CopyProperties(CadLayer source, CadLayer destination)
    {
        destination.Name = source.Name;
        destination.Color = source.Color;
        destination.LineWeight = source.LineWeight;
        destination.LineType = source.LineType;
        destination.IsVisible = source.IsVisible;
        destination.IsLocked = source.IsLocked;
        destination.IsAdaptiveColor = source.IsAdaptiveColor;
    }
}
