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
    private SolidColorBrush? _swatchBrush;
    private CadColor _cachedColor;

    public LayerItemViewModel(CadLayer layer, Action<CadLayer, LayerFlagKind, bool, bool> onFlagToggled)
    {
        Model = layer;
        _onFlagToggled = onFlagToggled;
    }

    public CadLayer Model { get; }

    public string Name => Model.Name;
    public double LineWeight => Model.LineWeight;
    public string LineWeightText => $"{Model.LineWeight:F2} mm";
    public LineType LineType => Model.LineType;
    public bool CanDelete => !string.Equals(Model.Name, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase);

    public string LineMetaText => Model.LineType switch
    {
        LineType.Dashed => $"{Model.LineWeight:F2} mm · - -",
        LineType.Center => $"{Model.LineWeight:F2} mm · —·—",
        _ => $"{Model.LineWeight:F2} mm"
    };

    public Brush SwatchBrush
    {
        get
        {
            CadColor c = Model.Color;
            if (_swatchBrush is null || _cachedColor != c)
            {
                var brush = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
                brush.Freeze();
                _swatchBrush = brush;
                _cachedColor = c;
            }

            return _swatchBrush;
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
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(LineWeight));
        OnPropertyChanged(nameof(LineWeightText));
        OnPropertyChanged(nameof(LineType));
        OnPropertyChanged(nameof(LineMetaText));
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(SwatchBrush));
    }
}
