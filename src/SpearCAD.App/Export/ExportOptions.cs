namespace SpearCAD.App.Export;

/// <summary>
/// Options controlling PNG and SVG architectural sheet exports.
/// </summary>
public sealed record ExportOptions(
    bool WhiteBackground = true,
    bool IncludeGrid = false,
    int ImageWidthPx = 2400);
