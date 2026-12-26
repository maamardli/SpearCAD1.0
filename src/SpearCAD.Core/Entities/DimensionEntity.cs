using SpearCAD.Core.Geometry;
using System.Globalization;
using System.Text.Json.Serialization;

namespace SpearCAD.Core.Entities;

public enum DimensionMode
{
    Aligned,
    Horizontal,
    Vertical
}

/// <summary>
/// Precomputed world-space geometry for rendering and hit-testing an architectural linear dimension.
/// </summary>
public readonly record struct DimensionLayout(
    Point2D DimStart,
    Point2D DimEnd,
    Point2D Ext1Start,
    Point2D Ext1End,
    Point2D Ext2Start,
    Point2D Ext2End,
    Point2D Tick1A,
    Point2D Tick1B,
    Point2D Tick2A,
    Point2D Tick2B,
    Point2D TextAnchor,
    double TextAngleRadians,
    double MeasuredDistance,
    string FormattedText);

/// <summary>
/// Linear or aligned architectural dimension with extension lines, 45° ticks, and metric label.
/// </summary>
public sealed class DimensionEntity : CadEntity
{
    private double _textHeight = 0.22;

    public Point2D Point1 { get; set; }
    public Point2D Point2 { get; set; }
    public Point2D DimensionLinePoint { get; set; }
    public DimensionMode Mode { get; set; } = DimensionMode.Aligned;

    public double TextHeight
    {
        get => _textHeight;
        set
        {
            if (double.IsFinite(value))
            {
                _textHeight = Math.Max(0.05, value);
            }
        }
    }

    public string UnitSuffix { get; set; } = "m";

    /// <summary>
    /// When false (architectural default), formats clean values like "3.90" instead of "3.90 m".
    /// </summary>
    public bool ShowUnitSuffix { get; set; } = false;

    public DimensionEntity()
    {
    }

    public DimensionEntity(
        Point2D point1,
        Point2D point2,
        Point2D dimensionLinePoint,
        DimensionMode mode = DimensionMode.Aligned)
    {
        Point1 = point1;
        Point2 = point2;
        DimensionLinePoint = dimensionLinePoint;
        Mode = mode;
    }

    [JsonIgnore]
    public double MeasuredDistance => ComputeLayout().MeasuredDistance;

    [JsonIgnore]
    public string FormattedText => ComputeLayout().FormattedText;

    public DimensionLayout ComputeLayout()
    {
        Point2D d1;
        Point2D d2;

        switch (Mode)
        {
            case DimensionMode.Horizontal:
                d1 = new Point2D(Point1.X, DimensionLinePoint.Y);
                d2 = new Point2D(Point2.X, DimensionLinePoint.Y);
                break;

            case DimensionMode.Vertical:
                d1 = new Point2D(DimensionLinePoint.X, Point1.Y);
                d2 = new Point2D(DimensionLinePoint.X, Point2.Y);
                break;

            default:
                {
                    Vector2D v = Point2 - Point1;
                    Vector2D u = v.Length > 1e-9 ? v.Normalized() : Vector2D.UnitX;
                    Vector2D n = u.Perpendicular();
                    double offset = (DimensionLinePoint - Point1).Dot(n);
                    d1 = Point1 + n * offset;
                    d2 = Point2 + n * offset;
                    break;
                }
        }

        double measured = d1.DistanceTo(d2);
        Vector2D dimDir = measured > 1e-9
            ? (d2 - d1).Normalized()
            : (Mode == DimensionMode.Vertical ? Vector2D.UnitY : Vector2D.UnitX);

        (Point2D ext1Start, Point2D ext1End) = ComputeExtensionLine(Point1, d1);
        (Point2D ext2Start, Point2D ext2End) = ComputeExtensionLine(Point2, d2);

        double tickHalf = Math.Clamp(TextHeight * 0.42, 0.05, 0.14);
        Vector2D tickVec = dimDir.Rotate(Math.PI * 0.25) * tickHalf;
        Point2D tick1A = d1 - tickVec;
        Point2D tick1B = d1 + tickVec;
        Point2D tick2A = d2 - tickVec;
        Point2D tick2B = d2 + tickVec;

        // Keep label parallel to the dimension line and always right-side-up for legibility.
        double textAngle = GeometryMath.NormalizeAngle(dimDir.Angle);
        if (textAngle > Math.PI * 0.5 + 1e-6 && textAngle <= Math.PI * 1.5 + 1e-6)
        {
            textAngle = GeometryMath.NormalizeAngle(textAngle - Math.PI);
        }

        Vector2D upNormal = Vector2D.FromAngle(textAngle).Perpendicular();
        Point2D mid = d1.MidpointTo(d2);
        Point2D textAnchor = mid + upNormal * (TextHeight * 0.35);

        string suffix = string.IsNullOrWhiteSpace(UnitSuffix) ? "m" : UnitSuffix.Trim();
        string formatted = ShowUnitSuffix
            ? string.Format(CultureInfo.InvariantCulture, "{0:F2} {1}", measured, suffix)
            : string.Format(CultureInfo.InvariantCulture, "{0:F2}", measured);

        return new DimensionLayout(
            d1, d2,
            ext1Start, ext1End,
            ext2Start, ext2End,
            tick1A, tick1B,
            tick2A, tick2B,
            textAnchor,
            textAngle,
            measured,
            formatted);
    }

    private static (Point2D Start, Point2D End) ComputeExtensionLine(Point2D origin, Point2D dimPoint)
    {
        const double originGap = 0.06;
        const double overshoot = 0.08;

        Vector2D extVec = dimPoint - origin;
        double extLen = extVec.Length;
        if (extLen <= 1e-6)
        {
            return (origin, dimPoint);
        }

        Vector2D extDir = extVec / extLen;
        Point2D start = extLen > originGap ? origin + extDir * originGap : origin;
        Point2D end = dimPoint + extDir * overshoot;
        return (start, end);
    }

    public override BoundingBox2D GetBoundingBox()
    {
        DimensionLayout layout = ComputeLayout();
        double halfTextW = EstimateHalfTextWidth(layout.FormattedText);
        Vector2D textDir = Vector2D.FromAngle(layout.TextAngleRadians);
        Vector2D textUp = textDir.Perpendicular();

        BoundingBox2D box = BoundingBox2D.FromPoints(
            Point1,
            Point2,
            layout.DimStart,
            layout.DimEnd,
            layout.Ext1End,
            layout.Ext2End,
            layout.Tick1A,
            layout.Tick1B,
            layout.Tick2A,
            layout.Tick2B,
            layout.TextAnchor - textDir * halfTextW - textUp * (TextHeight * 0.2),
            layout.TextAnchor + textDir * halfTextW - textUp * (TextHeight * 0.2),
            layout.TextAnchor + textDir * halfTextW + textUp * (TextHeight * 0.9),
            layout.TextAnchor - textDir * halfTextW + textUp * (TextHeight * 0.9));
        return box.Inflate(TextHeight * 0.15);
    }

    public override bool HitTest(Point2D worldPoint, double worldTolerance)
    {
        DimensionLayout layout = ComputeLayout();
        if (GeometryMath.DistancePointToSegment(worldPoint, layout.DimStart, layout.DimEnd) <= worldTolerance ||
            GeometryMath.DistancePointToSegment(worldPoint, layout.Ext1Start, layout.Ext1End) <= worldTolerance ||
            GeometryMath.DistancePointToSegment(worldPoint, layout.Ext2Start, layout.Ext2End) <= worldTolerance)
        {
            return true;
        }

        double halfTextW = EstimateHalfTextWidth(layout.FormattedText);
        Vector2D local = (worldPoint - layout.TextAnchor).Rotate(-layout.TextAngleRadians);
        return Math.Abs(local.X) <= halfTextW + worldTolerance &&
               local.Y >= -TextHeight * 0.25 - worldTolerance &&
               local.Y <= TextHeight * 0.95 + worldTolerance;
    }

    private double EstimateHalfTextWidth(string formattedText) =>
        Math.Max(TextHeight * 0.6, (formattedText?.Length ?? 0) * TextHeight * 0.34);

    public override IReadOnlyList<Point2D> GetGripPoints()
    {
        DimensionLayout layout = ComputeLayout();
        return [Point1, Point2, layout.DimStart.MidpointTo(layout.DimEnd)];
    }

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        switch (gripIndex)
        {
            case 0:
                Point1 = newPosition;
                break;
            case 1:
                Point2 = newPosition;
                break;
            case 2:
                DimensionLinePoint = newPosition;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }
    }

    public override CadEntity Clone()
    {
        var copy = new DimensionEntity(Point1, Point2, DimensionLinePoint, Mode)
        {
            TextHeight = TextHeight,
            UnitSuffix = UnitSuffix,
            ShowUnitSuffix = ShowUnitSuffix
        };
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not DimensionEntity other)
        {
            throw new ArgumentException("Source entity must be a DimensionEntity.", nameof(source));
        }

        Point1 = other.Point1;
        Point2 = other.Point2;
        DimensionLinePoint = other.DimensionLinePoint;
        Mode = other.Mode;
        TextHeight = other.TextHeight;
        UnitSuffix = other.UnitSuffix;
        ShowUnitSuffix = other.ShowUnitSuffix;
        CopyMetadataFrom(other);
    }
}
