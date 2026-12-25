using System.Windows.Input;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Tools;

/// <summary>
/// Hand / Pan tool allowing students to drag-pan with the left mouse button
/// (ideal for school lab PCs with worn-out middle mouse buttons or scroll wheels).
/// </summary>
public sealed class PanTool : IDrawingTool
{
    public string ToolId => "Pan";
    public string NameKey => "Tool_Pan";
    public string StatusPromptKey => "Prompt_Pan";
    public bool UseSnapping => false;

    public void OnMouseDown(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public void OnMouseMove(Point2D worldPoint, ToolContext context)
    {
    }

    public void OnMouseUp(Point2D worldPoint, ToolMouseButton button, ToolContext context)
    {
    }

    public bool OnKeyDown(Key key, ToolContext context) => false;

    public void Cancel(ToolContext context)
    {
    }
}
