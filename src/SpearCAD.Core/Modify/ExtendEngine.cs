using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Result of extending one endpoint of a <see cref="LineEntity"/> along its own direction
/// to the closest visible boundary entity in the document.
/// </summary>
public sealed record ExtendResult(
    LineEntity TargetLine,
    bool ExtendEnd,
    Point2D OriginalEndpoint,
    Point2D NewEndpoint);

/// <summary>
/// Casts a ray from the closer endpoint of a clicked <see cref="LineEntity"/> to find
/// the nearest intersection with any visible boundary (Line, Rectangle, Polyline, Circle, or Arc).
/// </summary>
public static class ExtendEngine
{
    private const double MinRayDistance = 1e-5;

    public static bool TryExtend(
        CadDocument document,
        Point2D clickWorldPoint,
        double worldTolerance,
        out ExtendResult? result)
    {
        ArgumentNullException.ThrowIfNull(document);
        result = null;

        LineEntity? target = FindTopmostExtendableLine(document, clickWorldPoint, worldTolerance);
        if (target is null)
        {
            return false;
        }

        bool extendEnd = GeometryMath.ProjectParameterOnSegment(clickWorldPoint, target.Start, target.End) >= 0.5;
        Point2D originalEndpoint = extendEnd ? target.End : target.Start;
        Vector2D rayDir = extendEnd
            ? (target.End - target.Start).Normalized()
            : (target.Start - target.End).Normalized();

        double bestDistance = double.PositiveInfinity;
        Point2D bestPoint = default;

        foreach (CadEntity boundary in document.Entities)
        {
            if (ReferenceEquals(boundary, target) || boundary.Id == target.Id)
            {
                continue;
            }

            // Locked visible layers still act as valid boundary edges.
            if (!document.GetEffectiveLayer(boundary).IsVisible)
            {
                continue;
            }

            switch (boundary)
            {
                case LineEntity line:
                    ConsiderSegment(originalEndpoint, rayDir, line.Start, line.End, ref bestDistance, ref bestPoint);
                    break;

                case RectangleEntity rect:
                    ConsiderSegment(originalEndpoint, rayDir, rect.BottomLeft, rect.BottomRight, ref bestDistance, ref bestPoint);
                    ConsiderSegment(originalEndpoint, rayDir, rect.BottomRight, rect.TopRight, ref bestDistance, ref bestPoint);
                    ConsiderSegment(originalEndpoint, rayDir, rect.TopRight, rect.TopLeft, ref bestDistance, ref bestPoint);
                    ConsiderSegment(originalEndpoint, rayDir, rect.TopLeft, rect.BottomLeft, ref bestDistance, ref bestPoint);
                    break;

                case PolylineEntity poly when poly.Vertices.Count >= 2:
                    for (int i = 0; i < poly.Vertices.Count - 1; i++)
                    {
                        ConsiderSegment(originalEndpoint, rayDir, poly.Vertices[i], poly.Vertices[i + 1], ref bestDistance, ref bestPoint);
                    }

                    if (poly.IsClosed && poly.Vertices.Count >= 3)
                    {
                        ConsiderSegment(originalEndpoint, rayDir, poly.Vertices[^1], poly.Vertices[0], ref bestDistance, ref bestPoint);
                    }
                    break;

                case CircleEntity circle:
                    foreach ((double dist, Point2D pt) in GeometryMath.IntersectRayWithCircle(
                        originalEndpoint, rayDir, circle.Center, circle.Radius, MinRayDistance))
                    {
                        if (dist < bestDistance)
                        {
                            bestDistance = dist;
                            bestPoint = pt;
                        }
                    }
                    break;

                case ArcEntity arc:
                    foreach ((double dist, Point2D pt) in GeometryMath.IntersectRayWithArc(
                        originalEndpoint, rayDir, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle, MinRayDistance))
                    {
                        if (dist < bestDistance)
                        {
                            bestDistance = dist;
                            bestPoint = pt;
                        }
                    }
                    break;
            }
        }

        if (double.IsInfinity(bestDistance))
        {
            return false;
        }

        result = new ExtendResult(target, extendEnd, originalEndpoint, bestPoint);
        return true;
    }

    private static LineEntity? FindTopmostExtendableLine(
        CadDocument document,
        Point2D worldPoint,
        double worldTolerance)
    {
        for (int i = document.Entities.Count - 1; i >= 0; i--)
        {
            if (document.Entities[i] is not LineEntity line || line.Length <= 1e-9)
            {
                continue;
            }

            CadLayer layer = document.GetEffectiveLayer(line);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            if (line.HitTest(worldPoint, worldTolerance))
            {
                return line;
            }
        }

        return null;
    }

    private static void ConsiderSegment(
        Point2D rayOrigin,
        Vector2D rayDir,
        Point2D segA,
        Point2D segB,
        ref double bestDistance,
        ref Point2D bestPoint)
    {
        if (GeometryMath.TryIntersectRayWithSegment(rayOrigin, rayDir, segA, segB, out double dist, out Point2D pt, MinRayDistance) &&
            dist < bestDistance)
        {
            bestDistance = dist;
            bestPoint = pt;
        }
    }
}
