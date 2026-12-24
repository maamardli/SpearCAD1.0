using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Pure geometric transformations (Translate, Rotate, Mirror) across all SpearCAD entity types,
/// plus reversible command-building helpers.
/// </summary>
public static class GeometryTransformEngine
{
    public static CadEntity Translate(CadEntity entity, Vector2D delta)
    {
        ArgumentNullException.ThrowIfNull(entity);
        CadEntity copy = entity.Clone();

        switch (copy)
        {
            case LineEntity line:
                line.Start += delta;
                line.End += delta;
                break;

            case RectangleEntity rect:
                rect.Corner += delta;
                break;

            case PolylineEntity poly:
                for (int i = 0; i < poly.Vertices.Count; i++)
                {
                    poly.Vertices[i] += delta;
                }
                break;

            case CircleEntity circle:
                circle.Center += delta;
                break;

            case ArcEntity arc:
                arc.Center += delta;
                break;

            case DimensionEntity dim:
                dim.Point1 += delta;
                dim.Point2 += delta;
                dim.DimensionLinePoint += delta;
                break;

            case TextEntity text:
                text.InsertionPoint += delta;
                break;

            case HatchEntity hatch:
                if (hatch.IsCircular)
                {
                    hatch.CircleCenter = hatch.CircleCenter!.Value + delta;
                }
                else
                {
                    for (int i = 0; i < hatch.BoundaryVertices.Count; i++)
                    {
                        hatch.BoundaryVertices[i] += delta;
                    }
                }
                break;

            default:
                throw new NotSupportedException($"Translation is not supported for {entity.GetType().Name}.");
        }

        return copy;
    }

    public static CadEntity Rotate(CadEntity entity, Point2D center, double angleRadians)
    {
        ArgumentNullException.ThrowIfNull(entity);

        switch (entity)
        {
            case LineEntity line:
            {
                var copy = (LineEntity)line.Clone();
                copy.Start = GeometryMath.RotatePoint(line.Start, center, angleRadians);
                copy.End = GeometryMath.RotatePoint(line.End, center, angleRadians);
                return copy;
            }

            case RectangleEntity rect:
            {
                Point2D[] corners =
                [
                    GeometryMath.RotatePoint(rect.BottomLeft, center, angleRadians),
                    GeometryMath.RotatePoint(rect.BottomRight, center, angleRadians),
                    GeometryMath.RotatePoint(rect.TopRight, center, angleRadians),
                    GeometryMath.RotatePoint(rect.TopLeft, center, angleRadians)
                ];

                if (IsOrthogonalAngle(angleRadians))
                {
                    BoundingBox2D box = BoundingBox2D.FromPoints(corners);
                    var rotatedRect = new RectangleEntity(box.Min, box.Width, box.Height)
                    {
                        LayerName = rect.LayerName,
                        ColorOverride = rect.ColorOverride,
                        GroupId = rect.GroupId
                    };
                    return rotatedRect;
                }

                return new PolylineEntity(corners, isClosed: true)
                {
                    LayerName = rect.LayerName,
                    ColorOverride = rect.ColorOverride,
                    GroupId = rect.GroupId
                };
            }

            case PolylineEntity poly:
            {
                var copy = (PolylineEntity)poly.Clone();
                for (int i = 0; i < copy.Vertices.Count; i++)
                {
                    copy.Vertices[i] = GeometryMath.RotatePoint(copy.Vertices[i], center, angleRadians);
                }
                return copy;
            }

            case CircleEntity circle:
            {
                var copy = (CircleEntity)circle.Clone();
                copy.Center = GeometryMath.RotatePoint(circle.Center, center, angleRadians);
                return copy;
            }

            case ArcEntity arc:
            {
                var copy = (ArcEntity)arc.Clone();
                copy.Center = GeometryMath.RotatePoint(arc.Center, center, angleRadians);
                copy.StartAngle = GeometryMath.NormalizeAngle(arc.StartAngle + angleRadians);
                return copy;
            }

            case DimensionEntity dim:
            {
                var copy = (DimensionEntity)dim.Clone();
                copy.Point1 = GeometryMath.RotatePoint(dim.Point1, center, angleRadians);
                copy.Point2 = GeometryMath.RotatePoint(dim.Point2, center, angleRadians);
                copy.DimensionLinePoint = GeometryMath.RotatePoint(dim.DimensionLinePoint, center, angleRadians);

                if (copy.Mode is DimensionMode.Horizontal or DimensionMode.Vertical)
                {
                    if (Math.Abs(Math.Cos(angleRadians)) <= 1e-6)
                    {
                        copy.Mode = copy.Mode == DimensionMode.Horizontal
                            ? DimensionMode.Vertical
                            : DimensionMode.Horizontal;
                    }
                    else if (Math.Abs(Math.Sin(angleRadians)) > 1e-6)
                    {
                        copy.Mode = DimensionMode.Aligned;
                    }
                }

                return copy;
            }

            case TextEntity text:
            {
                var copy = (TextEntity)text.Clone();
                copy.InsertionPoint = GeometryMath.RotatePoint(text.InsertionPoint, center, angleRadians);
                copy.RotationRadians = GeometryMath.NormalizeAngle(text.RotationRadians + angleRadians);
                return copy;
            }

            case HatchEntity hatch:
            {
                var copy = (HatchEntity)hatch.Clone();
                if (copy.IsCircular)
                {
                    copy.CircleCenter = GeometryMath.RotatePoint(hatch.CircleCenter!.Value, center, angleRadians);
                }
                else
                {
                    for (int i = 0; i < copy.BoundaryVertices.Count; i++)
                    {
                        copy.BoundaryVertices[i] = GeometryMath.RotatePoint(copy.BoundaryVertices[i], center, angleRadians);
                    }
                }

                copy.PatternAngleDegrees = GeometryMath.NormalizeDegrees(
                    hatch.PatternAngleDegrees + GeometryMath.RadiansToDegrees(angleRadians));
                return copy;
            }

            default:
                throw new NotSupportedException($"Rotation is not supported for {entity.GetType().Name}.");
        }
    }

    public static CadEntity Mirror(CadEntity entity, Point2D axisStart, Point2D axisEnd)
    {
        ArgumentNullException.ThrowIfNull(entity);

        Vector2D axis = axisEnd - axisStart;
        if (axis.LengthSquared <= 1e-18)
        {
            return entity.Clone();
        }

        Vector2D axisDir = axis.Normalized();
        double axisAngle = axisDir.Angle;

        switch (entity)
        {
            case LineEntity line:
            {
                var copy = (LineEntity)line.Clone();
                copy.Start = GeometryMath.MirrorPoint(line.Start, axisStart, axisEnd);
                copy.End = GeometryMath.MirrorPoint(line.End, axisStart, axisEnd);
                return copy;
            }

            case RectangleEntity rect:
            {
                Point2D[] corners =
                [
                    GeometryMath.MirrorPoint(rect.BottomLeft, axisStart, axisEnd),
                    GeometryMath.MirrorPoint(rect.BottomRight, axisStart, axisEnd),
                    GeometryMath.MirrorPoint(rect.TopRight, axisStart, axisEnd),
                    GeometryMath.MirrorPoint(rect.TopLeft, axisStart, axisEnd)
                ];

                if (Math.Abs(axisDir.X) <= 1e-6 || Math.Abs(axisDir.Y) <= 1e-6)
                {
                    BoundingBox2D box = BoundingBox2D.FromPoints(corners);
                    return new RectangleEntity(box.Min, box.Width, box.Height)
                    {
                        LayerName = rect.LayerName,
                        ColorOverride = rect.ColorOverride,
                        GroupId = rect.GroupId
                    };
                }

                return new PolylineEntity(corners, isClosed: true)
                {
                    LayerName = rect.LayerName,
                    ColorOverride = rect.ColorOverride,
                    GroupId = rect.GroupId
                };
            }

            case PolylineEntity poly:
            {
                var copy = (PolylineEntity)poly.Clone();
                for (int i = 0; i < copy.Vertices.Count; i++)
                {
                    copy.Vertices[i] = GeometryMath.MirrorPoint(copy.Vertices[i], axisStart, axisEnd);
                }
                return copy;
            }

            case CircleEntity circle:
            {
                var copy = (CircleEntity)circle.Clone();
                copy.Center = GeometryMath.MirrorPoint(circle.Center, axisStart, axisEnd);
                return copy;
            }

            case ArcEntity arc:
            {
                var copy = (ArcEntity)arc.Clone();
                copy.Center = GeometryMath.MirrorPoint(arc.Center, axisStart, axisEnd);
                copy.StartAngle = GeometryMath.NormalizeAngle(2.0 * axisAngle - arc.StartAngle);
                copy.SweepAngle = -arc.SweepAngle;
                return copy;
            }

            case DimensionEntity dim:
            {
                var copy = (DimensionEntity)dim.Clone();
                copy.Point1 = GeometryMath.MirrorPoint(dim.Point1, axisStart, axisEnd);
                copy.Point2 = GeometryMath.MirrorPoint(dim.Point2, axisStart, axisEnd);
                copy.DimensionLinePoint = GeometryMath.MirrorPoint(dim.DimensionLinePoint, axisStart, axisEnd);
                return copy;
            }

            case TextEntity text:
            {
                // Standard architectural MIRRTEXT=0 behavior: mirror insertion anchor while keeping text upright/legible.
                var copy = (TextEntity)text.Clone();
                copy.InsertionPoint = GeometryMath.MirrorPoint(text.InsertionPoint, axisStart, axisEnd);
                return copy;
            }

            case HatchEntity hatch:
            {
                var copy = (HatchEntity)hatch.Clone();
                if (copy.IsCircular)
                {
                    copy.CircleCenter = GeometryMath.MirrorPoint(hatch.CircleCenter!.Value, axisStart, axisEnd);
                }
                else
                {
                    for (int i = 0; i < copy.BoundaryVertices.Count; i++)
                    {
                        copy.BoundaryVertices[i] = GeometryMath.MirrorPoint(copy.BoundaryVertices[i], axisStart, axisEnd);
                    }
                }

                double axisDeg = GeometryMath.RadiansToDegrees(axisAngle);
                copy.PatternAngleDegrees = hatch.Pattern switch
                {
                    HatchPattern.Diagonal45 => GeometryMath.NormalizeDegrees(2.0 * axisDeg - 90.0 - hatch.PatternAngleDegrees),
                    HatchPattern.CrossGrid => GeometryMath.NormalizeDegrees(2.0 * axisDeg - hatch.PatternAngleDegrees),
                    _ => hatch.PatternAngleDegrees
                };
                return copy;
            }

            default:
                throw new NotSupportedException($"Mirror is not supported for {entity.GetType().Name}.");
        }
    }

    /// <summary>
    /// Builds a single reversible <see cref="ICommandAction"/> for transforming a selection,
    /// handling both Copy/Mirror-Keep (<see cref="AddEntitiesCommand"/>) and in-place updates
    /// or type promotions such as off-axis Rectangle → Polyline.
    /// </summary>
    public static ICommandAction CreateTransformCommand(
        CadDocument document,
        IReadOnlyList<CadEntity> originals,
        Func<CadEntity, CadEntity> transform,
        bool keepOriginals,
        string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(originals);
        ArgumentNullException.ThrowIfNull(transform);

        if (keepOriginals)
        {
            var groupRemap = new Dictionary<Guid, Guid>();
            var added = new List<CadEntity>(originals.Count);
            foreach (CadEntity orig in originals)
            {
                CadEntity copy = transform(orig);
                if (orig.GroupId is Guid oldGroupId)
                {
                    if (!groupRemap.TryGetValue(oldGroupId, out Guid newGroupId))
                    {
                        newGroupId = Guid.NewGuid();
                        groupRemap[oldGroupId] = newGroupId;
                    }

                    copy.GroupId = newGroupId;
                }

                added.Add(copy);
            }

            return new AddEntitiesCommand(document, added, description);
        }

        var updates = new List<EntityStateChange>();
        var toRemove = new List<CadEntity>();
        var toAdd = new List<CadEntity>();

        foreach (CadEntity orig in originals)
        {
            CadEntity transformed = transform(orig);
            if (orig.GetType() == transformed.GetType())
            {
                updates.Add(new EntityStateChange(orig, orig.Clone(), transformed));
            }
            else
            {
                toRemove.Add(orig);
                toAdd.Add(transformed);
            }
        }

        if (toRemove.Count == 0)
        {
            return new UpdateEntitiesCommand(updates, description);
        }

        if (updates.Count == 0)
        {
            return new ReplaceEntitiesCommand(document, toRemove, toAdd, description);
        }

        return new CompositeCommandAction(
            [
                new UpdateEntitiesCommand(updates, description),
                new ReplaceEntitiesCommand(document, toRemove, toAdd, description)
            ],
            description);
    }

    private static bool IsOrthogonalAngle(double angleRadians) =>
        Math.Abs(Math.Sin(2.0 * angleRadians)) <= 1e-6;
}
