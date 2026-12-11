using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Snapping;

/// <summary>
/// Represents a matched object snap candidate on the drawing.
/// </summary>
public readonly record struct SnapResult(Point2D Point, SnapType Type, double Distance);

/// <summary>
/// Full cursor point resolution combining Object Snap (OSNAP), Ortho (F8), and Grid Snap (F7).
/// </summary>
public readonly record struct SnapResolution(
    Point2D Point,
    SnapResult? ObjectSnap,
    bool UsedOrtho,
    bool UsedGridSnap);
