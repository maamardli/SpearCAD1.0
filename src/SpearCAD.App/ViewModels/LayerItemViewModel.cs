using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Layers;

namespace SpearCAD.App.ViewModels;

/// <summary>
/// Observable wrapper around <see cref="CadLayer"/> for the WPF Layer sidebar,
/// forwarding visibility and lock changes through <see cref="CommandHistoryManager"/>.
/// </summary>
public sealed class LayerItemViewModel : ObservableObject
{
    private readonly Action<CadLayer, LayerFlagKind, bool, bool> _onFlagToggled;
    private bool _isActive;

    public LayerItemViewModel(CadLayer layer, Action<CadLayer, LayerFlagKind, bool, bool> onFlagToggled)
    {
        Model = layer;
        _onFlagToggled = onFlagToggled;
    }

    public CadLayer Model { get; }

    public string Name => Model.Name;
    public double LineWeight => Model.LineWeight;
    public string LineWeightText => $"{Model.LineWeight:F2} mm";

    public Brush SwatchBrush
    {
        get
        {
            CadColor c = Model.Color;
            return new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
        }
    }

    public bool IsVisible
    {
        get => Model.IsVisible;
        set
        {
            if (Model.IsVisible != value)
            {
                _onFlagToggled(Model, LayerFlagKind.Visibility, Model.IsVisible, value);
                OnPropertyChanged();
            }
        }
    }

    public bool IsLocked
    {
        get => Model.IsLocked;
        set
        {
            if (Model.IsLocked != value)
            {
                _onFlagToggled(Model, LayerFlagKind.Lock, Model.IsLocked, value);
                OnPropertyChanged();
            }
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public void SyncFromModel()
    {
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(IsLocked));
    }
}
