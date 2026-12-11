using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Tracks an active grip handle drag operation for red highlight and live geometric preview.
/// </summary>
public sealed record ActiveGripDrag(
    CadEntity TargetEntity,
    int GripIndex,
    Point2D OriginalGripPoint,
    Point2D CurrentPreviewPoint);
