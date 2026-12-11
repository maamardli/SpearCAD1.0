using SpearCAD.Core.Geometry;
using SpearCAD.Core.Selection;

namespace SpearCAD.App.Tools;

/// <summary>
/// Live drag-box selection rectangle drawn on the viewport.
/// </summary>
public sealed record SelectionMarquee(
    Point2D StartWorld,
    Point2D CurrentWorld,
    SelectionMode Mode);
