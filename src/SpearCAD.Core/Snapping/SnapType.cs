namespace SpearCAD.Core.Snapping;

/// <summary>
/// Supported CAD snap modes.
/// </summary>
[Flags]
public enum SnapType
{
    None = 0,
    Endpoint = 1 << 0,
    Midpoint = 1 << 1,
    Center = 1 << 2,
    Quadrant = 1 << 3,
    Intersection = 1 << 4,
    Perpendicular = 1 << 5,
    Grid = 1 << 6,

    AllObjectSnaps = Endpoint | Midpoint | Center | Quadrant | Intersection | Perpendicular
}
