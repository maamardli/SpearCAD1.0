using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Layers;
using System.Globalization;
using System.Text;

namespace SpearCAD.Core.Analysis;

public sealed record LayerQuantityRow(
    string LayerName,
    CadColor LayerColor,
    int EntityCount,
    int LinearCount,
    int ClosedShapeCount,
    int HatchCount,
    int AnnotationCount,
    double TotalLengthMeters,
    double ClosedAreaSquareMeters,
    double HatchedAreaSquareMeters);

public sealed record QuantityTakeoffReport(
    IReadOnlyList<LayerQuantityRow> Rows,
    int TotalEntities,
    double GrandTotalLengthMeters,
    double GrandTotalClosedAreaSquareMeters,
    double GrandTotalHatchedAreaSquareMeters);

public sealed record QuantityCsvHeaders(
    string Layer = "Layer",
    string Entities = "Entities",
    string LinearLengthM = "Linear Length (m)",
    string ClosedAreaM2 = "Closed Area (m²)",
    string HatchedAreaM2 = "Hatched Area (m²)",
    string TotalRowLabel = "TOTAL");

/// <summary>
/// Pure architectural quantity takeoff (Métré / المتري) engine aggregating entity counts,
/// linear lengths (m), closed-shape areas (m²), and hatched areas (m²) per layer without
/// double-counting hatched outlines.
/// </summary>
public static class QuantityTakeoffEngine
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static QuantityTakeoffReport Compute(CadDocument document, bool includeEmptyLayers = false)
    {
        ArgumentNullException.ThrowIfNull(document);

        var accumulators = new Dictionary<string, LayerAccumulator>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        foreach (CadLayer layer in document.Layers)
        {
            if (!accumulators.ContainsKey(layer.Name))
            {
                accumulators[layer.Name] = new LayerAccumulator(layer.Name, layer.Color);
                order.Add(layer.Name);
            }
        }

        foreach (CadEntity entity in document.Entities)
        {
            CadLayer layer = document.GetEffectiveLayer(entity);
            if (!accumulators.TryGetValue(layer.Name, out LayerAccumulator? acc))
            {
                acc = new LayerAccumulator(layer.Name, layer.Color);
                accumulators[layer.Name] = acc;
                order.Add(layer.Name);
            }

            acc.EntityCount++;

            switch (entity)
            {
                case LineEntity line:
                    acc.LinearCount++;
                    acc.TotalLengthMeters += line.Length;
                    break;

                case RectangleEntity rect:
                    acc.ClosedShapeCount++;
                    acc.TotalLengthMeters += 2.0 * (rect.Width + rect.Height);
                    acc.ClosedAreaSquareMeters += rect.Area;
                    break;

                case PolylineEntity poly:
                    acc.TotalLengthMeters += poly.TotalLength;
                    if (poly.IsClosed && poly.Vertices.Count >= 3)
                    {
                        acc.ClosedShapeCount++;
                        acc.ClosedAreaSquareMeters += poly.Area;
                    }
                    else
                    {
                        acc.LinearCount++;
                    }
                    break;

                case CircleEntity circle:
                    acc.ClosedShapeCount++;
                    acc.TotalLengthMeters += circle.Circumference;
                    acc.ClosedAreaSquareMeters += circle.Area;
                    break;

                case ArcEntity arc:
                    acc.LinearCount++;
                    acc.TotalLengthMeters += arc.ArcLength;
                    break;

                case HatchEntity hatch:
                    acc.HatchCount++;
                    acc.HatchedAreaSquareMeters += hatch.Area;
                    break;

                case DimensionEntity:
                case TextEntity:
                    acc.AnnotationCount++;
                    break;
            }
        }

        var rows = new List<LayerQuantityRow>(order.Count);
        int totalEntities = 0;
        double totalLength = 0.0;
        double totalClosedArea = 0.0;
        double totalHatchedArea = 0.0;

        foreach (string name in order)
        {
            LayerAccumulator acc = accumulators[name];
            if (!includeEmptyLayers && acc.EntityCount == 0)
            {
                continue;
            }

            rows.Add(new LayerQuantityRow(
                acc.LayerName,
                acc.LayerColor,
                acc.EntityCount,
                acc.LinearCount,
                acc.ClosedShapeCount,
                acc.HatchCount,
                acc.AnnotationCount,
                acc.TotalLengthMeters,
                acc.ClosedAreaSquareMeters,
                acc.HatchedAreaSquareMeters));

            totalEntities += acc.EntityCount;
            totalLength += acc.TotalLengthMeters;
            totalClosedArea += acc.ClosedAreaSquareMeters;
            totalHatchedArea += acc.HatchedAreaSquareMeters;
        }

        return new QuantityTakeoffReport(
            rows,
            totalEntities,
            totalLength,
            totalClosedArea,
            totalHatchedArea);
    }

    public static string ExportCsv(QuantityTakeoffReport report, QuantityCsvHeaders? headers = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        QuantityCsvHeaders h = headers ?? new QuantityCsvHeaders();

        var sb = new StringBuilder();
        sb.Append(Csv(h.Layer)).Append(',')
          .Append(Csv(h.Entities)).Append(',')
          .Append(Csv(h.LinearLengthM)).Append(',')
          .Append(Csv(h.ClosedAreaM2)).Append(',')
          .Append(Csv(h.HatchedAreaM2)).Append("\r\n");

        foreach (LayerQuantityRow row in report.Rows)
        {
            sb.Append(Csv(row.LayerName)).Append(',')
              .Append(row.EntityCount.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(row.TotalLengthMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
              .Append(row.ClosedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
              .Append(row.HatchedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).Append("\r\n");
        }

        sb.Append(Csv(h.TotalRowLabel)).Append(',')
          .Append(report.TotalEntities.ToString(CultureInfo.InvariantCulture)).Append(',')
          .Append(report.GrandTotalLengthMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
          .Append(report.GrandTotalClosedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
          .Append(report.GrandTotalHatchedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).Append("\r\n");

        return sb.ToString();
    }

    public static void SaveCsvToFile(QuantityTakeoffReport report, string filePath, QuantityCsvHeaders? headers = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string csv = ExportCsv(report, headers);
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, csv, Utf8WithBom);
            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Preserve the original failure exception.
            }
            throw;
        }
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }

    private sealed class LayerAccumulator(string layerName, CadColor layerColor)
    {
        public string LayerName { get; } = layerName;
        public CadColor LayerColor { get; } = layerColor;
        public int EntityCount { get; set; }
        public int LinearCount { get; set; }
        public int ClosedShapeCount { get; set; }
        public int HatchCount { get; set; }
        public int AnnotationCount { get; set; }
        public double TotalLengthMeters { get; set; }
        public double ClosedAreaSquareMeters { get; set; }
        public double HatchedAreaSquareMeters { get; set; }
    }
}
