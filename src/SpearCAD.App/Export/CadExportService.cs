using System.IO;
using SkiaSharp;
using SpearCAD.App.Rendering;
using SpearCAD.Core.Document;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Export;

/// <summary>
/// Exports a <see cref="CadDocument"/> to high-resolution PNG (raster) or clean vector SVG
/// via SkiaSharp, supporting white-background classroom printouts.
/// </summary>
public static class CadExportService
{
    public static void ExportToPng(CadDocument document, string filePath, ExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(options);

        int targetWidth = Math.Clamp(options.ImageWidthPx, 800, 6000);
        (int width, int height, ViewportCamera camera) = ComputeExportLayout(document, targetWidth);
        EnsureParentDirectory(filePath);

        using var renderer = new CadCanvasRenderer();
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        renderer.RenderForExport(
            surface.Canvas,
            width,
            height,
            document,
            camera,
            options.WhiteBackground,
            options.IncludeGrid);

        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream stream = File.Create(filePath);
        data.SaveTo(stream);
    }

    public static void ExportToSvg(CadDocument document, string filePath, ExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(options);

        (int width, int height, ViewportCamera camera) = ComputeExportLayout(document, targetWidthPx: 1200);
        EnsureParentDirectory(filePath);

        using var renderer = new CadCanvasRenderer();
        using FileStream stream = File.Create(filePath);
        using SKCanvas svgCanvas = SKSvgCanvas.Create(SKRect.Create(0, 0, width, height), stream);
        renderer.RenderForExport(
            svgCanvas,
            width,
            height,
            document,
            camera,
            options.WhiteBackground,
            options.IncludeGrid);
    }

    private static (int Width, int Height, ViewportCamera Camera) ComputeExportLayout(
        CadDocument document,
        int targetWidthPx)
    {
        BoundingBox2D extents = document.GetExtents();
        if (extents.IsEmpty)
        {
            extents = new BoundingBox2D(-1.0, -1.0, 7.0, 9.0);
        }

        double worldW = Math.Max(0.5, extents.Width);
        double worldH = Math.Max(0.5, extents.Height);
        double aspect = worldH / worldW;

        int height = Math.Clamp(
            (int)Math.Round(targetWidthPx * aspect),
            (int)(targetWidthPx * 0.55),
            (int)(targetWidthPx * 1.50));

        var camera = new ViewportCamera();
        double padding = Math.Max(56.0, targetWidthPx * 0.045);
        camera.ZoomToExtents(extents, targetWidthPx, height, padding);
        return (targetWidthPx, height, camera);
    }

    private static void EnsureParentDirectory(string filePath)
    {
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
