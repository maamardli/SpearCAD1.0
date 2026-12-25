using System.Text.Json.Serialization;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Entities;

/// <summary>
/// Horizontal and vertical anchor alignment for <see cref="TextEntity"/>.
/// </summary>
public enum TextAlignment
{
    Left,
    Center,
    Right
}

/// <summary>
/// Single-line multilingual text annotation (room labels, notes, axis bubbles) with world-space height and rotation.
/// Rendered with SkiaSharp.HarfBuzz in the desktop app for connected Arabic ligature shaping.
/// </summary>
public sealed class TextEntity : CadEntity
{
    private double _textHeight = 0.30;
    private string _content = string.Empty;

    public Point2D InsertionPoint { get; set; }

    public string Content
    {
        get => _content;
        set
        {
            string next = value ?? string.Empty;
            if (!string.Equals(_content, next, StringComparison.Ordinal))
            {
                _content = next;
                MeasuredWidthWorld = null;
            }
        }
    }

    public double TextHeight
    {
        get => _textHeight;
        set
        {
            if (double.IsFinite(value))
            {
                double next = Math.Max(0.05, value);
                if (Math.Abs(_textHeight - next) > 1e-9)
                {
                    _textHeight = next;
                    MeasuredWidthWorld = null;
                }
            }
        }
    }

    public double RotationRadians { get; set; }

    public TextAlignment Alignment { get; set; } = TextAlignment.Left;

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
        double rotationRadians = 0.0,
        TextAlignment alignment = TextAlignment.Left)
    {
        InsertionPoint = insertionPoint;
        Content = content;
        TextHeight = textHeight;
        RotationRadians = rotationRadians;
        Alignment = alignment;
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
        (double minX, double maxX, double minY, double maxY) = GetLocalBounds();

        Vector2D localBL = new(minX, minY);
        Vector2D localBR = new(maxX, minY);
        Vector2D localTR = new(maxX, maxY);
        Vector2D localTL = new(minX, maxY);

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
        (double minX, double maxX, double minY, double maxY) = GetLocalBounds();

        return local.X >= minX - worldTolerance &&
               local.X <= maxX + worldTolerance &&
               local.Y >= minY - worldTolerance &&
               local.Y <= maxY + worldTolerance;
    }

    private (double MinX, double MaxX, double MinY, double MaxY) GetLocalBounds()
    {
        double w = EffectiveWidthWorld;
        return Alignment switch
        {
            TextAlignment.Center => (-w * 0.5, w * 0.5, -TextHeight * 0.5, TextHeight * 0.5),
            TextAlignment.Right => (-w, 0.0, -TextHeight * 0.22, TextHeight * 0.95),
            _ => (0.0, w, -TextHeight * 0.22, TextHeight * 0.95)
        };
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
        var copy = new TextEntity(InsertionPoint, Content, TextHeight, RotationRadians, Alignment)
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
        Alignment = other.Alignment;
        MeasuredWidthWorld = other.MeasuredWidthWorld;
        CopyMetadataFrom(other);
    }
}
