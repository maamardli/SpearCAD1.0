using System.Text.Json.Serialization;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Entities;

/// <summary>
/// Single-line multilingual text annotation (room labels, notes) with world-space height and rotation.
/// Rendered with SkiaSharp.HarfBuzz in the desktop app for connected Arabic ligature shaping.
/// </summary>
public sealed class TextEntity : CadEntity
{
    private double _textHeight = 0.30;

    public Point2D InsertionPoint { get; set; }
    public string Content { get; set; } = string.Empty;

    public double TextHeight
    {
        get => _textHeight;
        set => _textHeight = Math.Max(0.05, value);
    }

    public double RotationRadians { get; set; }

    /// <summary>
    /// Exact advance width in world meters populated by HarfBuzz shaping in the app layer.
    /// When null, <see cref="EffectiveWidthWorld"/> falls back to a clean geometric estimate.
    /// </summary>
    public double? MeasuredWidthWorld { get; set; }

    public TextEntity()
    {
    }

    public TextEntity(
        Point2D insertionPoint,
        string content,
        double textHeight = 0.30,
        double rotationRadians = 0.0)
    {
        InsertionPoint = insertionPoint;
        Content = content;
        TextHeight = textHeight;
        RotationRadians = rotationRadians;
    }

    [JsonIgnore]
    public double EffectiveWidthWorld => MeasuredWidthWorld is > 1e-6
        ? MeasuredWidthWorld.Value
        : Math.Max(TextHeight * 0.6, (Content?.Length ?? 0) * TextHeight * 0.58);

    /// <summary>
    /// Returns the 4 world-space corners [BottomLeft, BottomRight, TopRight, TopLeft] of the shaped text box.
    /// </summary>
    public IReadOnlyList<Point2D> GetBoundingCorners()
    {
        double w = EffectiveWidthWorld;
        double descender = TextHeight * 0.22;
        double ascender = TextHeight * 0.95;

        Vector2D localBL = new(0.0, -descender);
        Vector2D localBR = new(w, -descender);
        Vector2D localTR = new(w, ascender);
        Vector2D localTL = new(0.0, ascender);

        return
        [
            InsertionPoint + localBL.Rotate(RotationRadians),
            InsertionPoint + localBR.Rotate(RotationRadians),
            InsertionPoint + localTR.Rotate(RotationRadians),
            InsertionPoint + localTL.Rotate(RotationRadians)
        ];
    }

    public override BoundingBox2D GetBoundingBox() => BoundingBox2D.FromPoints(GetBoundingCorners());

    public override bool HitTest(Point2D worldPoint, double worldTolerance)
    {
        Vector2D local = (worldPoint - InsertionPoint).Rotate(-RotationRadians);
        double w = EffectiveWidthWorld;
        double descender = TextHeight * 0.22;
        double ascender = TextHeight * 0.95;

        return local.X >= -worldTolerance &&
               local.X <= w + worldTolerance &&
               local.Y >= -descender - worldTolerance &&
               local.Y <= ascender + worldTolerance;
    }

    public override IReadOnlyList<Point2D> GetGripPoints() => [InsertionPoint];

    public override void MoveGripPoint(int gripIndex, Point2D newPosition)
    {
        if (gripIndex != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gripIndex));
        }

        InsertionPoint = newPosition;
    }

    public override CadEntity Clone()
    {
        var copy = new TextEntity(InsertionPoint, Content, TextHeight, RotationRadians)
        {
            MeasuredWidthWorld = MeasuredWidthWorld
        };
        CopyMetadataTo(copy);
        return copy;
    }

    public override void CopyStateFrom(CadEntity source)
    {
        if (source is not TextEntity other)
        {
            throw new ArgumentException("Source entity must be a TextEntity.", nameof(source));
        }

        InsertionPoint = other.InsertionPoint;
        Content = other.Content;
        TextHeight = other.TextHeight;
        RotationRadians = other.RotationRadians;
        MeasuredWidthWorld = other.MeasuredWidthWorld;
        CopyMetadataFrom(other);
    }
}
