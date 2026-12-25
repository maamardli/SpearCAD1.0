using System.Windows.Input;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Selection;

namespace SpearCAD.App.Tools;

public enum ToolMouseButton
{
    Left,
    Right
}

/// <summary>
/// State-machine contract for interactive 2D CAD tools on <see cref="Controls.SpearCanvasControl"/>.
/// </summary>
public interface IDrawingTool
{
    string ToolId { get; }
    string NameKey { get; }
    string StatusPromptKey { get; }

    /// <summary>Whether OSNAP/Ortho/Grid snapping should run while hovering/clicking with this tool.</summary>
    bool UseSnapping => true;

    /// <summary>Whether the tool is currently mid-operation (used for staged Escape cancellation).</summary>
    bool HasActiveOperation => false;

    /// <summary>Whether the viewport should capture the mouse after left mouse-down for dragging.</summary>
    bool NeedsMouseCapture => false;

    /// <summary>Anchor point for Ortho (F8), Perpendicular OSNAP, and Dynamic Dimension Input.</summary>
    Point2D? BasePoint => null;

    /// <summary>Entity excluded from OSNAP while being reshaped by a grip drag.</summary>
    CadEntity? SnapExcludedEntity => null;

    /// <summary>Optional temporary vertices from an in-progress draft (e.g., Polyline) eligible for Endpoint OSNAP.</summary>
    IReadOnlyList<Point2D> DraftSnapPoints => [];

    /// <summary>Live rubber-band preview entity drawn dashed while drafting or dragging grips.</summary>
    CadEntity? PreviewEntity => null;

    /// <summary>Multi-entity preview list used by Modify tools (Move, Copy, Rotate, Mirror).</summary>
    IReadOnlyList<CadEntity> PreviewEntities => PreviewEntity is not null ? [PreviewEntity] : [];

    /// <summary>Optional highlighted segment about to be cut by the Trim tool.</summary>
    (Point2D Start, Point2D End)? HighlightedCutSegment => null;

    /// <summary>Optional highlighted geometry (e.g., Line or Arc) about to be cut by the Trim tool.</summary>
    CadEntity? HighlightedCutEntity => null;

    /// <summary>Optional projected green dashed extension segment shown by the Extend tool.</summary>
    (Point2D Start, Point2D End)? HighlightedExtendSegment => null;

    /// <summary>Optional temporary selection marquee overlay (used by SelectTool and StretchTool).</summary>
    SelectionMarquee? ActiveMarquee => null;

    /// <summary>Optional temporary construction guide lines (e.g., circle/arc radius guides or grip stretch vector).</summary>
    IReadOnlyList<(Point2D Start, Point2D End)> ConstructionGuides => [];

    DynamicInputInfo? GetDynamicInputInfo() => null;

    bool TryCommitNumericInput(double primaryValue, double? secondaryValue, ToolContext context) => false;

    void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context);
    void OnMouseMove(Point2D worldPoint, ToolContext context);
    void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context);
    bool OnKeyDown(Key key, ToolContext context);
    void Cancel(ToolContext context);
}
