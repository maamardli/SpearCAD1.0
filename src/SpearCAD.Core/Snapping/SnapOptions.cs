namespace SpearCAD.Core.Snapping;

/// <summary>
/// Active drafting aid settings passed to <see cref="SnapEngine"/>.
/// </summary>
public sealed class SnapOptions
{
    public bool IsObjectSnapEnabled { get; init; } = true;
    public bool IsGridSnapEnabled { get; init; }
    public bool IsOrthoEnabled { get; init; }
    public double GridSpacing { get; init; } = 0.10;
    public SnapType EnabledSnaps { get; init; } = SnapType.AllObjectSnaps;
}
