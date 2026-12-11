using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Commands;

public enum LayerFlagKind
{
    Visibility,
    Lock
}

/// <summary>
/// Reversible command that toggles <see cref="CadLayer.IsVisible"/> or <see cref="CadLayer.IsLocked"/>.
/// </summary>
public sealed class ToggleLayerFlagCommand : ICommandAction
{
    private readonly CadLayer _layer;
    private readonly LayerFlagKind _kind;
    private readonly bool _oldValue;
    private readonly bool _newValue;

    public ToggleLayerFlagCommand(
        CadLayer layer,
        LayerFlagKind kind,
        bool oldValue,
        bool newValue,
        string description = "Toggle Layer Flag")
    {
        ArgumentNullException.ThrowIfNull(layer);

        _layer = layer;
        _kind = kind;
        _oldValue = oldValue;
        _newValue = newValue;
        Description = description;
    }

    public string Description { get; }

    public void Execute() => ApplyValue(_newValue);

    public void Undo() => ApplyValue(_oldValue);

    private void ApplyValue(bool value)
    {
        switch (_kind)
        {
            case LayerFlagKind.Visibility:
                _layer.IsVisible = value;
                break;
            case LayerFlagKind.Lock:
                _layer.IsLocked = value;
                break;
        }
    }
}
