using SpearCAD.Core.Document;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Commands;

/// <summary>
/// Reversible command that adds a new <see cref="CadLayer"/> and activates it.
/// </summary>
public sealed class AddLayerCommand : ICommandAction
{
    private readonly CadDocument _document;
    private readonly CadLayer _layer;
    private string _previousActiveLayerName;
    private bool _actuallyAddedLayer;

    public AddLayerCommand(CadDocument document, CadLayer layer, string description = "Add Layer")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layer);

        _document = document;
        _layer = layer;
        _previousActiveLayerName = document.ActiveLayerName;
        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        _previousActiveLayerName = _document.ActiveLayerName;
        if (_document.GetLayer(_layer.Name) is null)
        {
            _document.AddLayer(_layer);
            _actuallyAddedLayer = true;
        }
        else
        {
            _actuallyAddedLayer = false;
        }

        _document.ActiveLayerName = _layer.Name;
    }

    public void Undo()
    {
        if (_actuallyAddedLayer)
        {
            _document.RemoveLayer(_layer.Name);
        }

        if (_document.GetLayer(_previousActiveLayerName) is not null)
        {
            _document.ActiveLayerName = _previousActiveLayerName;
        }
    }
}
