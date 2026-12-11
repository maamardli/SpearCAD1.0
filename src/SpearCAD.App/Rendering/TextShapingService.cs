using SkiaSharp;
using SkiaSharp.HarfBuzz;
using SpearCAD.Core.Geometry;

namespace SpearCAD.App.Rendering;

/// <summary>
/// Provides HarfBuzz-shaped multilingual text measurement and rendering (English, French, and Arabic ligatures)
/// using SkiaSharp 3.x non-obsolete <see cref="SKFont"/> and <see cref="SKShaper"/> APIs.
/// </summary>
public sealed class TextShapingService : IDisposable
{
    private const float ReferenceMeasureFontSize = 100f;

    private readonly SKTypeface _typeface;
    private readonly SKShaper _shaper;

    public TextShapingService()
    {
        _typeface = ResolveArabicCapableTypeface();
        _shaper = new SKShaper(_typeface);
    }

    public SKTypeface Typeface => _typeface;
    public SKShaper Shaper => _shaper;

    /// <summary>
    /// Computes the exact shaped advance width in world meters for <paramref name="text"/>
    /// at <paramref name="textHeightWorld"/>.
    /// </summary>
    public double MeasureWorldWidth(string text, double textHeightWorld)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Math.Max(0.05, textHeightWorld) * 0.5;
        }

        using var font = new SKFont(_typeface, ReferenceMeasureFontSize) { Subpixel = true };
        SKShaper.Result shaped = _shaper.Shape(text, font);
        double widthWorld = (shaped.Width / ReferenceMeasureFontSize) * textHeightWorld;
        return Math.Max(textHeightWorld * 0.4, widthWorld);
    }

    /// <summary>
    /// Renders shaped text at <paramref name="screenBaselineOrigin"/> rotated by <paramref name="screenRotationDegrees"/>.
    /// </summary>
    public void DrawShapedWorldText(
        SKCanvas canvas,
        string text,
        Point2D screenBaselineOrigin,
        float pixelFontSize,
        float screenRotationDegrees,
        SKColor color,
        bool centerHorizontally = false)
    {
        if (string.IsNullOrWhiteSpace(text) || pixelFontSize < 2.0f)
        {
            return;
        }

        using var font = new SKFont(_typeface, pixelFontSize) { Subpixel = true };
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = color
        };

        canvas.Save();
        canvas.Translate((float)screenBaselineOrigin.X, (float)screenBaselineOrigin.Y);
        if (Math.Abs(screenRotationDegrees) > 0.01f)
        {
            canvas.RotateDegrees(screenRotationDegrees);
        }

        SKTextAlign align = centerHorizontally ? SKTextAlign.Center : SKTextAlign.Left;
        canvas.DrawShapedText(_shaper, text, 0f, 0f, align, font, paint);
        canvas.Restore();
    }

    private static SKTypeface ResolveArabicCapableTypeface()
    {
        string[] candidates = ["Segoe UI", "Tahoma", "Arial"];
        foreach (string family in candidates)
        {
            SKTypeface? candidate = SKTypeface.FromFamilyName(family);
            if (candidate is not null && candidate.ContainsGlyph('غ'))
            {
                return candidate;
            }

            candidate?.Dispose();
        }

        return SKFontManager.Default.MatchCharacter('غ')
               ?? SKTypeface.FromFamilyName("Segoe UI")
               ?? SKTypeface.Default;
    }

    public void Dispose()
    {
        _shaper.Dispose();
        _typeface.Dispose();
    }
}
