using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SpearCAD.Core.Serialization;

/// <summary>
/// Summary returned by <see cref="DxfSerializer.ImportFromDxf"/> and file loaders.
/// </summary>
public sealed record DxfImportResult(
    CadDocument Document,
    int ImportedEntityCount,
    int SkippedEntityCount);

/// <summary>
/// Pure, zero-dependency ASCII DXF serializer (exports clean DXF R2000 / AC1015,
/// imports R12/R2000+ DXF including LINE, LWPOLYLINE, POLYLINE+VERTEX, CIRCLE, ARC,
/// TEXT/MTEXT, DIMENSION, and HATCH boundaries).
/// </summary>
public static partial class DxfSerializer
{
    public const string FileExtension = ".dxf";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly (int Aci, byte R, byte G, byte B)[] StandardAciColors =
    [
        (1, 255, 59, 48),    // Red
        (2, 255, 204, 0),    // Yellow
        (3, 52, 199, 89),    // Green
        (4, 56, 189, 248),   // Cyan
        (5, 59, 130, 246),   // Blue
        (6, 217, 70, 239),   // Magenta
        (7, 255, 255, 255),  // White / Adaptive
        (8, 148, 163, 184),  // Gray
        (9, 203, 213, 225),  // Light Gray
        (30, 249, 115, 22),  // Orange
        (40, 245, 158, 11),  // Amber
        (140, 20, 184, 166)  // Teal
    ];

    public static string ExportToDxf(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.EnsureDefaultLayerConsistency();

        var sb = new StringBuilder(16_384);
        BoundingBox2D extents = document.GetExtents();
        Point2D extMin = extents.IsEmpty ? new Point2D(0, 0) : extents.Min;
        Point2D extMax = extents.IsEmpty ? new Point2D(10, 10) : extents.Max;

        // HEADER
        Pair(sb, 0, "SECTION");
        Pair(sb, 2, "HEADER");
        Pair(sb, 9, "$ACADVER");
        Pair(sb, 1, "AC1015");
        Pair(sb, 9, "$DWGCODEPAGE");
        Pair(sb, 3, "ANSI_1252");
        Pair(sb, 9, "$INSUNITS");
        Pair(sb, 70, "6"); // Meters
        Pair(sb, 9, "$EXTMIN");
        Pair(sb, 10, extMin.X);
        Pair(sb, 20, extMin.Y);
        Pair(sb, 30, 0.0);
        Pair(sb, 9, "$EXTMAX");
        Pair(sb, 10, extMax.X);
        Pair(sb, 20, extMax.Y);
        Pair(sb, 30, 0.0);
        Pair(sb, 0, "ENDSEC");

        // TABLES (LTYPE + LAYER)
        Pair(sb, 0, "SECTION");
        Pair(sb, 2, "TABLES");
        WriteLineTypeTable(sb);
        WriteLayerTable(sb, document.Layers);
        Pair(sb, 0, "ENDSEC");

        // ENTITIES
        Pair(sb, 0, "SECTION");
        Pair(sb, 2, "ENTITIES");
        foreach (CadEntity entity in document.Entities)
        {
            WriteEntity(sb, entity);
        }
        Pair(sb, 0, "ENDSEC");

        Pair(sb, 0, "EOF");
        return sb.ToString();
    }

    public static void SaveToFile(CadDocument document, string filePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string dxf = ExportToDxf(document);
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, dxf, Utf8NoBom);
            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    public static async Task SaveToFileAsync(CadDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string dxf = ExportToDxf(document);
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, dxf, Utf8NoBom, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    public static DxfImportResult LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string content = File.ReadAllText(filePath, Encoding.UTF8);
        return ImportFromDxf(content);
    }

    public static async Task<DxfImportResult> LoadFromFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string content = await File.ReadAllTextAsync(filePath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        return ImportFromDxf(content);
    }

    public static DxfImportResult ImportFromDxf(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        List<(int Code, string Value)> pairs = ReadPairs(content);
        var document = new CadDocument
        {
            Layers = [new CadLayer(CadLayer.DefaultLayerName, CadColor.FromRgb(255, 255, 255), 0.25, LineType.Continuous, isVisible: true, isLocked: false, isAdaptiveColor: true)],
            ActiveLayerName = CadLayer.DefaultLayerName
        };

        int importedCount = 0;
        int skippedCount = 0;

        string? currentSection = null;
        string? currentTable = null;

        for (int i = 0; i < pairs.Count; i++)
        {
            (int code, string value) = pairs[i];
            if (code != 0)
            {
                continue;
            }

            string tag = value.Trim().ToUpperInvariant();
            if (tag == "EOF")
            {
                break;
            }

            if (tag == "SECTION")
            {
                if (i + 1 < pairs.Count && pairs[i + 1].Code == 2)
                {
                    currentSection = pairs[i + 1].Value.Trim().ToUpperInvariant();
                    i++;
                }
                continue;
            }

            if (tag == "ENDSEC")
            {
                currentSection = null;
                currentTable = null;
                continue;
            }

            if (currentSection == "TABLES")
            {
                if (tag == "TABLE")
                {
                    if (i + 1 < pairs.Count && pairs[i + 1].Code == 2)
                    {
                        currentTable = pairs[i + 1].Value.Trim().ToUpperInvariant();
                        i++;
                    }
                    continue;
                }

                if (tag == "ENDTAB")
                {
                    currentTable = null;
                    continue;
                }

                if (currentTable == "LAYER" && tag == "LAYER")
                {
                    List<(int Code, string Value)> record = CollectRecord(pairs, ref i);
                    TryImportLayer(document, record);
                }
                continue;
            }

            if (currentSection == "ENTITIES")
            {
                List<(int Code, string Value)> record = CollectRecord(pairs, ref i);

                if (tag == "POLYLINE")
                {
                    var vertices = new List<Point2D>();
                    while (i + 1 < pairs.Count && pairs[i + 1].Code == 0)
                    {
                        string nextTag = pairs[i + 1].Value.Trim().ToUpperInvariant();
                        if (nextTag == "VERTEX")
                        {
                            i++;
                            List<(int Code, string Value)> vRec = CollectRecord(pairs, ref i);
                            if (TryReadPoint10_20(vRec, out Point2D pt))
                            {
                                vertices.Add(pt);
                            }
                        }
                        else if (nextTag == "SEQEND")
                        {
                            i++;
                            _ = CollectRecord(pairs, ref i);
                            break;
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (vertices.Count >= 2)
                    {
                        int flags = GetInt(record, 70, 0);
                        bool isClosed = (flags & 1) != 0;
                        var poly = new PolylineEntity(vertices, isClosed);
                        ApplyEntityCommonProps(document, poly, record);
                        document.Entities.Add(poly);
                        importedCount++;
                    }
                    else
                    {
                        skippedCount++;
                    }
                    continue;
                }

                CadEntity? parsed = tag switch
                {
                    "LINE" => ParseLine(record),
                    "LWPOLYLINE" => ParseLwPolyline(record),
                    "CIRCLE" => ParseCircle(record),
                    "ARC" => ParseArc(record),
                    "TEXT" => ParseText(record),
                    "MTEXT" => ParseMText(record),
                    "DIMENSION" => ParseDimension(record),
                    "HATCH" => ParseHatch(record),
                    _ => null
                };

                if (parsed is not null)
                {
                    ApplyEntityCommonProps(document, parsed, record);
                    document.Entities.Add(parsed);
                    importedCount++;
                }
                else if (tag != "SEQEND" && tag != "VERTEX")
                {
                    skippedCount++;
                }
            }
        }

        document.EnsureDefaultLayerConsistency();
        return new DxfImportResult(document, importedCount, skippedCount);
    }

    private static void WriteLineTypeTable(StringBuilder sb)
    {
        Pair(sb, 0, "TABLE");
        Pair(sb, 2, "LTYPE");
        Pair(sb, 70, "3");

        // CONTINUOUS
        Pair(sb, 0, "LTYPE");
        Pair(sb, 2, "CONTINUOUS");
        Pair(sb, 70, "0");
        Pair(sb, 3, "Solid line");
        Pair(sb, 72, "65");
        Pair(sb, 73, "0");
        Pair(sb, 40, 0.0);

        // DASHED
        Pair(sb, 0, "LTYPE");
        Pair(sb, 2, "DASHED");
        Pair(sb, 70, "0");
        Pair(sb, 3, "Dashed __ __ __");
        Pair(sb, 72, "65");
        Pair(sb, 73, "2");
        Pair(sb, 40, 0.45);
        Pair(sb, 49, 0.30);
        Pair(sb, 49, -0.15);

        // CENTER
        Pair(sb, 0, "LTYPE");
        Pair(sb, 2, "CENTER");
        Pair(sb, 70, "0");
        Pair(sb, 3, "Center ____ _ ____");
        Pair(sb, 72, "65");
        Pair(sb, 73, "4");
        Pair(sb, 40, 0.90);
        Pair(sb, 49, 0.50);
        Pair(sb, 49, -0.15);
        Pair(sb, 49, 0.10);
        Pair(sb, 49, -0.15);

        Pair(sb, 0, "ENDTAB");
    }

    private static void WriteLayerTable(StringBuilder sb, IReadOnlyList<CadLayer> layers)
    {
        Pair(sb, 0, "TABLE");
        Pair(sb, 2, "LAYER");
        Pair(sb, 70, layers.Count.ToString(CultureInfo.InvariantCulture));

        foreach (CadLayer layer in layers)
        {
            int flags = layer.IsLocked ? 4 : 0;
            int aci = layer.IsAdaptiveColor ? 7 : FindClosestAci(layer.Color);
            int signedAci = layer.IsVisible ? aci : -aci;

            Pair(sb, 0, "LAYER");
            Pair(sb, 2, layer.Name);
            Pair(sb, 70, flags.ToString(CultureInfo.InvariantCulture));
            Pair(sb, 62, signedAci.ToString(CultureInfo.InvariantCulture));
            if (!layer.IsAdaptiveColor)
            {
                Pair(sb, 420, ToTrueColorInt(layer.Color).ToString(CultureInfo.InvariantCulture));
            }
            Pair(sb, 6, ToDxfLineType(layer.LineType));
            Pair(sb, 370, ((int)Math.Round(layer.LineWeight * 100.0)).ToString(CultureInfo.InvariantCulture));
        }

        Pair(sb, 0, "ENDTAB");
    }

    private static void WriteEntity(StringBuilder sb, CadEntity entity)
    {
        switch (entity)
        {
            case LineEntity line:
                Pair(sb, 0, "LINE");
                WriteCommonEntityProps(sb, line);
                Pair(sb, 10, line.Start.X);
                Pair(sb, 20, line.Start.Y);
                Pair(sb, 30, 0.0);
                Pair(sb, 11, line.End.X);
                Pair(sb, 21, line.End.Y);
                Pair(sb, 31, 0.0);
                break;

            case RectangleEntity rect:
                Pair(sb, 0, "LWPOLYLINE");
                WriteCommonEntityProps(sb, rect);
                Pair(sb, 90, "4");
                Pair(sb, 70, "1");
                WriteLwVertex(sb, rect.BottomLeft);
                WriteLwVertex(sb, rect.BottomRight);
                WriteLwVertex(sb, rect.TopRight);
                WriteLwVertex(sb, rect.TopLeft);
                break;

            case PolylineEntity poly when poly.Vertices.Count >= 2:
                Pair(sb, 0, "LWPOLYLINE");
                WriteCommonEntityProps(sb, poly);
                Pair(sb, 90, poly.Vertices.Count.ToString(CultureInfo.InvariantCulture));
                Pair(sb, 70, poly.IsClosed ? "1" : "0");
                foreach (Point2D v in poly.Vertices)
                {
                    WriteLwVertex(sb, v);
                }
                break;

            case CircleEntity circle:
                Pair(sb, 0, "CIRCLE");
                WriteCommonEntityProps(sb, circle);
                Pair(sb, 10, circle.Center.X);
                Pair(sb, 20, circle.Center.Y);
                Pair(sb, 30, 0.0);
                Pair(sb, 40, circle.Radius);
                break;

            case ArcEntity arc:
                {
                    // DXF ARC always sweeps CCW from code 50 to code 51.
                    double startDeg;
                    double endDeg;
                    if (arc.SweepAngle >= 0.0)
                    {
                        startDeg = GeometryMath.NormalizeDegrees(GeometryMath.RadiansToDegrees(arc.StartAngle));
                        endDeg = GeometryMath.NormalizeDegrees(GeometryMath.RadiansToDegrees(arc.StartAngle + arc.SweepAngle));
                    }
                    else
                    {
                        startDeg = GeometryMath.NormalizeDegrees(GeometryMath.RadiansToDegrees(arc.StartAngle + arc.SweepAngle));
                        endDeg = GeometryMath.NormalizeDegrees(GeometryMath.RadiansToDegrees(arc.StartAngle));
                    }

                    Pair(sb, 0, "ARC");
                    WriteCommonEntityProps(sb, arc);
                    Pair(sb, 10, arc.Center.X);
                    Pair(sb, 20, arc.Center.Y);
                    Pair(sb, 30, 0.0);
                    Pair(sb, 40, arc.Radius);
                    Pair(sb, 50, startDeg);
                    Pair(sb, 51, endDeg);
                    break;
                }

            case TextEntity text:
                {
                    string sanitized = text.Content.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
                    int alignCode = text.Alignment switch
                    {
                        TextAlignment.Center => 1,
                        TextAlignment.Right => 2,
                        _ => 0
                    };

                    Pair(sb, 0, "TEXT");
                    WriteCommonEntityProps(sb, text);
                    Pair(sb, 10, text.InsertionPoint.X);
                    Pair(sb, 20, text.InsertionPoint.Y);
                    Pair(sb, 30, 0.0);
                    Pair(sb, 40, text.TextHeight);
                    Pair(sb, 1, sanitized);
                    Pair(sb, 50, GeometryMath.NormalizeDegrees(GeometryMath.RadiansToDegrees(text.RotationRadians)));
                    Pair(sb, 72, alignCode.ToString(CultureInfo.InvariantCulture));
                    if (alignCode != 0)
                    {
                        Pair(sb, 11, text.InsertionPoint.X);
                        Pair(sb, 21, text.InsertionPoint.Y);
                        Pair(sb, 31, 0.0);
                    }
                    break;
                }

            case DimensionEntity dim:
                {
                    int dimType = dim.Mode == DimensionMode.Aligned ? 1 : 0;
                    double dimAngle = dim.Mode == DimensionMode.Vertical ? 90.0 : 0.0;

                    Pair(sb, 0, "DIMENSION");
                    WriteCommonEntityProps(sb, dim);
                    Pair(sb, 10, dim.DimensionLinePoint.X);
                    Pair(sb, 20, dim.DimensionLinePoint.Y);
                    Pair(sb, 30, 0.0);
                    Pair(sb, 13, dim.Point1.X);
                    Pair(sb, 23, dim.Point1.Y);
                    Pair(sb, 33, 0.0);
                    Pair(sb, 14, dim.Point2.X);
                    Pair(sb, 24, dim.Point2.Y);
                    Pair(sb, 34, 0.0);
                    Pair(sb, 70, dimType.ToString(CultureInfo.InvariantCulture));
                    Pair(sb, 50, dimAngle);
                    Pair(sb, 40, dim.TextHeight);
                    Pair(sb, 42, dim.MeasuredDistance);
                    Pair(sb, 1, dim.FormattedText);
                    break;
                }

            case HatchEntity hatch:
                WriteHatchEntity(sb, hatch);
                break;
        }
    }

    private static void WriteHatchEntity(StringBuilder sb, HatchEntity hatch)
    {
        if (!hatch.IsCircular && hatch.BoundaryVertices.Count < 3)
        {
            return;
        }

        Pair(sb, 0, "HATCH");
        WriteCommonEntityProps(sb, hatch);
        Pair(sb, 10, 0.0);
        Pair(sb, 20, 0.0);
        Pair(sb, 30, 0.0);
        Pair(sb, 2, ToDxfHatchPatternName(hatch.Pattern));
        Pair(sb, 70, hatch.Pattern == HatchPattern.Solid ? "1" : "0");
        Pair(sb, 71, "0");
        Pair(sb, 91, "1");

        if (hatch.IsCircular)
        {
            Point2D cc = hatch.CircleCenter!.Value;
            Pair(sb, 92, "0");
            Pair(sb, 93, "1");
            Pair(sb, 72, "2");
            Pair(sb, 10, cc.X);
            Pair(sb, 20, cc.Y);
            Pair(sb, 40, hatch.CircleRadius);
            Pair(sb, 50, 0.0);
            Pair(sb, 51, 360.0);
            Pair(sb, 73, "1");
        }
        else
        {
            Pair(sb, 92, "2");
            Pair(sb, 72, "0");
            Pair(sb, 73, "1");
            Pair(sb, 93, hatch.BoundaryVertices.Count.ToString(CultureInfo.InvariantCulture));
            foreach (Point2D v in hatch.BoundaryVertices)
            {
                WriteLwVertex(sb, v);
            }
        }

        Pair(sb, 97, "0");
        Pair(sb, 75, "0");
        Pair(sb, 76, "1");
        if (hatch.Pattern != HatchPattern.Solid)
        {
            Pair(sb, 52, GeometryMath.NormalizeDegrees(hatch.PatternAngleDegrees));
            Pair(sb, 41, hatch.PatternSpacing);
        }
        Pair(sb, 98, "0");
    }

    private static void WriteCommonEntityProps(StringBuilder sb, CadEntity entity)
    {
        string layerName = string.IsNullOrWhiteSpace(entity.LayerName)
            ? CadLayer.DefaultLayerName
            : entity.LayerName;
        Pair(sb, 8, layerName);

        if (entity.ColorOverride is CadColor color)
        {
            Pair(sb, 62, FindClosestAci(color).ToString(CultureInfo.InvariantCulture));
            Pair(sb, 420, ToTrueColorInt(color).ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void WriteLwVertex(StringBuilder sb, Point2D p)
    {
        Pair(sb, 10, p.X);
        Pair(sb, 20, p.Y);
    }

    private static void Pair(StringBuilder sb, int code, string value)
    {
        sb.Append(code.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        sb.Append(value).Append("\r\n");
    }

    private static void Pair(StringBuilder sb, int code, double value)
    {
        double clean = double.IsFinite(value) ? value : 0.0;
        sb.Append(code.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        sb.Append(clean.ToString("0.######", CultureInfo.InvariantCulture)).Append("\r\n");
    }

    private static List<(int Code, string Value)> ReadPairs(string content)
    {
        string[] lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var pairs = new List<(int, string)>(lines.Length / 2);

        for (int i = 0; i + 1 < lines.Length; i += 2)
        {
            string codeStr = lines[i].Trim();
            if (codeStr.Length == 0)
            {
                i--;
                continue;
            }

            if (int.TryParse(codeStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
            {
                pairs.Add((code, lines[i + 1]));
            }
        }

        return pairs;
    }

    private static List<(int Code, string Value)> CollectRecord(List<(int Code, string Value)> pairs, ref int index)
    {
        var record = new List<(int, string)>();
        while (index + 1 < pairs.Count && pairs[index + 1].Code != 0)
        {
            index++;
            record.Add(pairs[index]);
        }

        return record;
    }

    private static void TryImportLayer(CadDocument document, List<(int Code, string Value)> record)
    {
        string name = GetString(record, 2).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        int flags = GetInt(record, 70, 0);
        int rawAci = GetInt(record, 62, 7);
        bool isVisible = rawAci >= 0 && (flags & 1) == 0;
        bool isLocked = (flags & 4) != 0;
        int absAci = Math.Abs(rawAci);

        CadColor color;
        bool isAdaptive = false;
        if (TryGetInt(record, 420, out int trueColor))
        {
            color = FromTrueColorInt(trueColor);
        }
        else
        {
            color = AciToCadColor(absAci, out isAdaptive);
        }

        LineType lineType = FromDxfLineType(GetString(record, 6));
        int lwRaw = GetInt(record, 370, 25);
        double lineWeight = lwRaw > 0 ? Math.Clamp(lwRaw / 100.0, 0.10, 1.00) : 0.25;

        CadLayer? existing = document.GetLayer(name);
        if (existing is not null)
        {
            existing.Color = color;
            existing.LineType = lineType;
            existing.LineWeight = lineWeight;
            existing.IsVisible = isVisible;
            existing.IsLocked = isLocked;
            existing.IsAdaptiveColor = isAdaptive;
            return;
        }

        document.Layers.Add(new CadLayer(name, color, lineWeight, lineType, isVisible, isLocked, isAdaptive));
    }

    private static void ApplyEntityCommonProps(CadDocument document, CadEntity entity, List<(int Code, string Value)> record)
    {
        string layerName = GetString(record, 8).Trim();
        if (string.IsNullOrWhiteSpace(layerName))
        {
            layerName = CadLayer.DefaultLayerName;
        }

        if (document.GetLayer(layerName) is null)
        {
            document.Layers.Add(new CadLayer(layerName, CadColor.FromRgb(255, 255, 255), 0.25, LineType.Continuous, isVisible: true, isLocked: false, isAdaptiveColor: true));
        }

        entity.LayerName = layerName;

        if (TryGetInt(record, 420, out int trueColor))
        {
            entity.ColorOverride = FromTrueColorInt(trueColor);
        }
        else if (TryGetInt(record, 62, out int aci) && aci is > 0 and < 256)
        {
            entity.ColorOverride = AciToCadColor(aci, out _);
        }
    }

    private static LineEntity? ParseLine(List<(int Code, string Value)> record)
    {
        if (!TryGetDouble(record, 10, out double x1) ||
            !TryGetDouble(record, 20, out double y1) ||
            !TryGetDouble(record, 11, out double x2) ||
            !TryGetDouble(record, 21, out double y2))
        {
            return null;
        }

        return new LineEntity(new Point2D(x1, y1), new Point2D(x2, y2));
    }

    private static PolylineEntity? ParseLwPolyline(List<(int Code, string Value)> record)
    {
        var vertices = new List<Point2D>();
        double? pendingX = null;

        foreach ((int code, string value) in record)
        {
            if (code == 10 && TryParseDouble(value, out double x))
            {
                pendingX = x;
            }
            else if (code == 20 && pendingX.HasValue && TryParseDouble(value, out double y))
            {
                vertices.Add(new Point2D(pendingX.Value, y));
                pendingX = null;
            }
        }

        if (vertices.Count < 2)
        {
            return null;
        }

        bool isClosed = (GetInt(record, 70, 0) & 1) != 0;
        return new PolylineEntity(vertices, isClosed);
    }

    private static CircleEntity? ParseCircle(List<(int Code, string Value)> record)
    {
        if (!TryReadPoint10_20(record, out Point2D center) ||
            !TryGetDouble(record, 40, out double radius) ||
            radius <= 1e-6)
        {
            return null;
        }

        return new CircleEntity(center, radius);
    }

    private static ArcEntity? ParseArc(List<(int Code, string Value)> record)
    {
        if (!TryReadPoint10_20(record, out Point2D center) ||
            !TryGetDouble(record, 40, out double radius) ||
            radius <= 1e-6)
        {
            return null;
        }

        double startDeg = GetDouble(record, 50, 0.0);
        double endDeg = GetDouble(record, 51, 90.0);
        double startRad = GeometryMath.NormalizeAngle(GeometryMath.DegreesToRadians(startDeg));
        double endRad = GeometryMath.NormalizeAngle(GeometryMath.DegreesToRadians(endDeg));
        double sweep = GeometryMath.NormalizeAngle(endRad - startRad);
        if (sweep <= 1e-6)
        {
            sweep = GeometryMath.TwoPi;
        }

        return new ArcEntity(center, radius, startRad, sweep);
    }

    private static TextEntity? ParseText(List<(int Code, string Value)> record)
    {
        string content = GetString(record, 1);
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        int alignCode = GetInt(record, 72, 0);
        TextAlignment alignment = alignCode switch
        {
            1 or 4 => TextAlignment.Center,
            2 => TextAlignment.Right,
            _ => TextAlignment.Left
        };

        Point2D insert;
        if (alignCode != 0 &&
            TryGetDouble(record, 11, out double ax) &&
            TryGetDouble(record, 21, out double ay))
        {
            insert = new Point2D(ax, ay);
        }
        else if (!TryReadPoint10_20(record, out insert))
        {
            return null;
        }

        double height = Math.Max(0.05, GetDouble(record, 40, 0.25));
        double rotationRad = GeometryMath.DegreesToRadians(GetDouble(record, 50, 0.0));
        return new TextEntity(insert, content, height, rotationRad, alignment);
    }

    private static TextEntity? ParseMText(List<(int Code, string Value)> record)
    {
        if (!TryReadPoint10_20(record, out Point2D insert))
        {
            return null;
        }

        var sb = new StringBuilder();
        foreach ((int code, string value) in record)
        {
            if (code is 3 or 1)
            {
                sb.Append(value);
            }
        }

        string cleaned = CleanMText(sb.ToString());
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return null;
        }

        double height = Math.Max(0.05, GetDouble(record, 40, 0.25));
        double rotationRad = GeometryMath.DegreesToRadians(GetDouble(record, 50, 0.0));
        int attach = GetInt(record, 71, 1);
        TextAlignment alignment = attach switch
        {
            2 or 5 or 8 => TextAlignment.Center,
            3 or 6 or 9 => TextAlignment.Right,
            _ => TextAlignment.Left
        };

        return new TextEntity(insert, cleaned, height, rotationRad, alignment);
    }

    private static DimensionEntity? ParseDimension(List<(int Code, string Value)> record)
    {
        if (!TryReadPoint10_20(record, out Point2D dimLinePt) ||
            !TryGetDouble(record, 13, out double x1) ||
            !TryGetDouble(record, 23, out double y1) ||
            !TryGetDouble(record, 14, out double x2) ||
            !TryGetDouble(record, 24, out double y2))
        {
            return null;
        }

        int dimType = GetInt(record, 70, 0) & 7;
        double angle = GeometryMath.NormalizeDegrees(GetDouble(record, 50, 0.0));
        DimensionMode mode = dimType == 1
            ? DimensionMode.Aligned
            : (Math.Abs(angle - 90.0) < 1e-3 || Math.Abs(angle - 270.0) < 1e-3)
                ? DimensionMode.Vertical
                : DimensionMode.Horizontal;

        var dim = new DimensionEntity(new Point2D(x1, y1), new Point2D(x2, y2), dimLinePt, mode);
        if (TryGetDouble(record, 40, out double th) && th >= 0.05)
        {
            dim.TextHeight = th;
        }

        return dim;
    }

    private static HatchEntity? ParseHatch(List<(int Code, string Value)> record)
    {
        string patternName = GetString(record, 2).Trim();
        bool isSolid = GetInt(record, 70, 0) == 1 || string.Equals(patternName, "SOLID", StringComparison.OrdinalIgnoreCase);
        HatchPattern pattern = FromDxfHatchPatternName(patternName, isSolid);
        double spacing = Math.Max(0.01, GetDouble(record, 41, 0.15));
        double angleDeg = GeometryMath.NormalizeDegrees(GetDouble(record, 52, 0.0));

        bool inLoop = false;
        bool isPolylineLoop = false;
        int expectedVertices = 0;
        int edgeType = 0;
        var polyVertices = new List<Point2D>();
        double? pendingX = null;
        Point2D? circleCenter = null;
        double circleRadius = 0.0;

        foreach ((int code, string value) in record)
        {
            if (code == 92 && TryParseInt(value, out int pathFlags))
            {
                inLoop = true;
                isPolylineLoop = (pathFlags & 2) != 0;
                expectedVertices = 0;
                edgeType = 0;
                pendingX = null;
                continue;
            }

            if (code is 97 or 75 or 76 or 98)
            {
                inLoop = false;
                pendingX = null;
                continue;
            }

            if (!inLoop)
            {
                continue;
            }

            if (isPolylineLoop)
            {
                if (code == 93 && TryParseInt(value, out int count))
                {
                    expectedVertices = count;
                }
                else if (code == 10 && TryParseDouble(value, out double x) &&
                         (expectedVertices == 0 || polyVertices.Count < expectedVertices))
                {
                    pendingX = x;
                }
                else if (code == 20 && pendingX.HasValue && TryParseDouble(value, out double y))
                {
                    polyVertices.Add(new Point2D(pendingX.Value, y));
                    pendingX = null;
                    if (expectedVertices > 0 && polyVertices.Count >= expectedVertices)
                    {
                        inLoop = false;
                    }
                }
            }
            else
            {
                if (code == 72 && TryParseInt(value, out int et))
                {
                    edgeType = et;
                }
                else if (edgeType == 2)
                {
                    if (code == 10 && TryParseDouble(value, out double cx))
                    {
                        pendingX = cx;
                    }
                    else if (code == 20 && pendingX.HasValue && TryParseDouble(value, out double cy))
                    {
                        circleCenter = new Point2D(pendingX.Value, cy);
                        pendingX = null;
                    }
                    else if (code == 40 && TryParseDouble(value, out double r) && r > 1e-6)
                    {
                        circleRadius = r;
                    }
                }
            }
        }

        if (circleCenter.HasValue && circleRadius > 1e-6)
        {
            return new HatchEntity(circleCenter.Value, circleRadius, pattern, spacing, angleDeg);
        }

        if (polyVertices.Count >= 3)
        {
            return new HatchEntity(polyVertices, pattern, spacing, angleDeg);
        }

        return null;
    }

    private static string CleanMText(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        string s = raw.Replace("\\P", " ").Replace("\\~", " ").Replace("\\L", string.Empty).Replace("\\l", string.Empty);
        s = MTextFormatRegex().Replace(s, string.Empty);
        s = s.Replace("{", string.Empty).Replace("}", string.Empty);
        return s.Trim();
    }

    [GeneratedRegex(@"\\[fFcChHwWtTqQaAoOkK][^;]*;")]
    private static partial Regex MTextFormatRegex();

    private static string ToDxfLineType(LineType lineType) => lineType switch
    {
        LineType.Dashed => "DASHED",
        LineType.Center => "CENTER",
        _ => "CONTINUOUS"
    };

    private static LineType FromDxfLineType(string raw)
    {
        string upper = raw.Trim().ToUpperInvariant();
        if (upper.Contains("DASH", StringComparison.Ordinal) || upper.Contains("HIDDEN", StringComparison.Ordinal))
        {
            return LineType.Dashed;
        }

        if (upper.Contains("CENTER", StringComparison.Ordinal) || upper.Contains("AXIS", StringComparison.Ordinal))
        {
            return LineType.Center;
        }

        return LineType.Continuous;
    }

    private static string ToDxfHatchPatternName(HatchPattern pattern) => pattern switch
    {
        HatchPattern.Solid => "SOLID",
        HatchPattern.Diagonal45 => "ANSI31",
        HatchPattern.CrossGrid => "ANSI37",
        HatchPattern.ReinforcedConcrete => "ANSI32",
        HatchPattern.PlainConcrete => "AR-CONC",
        HatchPattern.Brick => "AR-BRSTD",
        HatchPattern.Earth => "EARTH",
        HatchPattern.Insulation => "INSUL",
        _ => "ANSI31"
    };

    private static HatchPattern FromDxfHatchPatternName(string name, bool isSolid)
    {
        if (isSolid)
        {
            return HatchPattern.Solid;
        }

        return name.Trim().ToUpperInvariant() switch
        {
            "SOLID" => HatchPattern.Solid,
            "ANSI37" or "NET" or "GRID" => HatchPattern.CrossGrid,
            "ANSI32" or "BETON_ARME" => HatchPattern.ReinforcedConcrete,
            "AR-CONC" or "CONC" or "GROS_BETON" => HatchPattern.PlainConcrete,
            "AR-BRSTD" or "BRICK" or "BRIQUE" => HatchPattern.Brick,
            "EARTH" or "TERRE" => HatchPattern.Earth,
            "INSUL" or "ISOLATION" => HatchPattern.Insulation,
            _ => HatchPattern.Diagonal45
        };
    }

    private static int FindClosestAci(CadColor color)
    {
        int bestAci = 7;
        int bestDist = int.MaxValue;
        foreach ((int aci, byte r, byte g, byte b) in StandardAciColors)
        {
            int dr = color.R - r;
            int dg = color.G - g;
            int db = color.B - b;
            int dist = dr * dr + dg * dg + db * db;
            if (dist < bestDist)
            {
                bestDist = dist;
                bestAci = aci;
            }
        }

        return bestAci;
    }

    private static CadColor AciToCadColor(int aci, out bool isAdaptive)
    {
        isAdaptive = false;
        if (aci == 7)
        {
            isAdaptive = true;
            return CadColor.FromRgb(255, 255, 255);
        }

        foreach ((int code, byte r, byte g, byte b) in StandardAciColors)
        {
            if (code == aci)
            {
                return CadColor.FromRgb(r, g, b);
            }
        }

        isAdaptive = true;
        return CadColor.FromRgb(226, 232, 240);
    }

    private static int ToTrueColorInt(CadColor color) => (color.R << 16) | (color.G << 8) | color.B;

    private static CadColor FromTrueColorInt(int value) =>
        CadColor.FromRgb((byte)((value >> 16) & 0xFF), (byte)((value >> 8) & 0xFF), (byte)(value & 0xFF));

    private static string GetString(List<(int Code, string Value)> record, int targetCode)
    {
        foreach ((int code, string value) in record)
        {
            if (code == targetCode)
            {
                return value;
            }
        }

        return string.Empty;
    }

    private static bool TryGetInt(List<(int Code, string Value)> record, int targetCode, out int result)
    {
        foreach ((int code, string value) in record)
        {
            if (code == targetCode && TryParseInt(value, out result))
            {
                return true;
            }
        }

        result = 0;
        return false;
    }

    private static int GetInt(List<(int Code, string Value)> record, int targetCode, int fallback) =>
        TryGetInt(record, targetCode, out int v) ? v : fallback;

    private static bool TryGetDouble(List<(int Code, string Value)> record, int targetCode, out double result)
    {
        foreach ((int code, string value) in record)
        {
            if (code == targetCode && TryParseDouble(value, out result))
            {
                return true;
            }
        }

        result = 0.0;
        return false;
    }

    private static double GetDouble(List<(int Code, string Value)> record, int targetCode, double fallback) =>
        TryGetDouble(record, targetCode, out double v) ? v : fallback;

    private static bool TryReadPoint10_20(List<(int Code, string Value)> record, out Point2D point)
    {
        if (TryGetDouble(record, 10, out double x) && TryGetDouble(record, 20, out double y))
        {
            point = new Point2D(x, y);
            return true;
        }

        point = default;
        return false;
    }

    private static bool TryParseInt(string raw, out int value) =>
        int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    private static bool TryParseDouble(string raw, out double value) =>
        double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value);

    private static void TryDeleteTempFile(string tempPath)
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
    }
}
