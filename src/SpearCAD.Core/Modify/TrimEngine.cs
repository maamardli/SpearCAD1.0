using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Result of trimming a <see cref="LineEntity"/>, <see cref="RectangleEntity"/>, <see cref="PolylineEntity"/>,
/// <see cref="CircleEntity"/>, or <see cref="ArcEntity"/> between intersections with other drawing geometry.
/// </summary>
public sealed record TrimResult(
    CadEntity TargetEntity,
    Point2D CutStart,
    Point2D CutEnd,
    IReadOnlyList<CadEntity> ReplacementEntities,
    CadEntity? CutPreviewEntity = null);

/// <summary>
/// Splits a Line, Rectangle, Polyline, Circle, or Arc at intersections with visible document geometry
/// to cut openings for doors, windows, and clean wall or curve junctions.
/// </summary>
public static class TrimEngine
{
    private const double ParameterEpsilon = 1e-5;
    private const double AngleEpsilon = 1e-5;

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
            case CircleEntity circle:
                return TryTrimCircle(document, circle, clickWorldPoint, out result);

            case ArcEntity arc:
                return TryTrimArc(document, arc, clickWorldPoint, out result);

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

        result = new TrimResult(target, cutStart, cutEnd, replacements, new LineEntity(cutStart, cutEnd));
        return true;
    }

    private static bool TryTrimCircle(
        CadDocument document,
        CircleEntity circle,
        Point2D clickWorldPoint,
        out TrimResult? result)
    {
        result = null;
        if (circle.Radius <= 1e-9 || clickWorldPoint.DistanceTo(circle.Center) <= 1e-9)
        {
            return false;
        }

        List<Point2D> hits = CollectCurveIntersections(document, circle, circle.Center, circle.Radius, null, null);
        if (hits.Count < 2)
        {
            return false;
        }

        var angles = new List<double>(hits.Count);
        foreach (Point2D hit in hits)
        {
            angles.Add(GeometryMath.NormalizeAngle((hit - circle.Center).Angle));
        }

        angles.Sort();

        var unique = new List<double>(angles.Count);
        foreach (double angle in angles)
        {
            if (unique.Count == 0 || angle - unique[^1] > AngleEpsilon)
            {
                unique.Add(angle);
            }
        }

        while (unique.Count >= 2 && (GeometryMath.TwoPi - (unique[^1] - unique[0])) <= AngleEpsilon)
        {
            unique.RemoveAt(unique.Count - 1);
        }

        if (unique.Count < 2)
        {
            return false;
        }

        double clickAngle = GeometryMath.NormalizeAngle((clickWorldPoint - circle.Center).Angle);
        int sectorIndex = unique.Count - 1;
        if (clickAngle >= unique[0] && clickAngle < unique[^1])
        {
            for (int i = 0; i < unique.Count - 1; i++)
            {
                if (clickAngle >= unique[i] && clickAngle < unique[i + 1])
                {
                    sectorIndex = i;
                    break;
                }
            }
        }

        double cutStartAngle = unique[sectorIndex];
        double cutEndAngle = unique[(sectorIndex + 1) % unique.Count];
        double cutSweep = sectorIndex == unique.Count - 1
            ? (GeometryMath.TwoPi - cutStartAngle) + cutEndAngle
            : cutEndAngle - cutStartAngle;
        double remainingSweep = GeometryMath.TwoPi - cutSweep;

        if (cutSweep <= AngleEpsilon || remainingSweep <= AngleEpsilon)
        {
            return false;
        }

        var remainingArc = new ArcEntity(circle.Center, circle.Radius, cutEndAngle, remainingSweep)
        {
            LayerName = circle.LayerName,
            ColorOverride = circle.ColorOverride,
            GroupId = circle.GroupId
        };

        var cutPreview = new ArcEntity(circle.Center, circle.Radius, cutStartAngle, cutSweep);
        Point2D cutStart = circle.Center + Vector2D.FromAngle(cutStartAngle, circle.Radius);
        Point2D cutEnd = circle.Center + Vector2D.FromAngle(cutEndAngle, circle.Radius);

        result = new TrimResult(circle, cutStart, cutEnd, [remainingArc], cutPreview);
        return true;
    }

    private static bool TryTrimArc(
        CadDocument document,
        ArcEntity arc,
        Point2D clickWorldPoint,
        out TrimResult? result)
    {
        result = null;
        if (arc.Radius <= 1e-9 || Math.Abs(arc.SweepAngle) <= 1e-6)
        {
            return false;
        }

        List<Point2D> hits = CollectCurveIntersections(
            document,
            arc,
            arc.Center,
            arc.Radius,
            arc.StartAngle,
            arc.SweepAngle);

        if (hits.Count == 0)
        {
            return false;
        }

        // Full 360° arcs should be trimmed like closed circles without treating StartAngle as an artificial cut seam.
        if (Math.Abs(arc.SweepAngle) >= GeometryMath.TwoPi - 1e-5)
        {
            return TryTrimFullCircleArc(arc, hits, clickWorldPoint, out result);
        }

        var interiorParams = new List<double>(hits.Count);
        foreach (Point2D hit in hits)
        {
            double angle = (hit - arc.Center).Angle;
            if (TryGetArcProgress(angle, arc.StartAngle, arc.SweepAngle, out double u))
            {
                interiorParams.Add(u);
            }
        }

        List<double> cuts = BuildSortedCutList(interiorParams);
        if (cuts.Count < 3)
        {
            return false;
        }

        double clickAngle = (clickWorldPoint - arc.Center).Angle;
        if (!TryGetArcProgress(clickAngle, arc.StartAngle, arc.SweepAngle, out double uClick))
        {
            uClick = clickWorldPoint.DistanceTo(arc.StartPoint) <= clickWorldPoint.DistanceTo(arc.EndPoint)
                ? 0.0
                : 1.0;
        }

        int intervalIndex = FindContainingInterval(cuts, uClick);
        if (intervalIndex < 0)
        {
            return false;
        }

        double uStart = cuts[intervalIndex];
        double uEnd = cuts[intervalIndex + 1];

        var replacements = new List<CadEntity>(2);
        if (uStart > ParameterEpsilon)
        {
            replacements.Add(CreateSubArc(arc, arc.StartAngle, arc.SweepAngle * uStart));
        }

        if (1.0 - uEnd > ParameterEpsilon)
        {
            double tailStart = GeometryMath.NormalizeAngle(arc.StartAngle + arc.SweepAngle * uEnd);
            replacements.Add(CreateSubArc(arc, tailStart, arc.SweepAngle * (1.0 - uEnd)));
        }

        double cutStartAngle = GeometryMath.NormalizeAngle(arc.StartAngle + arc.SweepAngle * uStart);
        double cutSweep = arc.SweepAngle * (uEnd - uStart);
        Point2D cutStart = arc.PointAtAngle(arc.StartAngle + arc.SweepAngle * uStart);
        Point2D cutEnd = arc.PointAtAngle(arc.StartAngle + arc.SweepAngle * uEnd);
        var cutPreview = new ArcEntity(arc.Center, arc.Radius, cutStartAngle, cutSweep);

        result = new TrimResult(arc, cutStart, cutEnd, replacements, cutPreview);
        return true;
    }

    private static bool TryTrimFullCircleArc(
        ArcEntity arc,
        List<Point2D> hits,
        Point2D clickWorldPoint,
        out TrimResult? result)
    {
        result = null;
        if (hits.Count < 2 || clickWorldPoint.DistanceTo(arc.Center) <= 1e-9)
        {
            return false;
        }

        var angles = new List<double>(hits.Count);
        foreach (Point2D hit in hits)
        {
            angles.Add(GeometryMath.NormalizeAngle((hit - arc.Center).Angle));
        }

        angles.Sort();

        var unique = new List<double>(angles.Count);
        foreach (double angle in angles)
        {
            if (unique.Count == 0 || angle - unique[^1] > AngleEpsilon)
            {
                unique.Add(angle);
            }
        }

        while (unique.Count >= 2 && (GeometryMath.TwoPi - (unique[^1] - unique[0])) <= AngleEpsilon)
        {
            unique.RemoveAt(unique.Count - 1);
        }

        if (unique.Count < 2)
        {
            return false;
        }

        double clickAngle = GeometryMath.NormalizeAngle((clickWorldPoint - arc.Center).Angle);
        int sectorIndex = unique.Count - 1;
        if (clickAngle >= unique[0] && clickAngle < unique[^1])
        {
            for (int i = 0; i < unique.Count - 1; i++)
            {
                if (clickAngle >= unique[i] && clickAngle < unique[i + 1])
                {
                    sectorIndex = i;
                    break;
                }
            }
        }

        double cutStartAngle = unique[sectorIndex];
        double cutEndAngle = unique[(sectorIndex + 1) % unique.Count];
        double cutSweep = sectorIndex == unique.Count - 1
            ? (GeometryMath.TwoPi - cutStartAngle) + cutEndAngle
            : cutEndAngle - cutStartAngle;
        double remainingSweep = GeometryMath.TwoPi - cutSweep;

        if (cutSweep <= AngleEpsilon || remainingSweep <= AngleEpsilon)
        {
            return false;
        }

        var remainingArc = CreateSubArc(arc, cutEndAngle, remainingSweep);
        var cutPreview = new ArcEntity(arc.Center, arc.Radius, cutStartAngle, cutSweep);
        Point2D cutStart = arc.PointAtAngle(cutStartAngle);
        Point2D cutEnd = arc.PointAtAngle(cutEndAngle);

        result = new TrimResult(arc, cutStart, cutEnd, [remainingArc], cutPreview);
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
            if (entity is not (LineEntity or RectangleEntity or PolylineEntity or CircleEntity or ArcEntity))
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
            if (i != bestIndex && edges[i].A.DistanceTo(edges[i].B) > 1e-9)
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
        return BuildSortedCutList(interiorParams);
    }

    private static List<double> BuildSortedCutList(List<double> sortedOrUnsortedParams)
    {
        sortedOrUnsortedParams.Sort();

        var cuts = new List<double>(sortedOrUnsortedParams.Count + 2) { 0.0 };
        foreach (double t in sortedOrUnsortedParams)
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

    private static List<Point2D> CollectCurveIntersections(
        CadDocument document,
        CadEntity target,
        Point2D center,
        double radius,
        double? arcStartAngle,
        double? arcSweepAngle)
    {
        var hits = new List<Point2D>();
        BoundingBox2D targetBox = target.GetBoundingBox().Inflate(1e-6);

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

            if (!targetBox.Intersects(cutter.GetBoundingBox()))
            {
                continue;
            }

            switch (cutter)
            {
                case LineEntity line:
                    AddCurveSegmentHits(line.Start, line.End, center, radius, arcStartAngle, arcSweepAngle, hits);
                    break;

                case RectangleEntity rect:
                    AddCurveSegmentHits(rect.BottomLeft, rect.BottomRight, center, radius, arcStartAngle, arcSweepAngle, hits);
                    AddCurveSegmentHits(rect.BottomRight, rect.TopRight, center, radius, arcStartAngle, arcSweepAngle, hits);
                    AddCurveSegmentHits(rect.TopRight, rect.TopLeft, center, radius, arcStartAngle, arcSweepAngle, hits);
                    AddCurveSegmentHits(rect.TopLeft, rect.BottomLeft, center, radius, arcStartAngle, arcSweepAngle, hits);
                    break;

                case PolylineEntity poly when poly.Vertices.Count >= 2:
                    for (int i = 0; i < poly.Vertices.Count - 1; i++)
                    {
                        AddCurveSegmentHits(poly.Vertices[i], poly.Vertices[i + 1], center, radius, arcStartAngle, arcSweepAngle, hits);
                    }

                    if (poly.IsClosed && poly.Vertices.Count >= 3)
                    {
                        AddCurveSegmentHits(poly.Vertices[^1], poly.Vertices[0], center, radius, arcStartAngle, arcSweepAngle, hits);
                    }
                    break;

                case CircleEntity otherCircle:
                    if (arcStartAngle is double sA && arcSweepAngle is double swA)
                    {
                        hits.AddRange(GeometryMath.IntersectCircleWithArc(
                            otherCircle.Center, otherCircle.Radius, center, radius, sA, swA));
                    }
                    else
                    {
                        hits.AddRange(GeometryMath.IntersectCircles(
                            center, radius, otherCircle.Center, otherCircle.Radius));
                    }
                    break;

                case ArcEntity otherArc:
                    if (arcStartAngle is double sa && arcSweepAngle is double swa)
                    {
                        hits.AddRange(GeometryMath.IntersectArcs(
                            center, radius, sa, swa,
                            otherArc.Center, otherArc.Radius, otherArc.StartAngle, otherArc.SweepAngle));
                    }
                    else
                    {
                        hits.AddRange(GeometryMath.IntersectCircleWithArc(
                            center, radius, otherArc.Center, otherArc.Radius, otherArc.StartAngle, otherArc.SweepAngle));
                    }
                    break;
            }
        }

        return hits;
    }

    private static void AddCurveSegmentHits(
        Point2D segA,
        Point2D segB,
        Point2D center,
        double radius,
        double? arcStartAngle,
        double? arcSweepAngle,
        List<Point2D> hits)
    {
        if (arcStartAngle is double start && arcSweepAngle is double sweep)
        {
            hits.AddRange(GeometryMath.IntersectSegmentWithArc(segA, segB, center, radius, start, sweep));
        }
        else
        {
            hits.AddRange(GeometryMath.IntersectSegmentWithCircle(segA, segB, center, radius));
        }
    }

    private static bool TryGetArcProgress(
        double angleRadians,
        double startAngle,
        double sweepAngle,
        out double progress)
    {
        if (Math.Abs(sweepAngle) <= 1e-9)
        {
            progress = 0.0;
            return false;
        }

        double normStart = GeometryMath.NormalizeAngle(startAngle);
        double normAngle = GeometryMath.NormalizeAngle(angleRadians);

        if (sweepAngle > 0.0)
        {
            double delta = GeometryMath.NormalizeAngle(normAngle - normStart);
            if (delta >= GeometryMath.TwoPi - AngleEpsilon)
            {
                delta = 0.0;
            }

            if (delta > sweepAngle + AngleEpsilon)
            {
                progress = 0.0;
                return false;
            }

            progress = Math.Clamp(delta / sweepAngle, 0.0, 1.0);
            return true;
        }

        double absSweep = -sweepAngle;
        double cwDelta = GeometryMath.NormalizeAngle(normStart - normAngle);
        if (cwDelta >= GeometryMath.TwoPi - AngleEpsilon)
        {
            cwDelta = 0.0;
        }

        if (cwDelta > absSweep + AngleEpsilon)
        {
            progress = 0.0;
            return false;
        }

        progress = Math.Clamp(cwDelta / absSweep, 0.0, 1.0);
        return true;
    }

    private static ArcEntity CreateSubArc(ArcEntity source, double startAngle, double sweepAngle) =>
        new(source.Center, source.Radius, GeometryMath.NormalizeAngle(startAngle), sweepAngle)
        {
            LayerName = source.LayerName,
            ColorOverride = source.ColorOverride,
            GroupId = source.GroupId
        };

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
            ColorOverride = metadataSource.ColorOverride,
            GroupId = metadataSource.GroupId
        };

    private static Point2D Lerp(Point2D a, Point2D b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}
