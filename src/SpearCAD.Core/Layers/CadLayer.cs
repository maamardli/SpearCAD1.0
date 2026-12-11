namespace SpearCAD.Core.Layers;

/// <summary>
/// Represents a drafting layer controlling default color, line weight, line type,
/// visibility, and lock state for all entities assigned to it.
/// </summary>
public sealed class CadLayer
{
    public const string DefaultLayerName = "0";

    public string Name { get; set; } = DefaultLayerName;
    public CadColor Color { get; set; } = CadColor.White;
    public double LineWeight { get; set; } = 0.25;
    public LineType LineType { get; set; } = LineType.Continuous;
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; }
    public bool IsAdaptiveColor { get; set; }

    public CadLayer()
    {
    }

    public CadLayer(
        string name,
        CadColor color,
        double lineWeight = 0.25,
        LineType lineType = LineType.Continuous,
        bool isVisible = true,
        bool isLocked = false,
        bool isAdaptiveColor = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Color = color;
        LineWeight = lineWeight;
        LineType = lineType;
        IsVisible = isVisible;
        IsLocked = isLocked;
        IsAdaptiveColor = isAdaptiveColor;
    }

    /// <summary>
    /// Creates the default architectural layer set used for every new SpearCAD drawing.
    /// </summary>
    public static List<CadLayer> CreateDefaultArchitecturalLayers() =>
    [
        new CadLayer(DefaultLayerName, CadColor.White, 0.25, LineType.Continuous, isAdaptiveColor: true),
        new CadLayer("Walls", CadColor.CyanBlue, 0.35, LineType.Continuous),
        new CadLayer("Doors_Windows", CadColor.Amber, 0.20, LineType.Continuous),
        new CadLayer("Dimensions", CadColor.Green, 0.15, LineType.Continuous),
        new CadLayer("Text", CadColor.Magenta, 0.18, LineType.Continuous)
    ];

    public CadLayer Clone() => new(
        Name,
        Color,
        LineWeight,
        LineType,
        IsVisible,
        IsLocked,
        IsAdaptiveColor);
}
