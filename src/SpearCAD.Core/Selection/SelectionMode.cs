namespace SpearCAD.Core.Selection;

/// <summary>
/// Marquee selection mode determined by drag direction.
/// </summary>
public enum SelectionMode
{
    /// <summary>Left-to-right drag: selects only entities completely enclosed inside the box.</summary>
    Window,

    /// <summary>Right-to-left drag: selects entities enclosed inside or intersected by the box.</summary>
    Crossing
}
