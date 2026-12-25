namespace SpearCAD.App.Tools;

public enum DynamicInputMode
{
    Length,
    WidthAndHeight,
    Angle,
    OffsetDistance,
    HatchSpacing,
    FilletRadius,
    ChamferDistance,
    ScaleFactor,
    CircleRadius,
    CircleDiameter
}

/// <summary>
/// Live geometric dimensions displayed in the floating cursor input box while drafting.
/// </summary>
public sealed record DynamicInputInfo(
    DynamicInputMode Mode,
    double PrimaryValue,
    double? SecondaryValue = null);
