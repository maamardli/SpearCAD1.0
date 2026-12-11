using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Result of trimming a <see cref="LineEntity"/>, <see cref="RectangleEntity"/>, or <see cref="PolylineEntity"/> edge
/// between intersections with other drawing geometry.
/// </summary>
public sealed record TrimResult(
    CadEntity TargetEntity,
    Point2D CutStart,
    Point2D CutEnd,
    IReadOnlyList<CadEntity> ReplacementEntities);

/// <summary>
/// Splits a Line, Rectangle, or Polyline edge at intersections with visible document geometry
/// to cut openings for doors, windows, and clean wall junctions.
/// </summary>
public static class TrimEngine
{
    private const double ParameterEpsilon = 1e-5;

    public static bool TryTrim(
        CadDocument document,
        Point2D clickWorldPoint,
        double worldTolerance,
        out TrimResult? result)
    {
        ArgumentNullException.ThrowIfNull(document);
        result = null;

        CadEntity? target = FindTopmostTrimmableTarget(document, clickWorldPoint, worldTolerance);
        if (target is null)
        {
            return false;
        }

        Point2D segA;
        Point2D segB;
        var untouchedEdges = new List<LineEntity>();

        switch (target)
        {
            case LineEntity line:
                segA = line.Start;
                segB = line.End;
                break;

            case RectangleEntity rect:
                if (!TryExtractClickedRectangleEdge(rect, clickWorldPoint, worldTolerance, out segA, out segB, untouchedEdges))
                {
                    return false;
                }
                break;

            case PolylineEntity poly:
                if (!TryExtractClickedPolylineSegment(poly, clickWorldPoint, worldTolerance, out segA, out segB, untouchedEdges))
                {
                    return false;
                }
                break;

            default:
                return false;
        }

        if (segA.DistanceTo(segB) <= 1e-9)
        {
            return false;
        }

        List<double> cuts = CollectSortedCutParameters(document, target, segA, segB);
        if (cuts.Count < 3)
        {
            // No interior intersection points found along the target segment.
            return false;
        }

        double tClick = Math.Clamp(GeometryMath.ProjectParameterOnSegment(clickWorldPoint, segA, segB), 0.0, 1.0);
        int intervalIndex = FindContainingInterval(cuts, tClick);
        if (intervalIndex < 0)
        {
            return false;
        }

        double tStart = cuts[intervalIndex];
        double tEnd = cuts[intervalIndex + 1];
        Point2D cutStart = Lerp(segA, segB, tStart);
        Point2D cutEnd = Lerp(segA, segB, tEnd);

        var replacements = new List<CadEntity>(untouchedEdges);

        if (tStart > ParameterEpsilon)
        {
            replacements.Add(CreateSubSegment(segA, cutStart, target));
        }

        if (1.0 - tEnd > ParameterEpsilon)
        {
            replacements.Add(CreateSubSegment(cutEnd, segB, target));
        }

        result = new TrimResult(target, cutStart, cutEnd, replacements);
        return true;
    }

    private static CadEntity? FindTopmostTrimmableTarget(
        CadDocument document,
        Point2D worldPoint,
        double worldTolerance)
    {
        for (int i = document.Entities.Count - 1; i >= 0; i--)
        {
            CadEntity entity = document.Entities[i];
            if (entity is not (LineEntity or RectangleEntity or PolylineEntity))
            {
                continue;
            }

            CadLayer layer = document.GetEffectiveLayer(entity);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            if (entity.HitTest(worldPoint, worldTolerance))
            {
                return entity;
            }
        }

        return null;
    }

    private static bool TryExtractClickedRectangleEdge(
        RectangleEntity rect,
        Point2D clickWorldPoint,
        double worldTolerance,
        out Point2D targetA,
        out Point2D targetB,
        List<LineEntity> untouchedEdges)
    {
        (Point2D A, Point2D B)[] edges =
        [
            (rect.BottomLeft, rect.BottomRight),
            (rect.BottomRight, rect.TopRight),
            (rect.TopRight, rect.TopLeft),
            (rect.TopLeft, rect.BottomLeft)
        ];

        int bestIndex = -1;
        double bestDistance = double.PositiveInfinity;

        for (int i = 0; i < edges.Length; i++)
        {
            double d = GeometryMath.DistancePointToSegment(clickWorldPoint, edges[i].A, edges[i].B);
            if (d < bestDistance)
            {
                bestDistance = d;
                bestIndex = i;
            }
        }

        if (bestIndex < 0 || bestDistance > worldTolerance)
        {
            targetA = default;
            targetB = default;
            return false;
        }

        targetA = edges[bestIndex].A;
        targetB = edges[bestIndex].B;

        for (int i = 0; i < edges.Length; i++)
        {
            if (i != bestIndex)
            {
                untouchedEdges.Add(CreateSubSegment(edges[i].A, edges[i].B, rect));
            }
        }

        return true;
    }

    private static bool TryExtractClickedPolylineSegment(
        PolylineEntity poly,
        Point2D clickWorldPoint,
        double worldTolerance,
        out Point2D targetA,
        out Point2D targetB,
        List<LineEntity> untouchedEdges)
    {
        if (poly.Vertices.Count < 2)
        {
            targetA = default;
            targetB = default;
            return false;
        }

        var segments = new List<(Point2D A, Point2D B)>(poly.SegmentCount);
        for (int i = 0; i < poly.Vertices.Count - 1; i++)
        {
            segments.Add((poly.Vertices[i], poly.Vertices[i + 1]));
        }

        if (poly.IsClosed && poly.Vertices.Count >= 3)
        {
            segments.Add((poly.Vertices[^1], poly.Vertices[0]));
        }

        int bestIndex = -1;
        double bestDistance = double.PositiveInfinity;

        for (int i = 0; i < segments.Count; i++)
        {
            double d = GeometryMath.DistancePointToSegment(clickWorldPoint, segments[i].A, segments[i].B);
            if (d < bestDistance)
            {
                bestDistance = d;
                bestIndex = i;
            }
        }

        if (bestIndex < 0 || bestDistance > worldTolerance)
        {
            targetA = default;
            targetB = default;
            return false;
        }

        targetA = segments[bestIndex].A;
        targetB = segments[bestIndex].B;

        for (int i = 0; i < segments.Count; i++)
        {
            if (i != bestIndex && segments[i].A.DistanceTo(segments[i].B) > 1e-9)
            {
                untouchedEdges.Add(CreateSubSegment(segments[i].A, segments[i].B, poly));
            }
        }

        return true;
    }

    private static List<double> CollectSortedCutParameters(
        CadDocument document,
        CadEntity target,
        Point2D segA,
        Point2D segB)
    {
        var interiorParams = new List<double>();
        BoundingBox2D segBox = BoundingBox2D.FromPoints(segA, segB).Inflate(1e-6);

        foreach (CadEntity cutter in document.Entities)
        {
            if (ReferenceEquals(cutter, target) || cutter.Id == target.Id)
            {
                continue;
            }

            // Locked visible layers still act as valid cutting edges.
            if (!document.GetEffectiveLayer(cutter).IsVisible)
            {
                continue;
            }

            if (!segBox.Intersects(cutter.GetBoundingBox()))
            {
                continue;
            }

            CollectIntersectionsWithEntity(segA, segB, cutter, interiorParams);
        }

        interiorParams.Sort();

        var cuts = new List<double>(interiorParams.Count + 2) { 0.0 };
        foreach (double t in interiorParams)
        {
            if (t <= ParameterEpsilon || t >= 1.0 - ParameterEpsilon)
            {
                continue;
            }

            if (t - cuts[^1] > ParameterEpsilon)
            {
                cuts.Add(t);
            }
        }

        if (1.0 - cuts[^1] > ParameterEpsilon)
        {
            cuts.Add(1.0);
        }
        else if (cuts.Count > 1)
        {
            cuts[^1] = 1.0;
        }

        return cuts;
    }

    private static void CollectIntersectionsWithEntity(
        Point2D segA,
        Point2D segB,
        CadEntity cutter,
        List<double> parameters)
    {
        switch (cutter)
        {
            case LineEntity line:
                AddSegmentIntersection(segA, segB, line.Start, line.End, parameters);
                break;

            case RectangleEntity rect:
                AddSegmentIntersection(segA, segB, rect.BottomLeft, rect.BottomRight, parameters);
                AddSegmentIntersection(segA, segB, rect.BottomRight, rect.TopRight, parameters);
                AddSegmentIntersection(segA, segB, rect.TopRight, rect.TopLeft, parameters);
                AddSegmentIntersection(segA, segB, rect.TopLeft, rect.BottomLeft, parameters);
                break;

            case PolylineEntity poly when poly.Vertices.Count >= 2:
                for (int i = 0; i < poly.Vertices.Count - 1; i++)
                {
                    AddSegmentIntersection(segA, segB, poly.Vertices[i], poly.Vertices[i + 1], parameters);
                }

                if (poly.IsClosed && poly.Vertices.Count >= 3)
                {
                    AddSegmentIntersection(segA, segB, poly.Vertices[^1], poly.Vertices[0], parameters);
                }
                break;

            case CircleEntity circle:
                foreach (Point2D hit in GeometryMath.IntersectSegmentWithCircle(segA, segB, circle.Center, circle.Radius))
                {
                    parameters.Add(GeometryMath.ProjectParameterOnSegment(hit, segA, segB));
                }
                break;

            case ArcEntity arc:
                foreach (Point2D hit in GeometryMath.IntersectSegmentWithArc(
                    segA, segB, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle))
                {
                    parameters.Add(GeometryMath.ProjectParameterOnSegment(hit, segA, segB));
                }
                break;
        }
    }

    private static void AddSegmentIntersection(
        Point2D segA,
        Point2D segB,
        Point2D cutterA,
        Point2D cutterB,
        List<double> parameters)
    {
        if (GeometryMath.TryIntersectSegments(segA, segB, cutterA, cutterB, out Point2D hit))
        {
            parameters.Add(GeometryMath.ProjectParameterOnSegment(hit, segA, segB));
        }
    }

    private static int FindContainingInterval(IReadOnlyList<double> cuts, double tClick)
    {
        for (int i = 0; i < cuts.Count - 1; i++)
        {
            if (tClick >= cuts[i] - 1e-9 && tClick <= cuts[i + 1] + 1e-9)
            {
                return i;
            }
        }

        return -1;
    }

    private static LineEntity CreateSubSegment(Point2D start, Point2D end, CadEntity metadataSource) =>
        new(start, end)
        {
            LayerName = metadataSource.LayerName,
            ColorOverride = metadataSource.ColorOverride
        };

    private static Point2D Lerp(Point2D a, Point2D b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}
