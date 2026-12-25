using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Rendering;

/// <summary>
/// Manages pan and zoom state for the 2D CAD viewport, converting between
/// Cartesian world space (meters, Y-up) and WPF screen space (DIPs, Y-down).
/// </summary>
public sealed class ViewportCamera
{
    public const double MinZoom = 2.0;
    public const double MinExportZoom = 0.05;
    public const double MaxZoom = 20000.0;
    public const double DefaultZoom = 60.0; // 60 DIPs per meter (~12m x 8m apartment fits nicely)

    public Point2D WorldOriginOnScreen { get; set; } = new(80.0, 520.0);
    public double Zoom { get; private set; } = DefaultZoom;

    public Matrix2D WorldToScreen => Matrix2D.CreateWorldToScreen(WorldOriginOnScreen, Zoom);
    public Matrix2D ScreenToWorld => Matrix2D.CreateScreenToWorld(WorldOriginOnScreen, Zoom);

    /// <summary>
    /// Places the Cartesian origin near the bottom-left so positive architectural coordinates (+X, +Y)
    /// sit comfortably in view.
    /// </summary>
    public void ResetToDefaultView(double viewportWidth, double viewportHeight)
    {
        double w = Math.Max(200.0, viewportWidth);
        double h = Math.Max(200.0, viewportHeight);
        Zoom = DefaultZoom;
        WorldOriginOnScreen = new Point2D(Math.Min(100.0, w * 0.15), h - Math.Min(90.0, h * 0.15));
    }

    /// <summary>
    /// Zooms smoothly around <paramref name="screenPoint"/> so the world point under the cursor stays stationary.
    /// </summary>
    public void ZoomAt(Point2D screenPoint, double zoomFactor)
    {
        if (zoomFactor <= 0.0 || double.IsNaN(zoomFactor))
        {
            return;
        }

        Point2D worldUnderCursor = ScreenToWorld.Transform(screenPoint);
        double nextZoom = Math.Clamp(Zoom * zoomFactor, MinZoom, MaxZoom);
        Zoom = nextZoom;

        // Solve for new WorldOriginOnScreen such that WorldToScreen(worldUnderCursor) == screenPoint:
        // screen.X = world.X * Zoom + origin.X  =>  origin.X = screen.X - world.X * Zoom
        // screen.Y = -world.Y * Zoom + origin.Y =>  origin.Y = screen.Y + world.Y * Zoom
        WorldOriginOnScreen = new Point2D(
            screenPoint.X - worldUnderCursor.X * nextZoom,
            screenPoint.Y + worldUnderCursor.Y * nextZoom);
    }

    /// <summary>Pans the camera by a delta expressed in screen DIPs.</summary>
    public void PanByScreenDelta(Vector2D screenDelta)
    {
        WorldOriginOnScreen = new Point2D(
            WorldOriginOnScreen.X + screenDelta.X,
            WorldOriginOnScreen.Y + screenDelta.Y);
    }

    /// <summary>
    /// Positions <paramref name="worldCenter"/> at <paramref name="screenCenter"/> using an exact
    /// zoom factor (e.g., points per meter for scaled architectural PDF sheets).
    /// </summary>
    public void SetView(Point2D worldCenter, Point2D screenCenter, double zoom)
    {
        Zoom = Math.Clamp(zoom, MinExportZoom, MaxZoom);
        WorldOriginOnScreen = new Point2D(
            screenCenter.X - worldCenter.X * Zoom,
            screenCenter.Y + worldCenter.Y * Zoom);
    }

    /// <summary>
    /// Fits the given world bounding box cleanly inside the viewport with pixel padding.
    /// </summary>
    public void ZoomToExtents(BoundingBox2D extents, double viewportWidth, double viewportHeight, double padding = 48.0)
    {
        if (extents.IsEmpty || viewportWidth <= 10.0 || viewportHeight <= 10.0)
        {
            ResetToDefaultView(viewportWidth, viewportHeight);
            return;
        }

        double usableWidth = Math.Max(40.0, viewportWidth - padding * 2.0);
        double usableHeight = Math.Max(40.0, viewportHeight - padding * 2.0);

        double worldW = Math.Max(extents.Width, 0.5);
        double worldH = Math.Max(extents.Height, 0.5);

        double targetZoom = Math.Min(usableWidth / worldW, usableHeight / worldH);
        Zoom = Math.Clamp(targetZoom, MinZoom, MaxZoom);

        Point2D worldCenter = extents.Center;
        Point2D screenCenter = new(viewportWidth * 0.5, viewportHeight * 0.5);

        WorldOriginOnScreen = new Point2D(
            screenCenter.X - worldCenter.X * Zoom,
            screenCenter.Y + worldCenter.Y * Zoom);
    }

    /// <summary>
    /// Returns the finest visible grid spacing in world meters (0.10 m when zoomed in, otherwise major step).
    /// </summary>
    public double GetActiveGridSpacing()
    {
        double majorStep = 1.0;
        while (majorStep * Zoom < 12.0)
        {
            majorStep *= 10.0;
        }

        double minorStep = majorStep * 0.1;
        return minorStep * Zoom >= 8.0 ? minorStep : majorStep;
    }
}
