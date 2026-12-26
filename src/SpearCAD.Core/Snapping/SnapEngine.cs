using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Snapping;

/// <summary>
/// Computes geometric Object Snaps (Endpoint, Midpoint, Center, Quadrant, Intersection, Perpendicular),
/// Ortho constraint (F8), and Grid Snap (F7) in world coordinates.
/// </summary>
public static class SnapEngine
{
    private readonly record struct SegmentCandidate(CadEntity Owner, int Index, Point2D A, Point2D B, BoundingBox2D Box);
    private readonly record struct CircleCandidate(CircleEntity Circle, BoundingBox2D Box);
    private readonly record struct ArcCandidate(ArcEntity Arc, BoundingBox2D Box);

    /// <summary>
    /// Resolves <paramref name="rawWorldPoint"/> using OSNAP (highest priority), Ortho, and Grid Snap.
    /// </summary>
    public static SnapResolution ResolvePoint(
        CadDocument document,
        Point2D rawWorldPoint,
        double snapApertureWorld,
        SnapOptions options,
        Point2D? basePoint = null,
        CadEntity? excludeEntity = null,
        IReadOnlyList<Point2D>? extraSnapPoints = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);

        if (options.IsObjectSnapEnabled && options.EnabledSnaps != SnapType.None)
        {
            SnapResult? osnap = FindBestObjectSnap(
                document,
                rawWorldPoint,
                snapApertureWorld,
                options.EnabledSnaps,
                basePoint,
                excludeEntity,
                extraSnapPoints);

            if (osnap is SnapResult hit)
            {
                return new SnapResolution(hit.Point, hit, UsedOrtho: false, UsedGridSnap: false);
            }
        }

        Point2D resolved = rawWorldPoint;
        bool usedOrtho = false;
        bool usedGrid = false;

        if (options.IsOrthoEnabled && basePoint is Point2D anchor)
        {
            resolved = GeometryMath.ApplyOrthoConstraint(anchor, resolved);
            usedOrtho = true;
        }

        if (options.IsGridSnapEnabled && options.GridSpacing > 1e-9)
        {
            double step = options.GridSpacing;
            if (usedOrtho && basePoint is Point2D orthoAnchor)
            {
                if (rawWorldPoint.ApproximatelyEquals(orthoAnchor, 1e-9))
                {
                    resolved = orthoAnchor;
                }
                else
                {
                    // Keep the Ortho-locked axis exact and snap only the free axis to the grid.
                    resolved = Math.Abs(resolved.Y - orthoAnchor.Y) <= 1e-9
                        ? new Point2D(SnapToStep(resolved.X, step), orthoAnchor.Y)
                        : new Point2D(orthoAnchor.X, SnapToStep(resolved.Y, step));
                }
            }
            else
            {
                resolved = new Point2D(SnapToStep(resolved.X, step), SnapToStep(resolved.Y, step));
            }

            usedGrid = true;
        }

        return new SnapResolution(resolved, ObjectSnap: null, usedOrtho, usedGrid);
    }

    /// <summary>
    /// Finds the closest enabled object snap point within <paramref name="snapApertureWorld"/>.
    /// </summary>
    public static SnapResult? FindBestObjectSnap(
        CadDocument document,
        Point2D rawWorldPoint,
        double snapApertureWorld,
        SnapType enabledSnaps = SnapType.AllObjectSnaps,
        Point2D? basePoint = null,
        CadEntity? excludeEntity = null,
        IReadOnlyList<Point2D>? extraSnapPoints = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (snapApertureWorld <= 0.0 || enabledSnaps == SnapType.None)
        {
            return null;
        }

        SnapResult? best = null;
        bool needIntersections = (enabledSnaps & SnapType.Intersection) != 0;
        bool needPerpendicular = (enabledSnaps & SnapType.Perpendicular) != 0 && basePoint is not null;
        bool collectGeometry = needIntersections || needPerpendicular;
        BoundingBox2D apertureBox = BoundingBox2D.FromPoint(rawWorldPoint).Inflate(snapApertureWorld);

        var segments = collectGeometry ? new List<SegmentCandidate>() : null;
        var circles = collectGeometry ? new List<CircleEntity>() : null;
        var arcs = collectGeometry ? new List<ArcEntity>() : null;

        if ((enabledSnaps & SnapType.Endpoint) != 0 && extraSnapPoints is { Count: > 0 })
        {
            foreach (Point2D draftPt in extraSnapPoints)
            {
                ConsiderCandidate(draftPt, SnapType.Endpoint, rawWorldPoint, snapApertureWorld, ref best);
            }
        }

        foreach (CadEntity entity in document.Entities)
        {
            if (ShouldExclude(entity, excludeEntity) || !document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            if (collectGeometry)
            {
                CollectEntityGeometry(entity, segments!, circles!, arcs!);
            }

            EvaluateDirectEntitySnaps(entity, rawWorldPoint, snapApertureWorld, enabledSnaps, basePoint, ref best);
        }

        if (needIntersections)
        {
            EvaluateIntersectionSnaps(segments!, circles!, arcs!, apertureBox, rawWorldPoint, snapApertureWorld, ref best);
        }

        if (needPerpendicular && basePoint is Point2D fromPt)
        {
            EvaluatePerpendicularSnaps(segments!, circles!, arcs!, fromPt, rawWorldPoint, snapApertureWorld, ref best);
        }

        return best;
    }

    private static bool ShouldExclude(CadEntity candidate, CadEntity? exclude) =>
        exclude is not null && (ReferenceEquals(candidate, exclude) || candidate.Id == exclude.Id);

    private static void CollectEntityGeometry(
        CadEntity entity,
        List<SegmentCandidate> segments,
        List<CircleEntity> circles,
        List<ArcEntity> arcs)
    {
        switch (entity)
        {
            case LineEntity line:
                segments.Add(new SegmentCandidate(line, 0, line.Start, line.End, BoundingBox2D.FromPoints(line.Start, line.End)));
                break;

            case RectangleEntity rect:
                Point2D bl = rect.BottomLeft;
                Point2D br = rect.BottomRight;
                Point2D tr = rect.TopRight;
                Point2D tl = rect.TopLeft;
                segments.Add(new SegmentCandidate(rect, 0, bl, br, BoundingBox2D.FromPoints(bl, br)));
                segments.Add(new SegmentCandidate(rect, 1, br, tr, BoundingBox2D.FromPoints(br, tr)));
                segments.Add(new SegmentCandidate(rect, 2, tr, tl, BoundingBox2D.FromPoints(tr, tl)));
                segments.Add(new SegmentCandidate(rect, 3, tl, bl, BoundingBox2D.FromPoints(tl, bl)));
                break;

            case PolylineEntity poly when poly.Vertices.Count >= 2:
                for (int i = 0; i < poly.Vertices.Count - 1; i++)
                {
                    Point2D a = poly.Vertices[i];
                    Point2D b = poly.Vertices[i + 1];
                    segments.Add(new SegmentCandidate(poly, i, a, b, BoundingBox2D.FromPoints(a, b)));
                }

                if (poly.IsClosed && poly.Vertices.Count >= 3)
                {
                    Point2D a = poly.Vertices[^1];
                    Point2D b = poly.Vertices[0];
                    segments.Add(new SegmentCandidate(poly, poly.Vertices.Count - 1, a, b, BoundingBox2D.FromPoints(a, b)));
                }
                break;

            case CircleEntity circle:
                circles.Add(circle);
                break;

            case ArcEntity arc:
                arcs.Add(arc);
                break;
        }
    }

    private static void EvaluateDirectEntitySnaps(
        CadEntity entity,
        Point2D rawWorldPoint,
        double aperture,
        SnapType enabledSnaps,
        Point2D? basePoint,
        ref SnapResult? best)
    {
        switch (entity)
        {
            case LineEntity line:
                if ((enabledSnaps & SnapType.Endpoint) != 0)
                {
                    ConsiderCandidate(line.Start, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(line.End, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Midpoint) != 0)
                {
                    ConsiderCandidate(line.Midpoint, SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                }
                break;

            case RectangleEntity rect:
                if ((enabledSnaps & SnapType.Endpoint) != 0)
                {
                    ConsiderCandidate(rect.BottomLeft, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(rect.BottomRight, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(rect.TopRight, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(rect.TopLeft, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Midpoint) != 0)
                {
                    ConsiderCandidate(rect.BottomLeft.MidpointTo(rect.BottomRight), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(rect.BottomRight.MidpointTo(rect.TopRight), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(rect.TopRight.MidpointTo(rect.TopLeft), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(rect.TopLeft.MidpointTo(rect.BottomLeft), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Center) != 0)
                {
                    ConsiderCandidate(rect.Center, SnapType.Center, rawWorldPoint, aperture, ref best);
                }
                break;

            case PolylineEntity poly:
                if ((enabledSnaps & SnapType.Endpoint) != 0)
                {
                    foreach (Point2D v in poly.Vertices)
                    {
                        ConsiderCandidate(v, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    }
                }

                if ((enabledSnaps & SnapType.Midpoint) != 0 && poly.Vertices.Count >= 2)
                {
                    for (int i = 0; i < poly.Vertices.Count - 1; i++)
                    {
                        ConsiderCandidate(poly.Vertices[i].MidpointTo(poly.Vertices[i + 1]), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                    }

                    if (poly.IsClosed && poly.Vertices.Count >= 3)
                    {
                        ConsiderCandidate(poly.Vertices[^1].MidpointTo(poly.Vertices[0]), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                    }
                }
                break;

            case CircleEntity circle:
                if ((enabledSnaps & SnapType.Center) != 0)
                {
                    ConsiderCandidate(circle.Center, SnapType.Center, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Quadrant) != 0)
                {
                    ConsiderCandidate(new Point2D(circle.Center.X + circle.Radius, circle.Center.Y), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(new Point2D(circle.Center.X, circle.Center.Y + circle.Radius), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(new Point2D(circle.Center.X - circle.Radius, circle.Center.Y), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(new Point2D(circle.Center.X, circle.Center.Y - circle.Radius), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                }
                break;

            case ArcEntity arc:
                if ((enabledSnaps & SnapType.Endpoint) != 0)
                {
                    ConsiderCandidate(arc.StartPoint, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    ConsiderCandidate(arc.EndPoint, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Midpoint) != 0)
                {
                    ConsiderCandidate(arc.MidPoint, SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Center) != 0)
                {
                    ConsiderCandidate(arc.Center, SnapType.Center, rawWorldPoint, aperture, ref best);
                }

                if ((enabledSnaps & SnapType.Quadrant) != 0)
                {
                    ReadOnlySpan<double> cardinals = [0.0, Math.PI * 0.5, Math.PI, Math.PI * 1.5];
                    foreach (double angle in cardinals)
                    {
                        if (GeometryMath.IsAngleWithinSweep(angle, arc.StartAngle, arc.SweepAngle))
                        {
                            ConsiderCandidate(arc.PointAtAngle(angle), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                        }
                    }
                }
                break;

            case DimensionEntity dim:
                {
                    DimensionLayout layout = dim.ComputeLayout();
                    if ((enabledSnaps & SnapType.Endpoint) != 0)
                    {
                        ConsiderCandidate(dim.Point1, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                        ConsiderCandidate(dim.Point2, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                        ConsiderCandidate(layout.DimStart, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                        ConsiderCandidate(layout.DimEnd, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    }

                    if ((enabledSnaps & SnapType.Midpoint) != 0)
                    {
                        ConsiderCandidate(layout.DimStart.MidpointTo(layout.DimEnd), SnapType.Midpoint, rawWorldPoint, aperture, ref best);
                    }
                    break;
                }

            case TextEntity text:
                if ((enabledSnaps & SnapType.Endpoint) != 0)
                {
                    ConsiderCandidate(text.InsertionPoint, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                }
                break;

            case HatchEntity hatch:
                if ((enabledSnaps & SnapType.Center) != 0 && (hatch.IsCircular || hatch.BoundaryVertices.Count >= 3))
                {
                    ConsiderCandidate(hatch.Centroid, SnapType.Center, rawWorldPoint, aperture, ref best);
                }

                if (hatch.IsCircular)
                {
                    if ((enabledSnaps & SnapType.Quadrant) != 0)
                    {
                        Point2D c = hatch.CircleCenter!.Value;
                        double r = hatch.CircleRadius;
                        ConsiderCandidate(new Point2D(c.X + r, c.Y), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                        ConsiderCandidate(new Point2D(c.X, c.Y + r), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                        ConsiderCandidate(new Point2D(c.X - r, c.Y), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                        ConsiderCandidate(new Point2D(c.X, c.Y - r), SnapType.Quadrant, rawWorldPoint, aperture, ref best);
                    }
                }
                else if ((enabledSnaps & SnapType.Endpoint) != 0)
                {
                    foreach (Point2D v in hatch.BoundaryVertices)
                    {
                        ConsiderCandidate(v, SnapType.Endpoint, rawWorldPoint, aperture, ref best);
                    }
                }
                break;
        }

        _ = basePoint; // Reserved for future entity-specific base-relative snaps
    }

    private static void EvaluateIntersectionSnaps(
        List<SegmentCandidate> segments,
        List<CircleEntity> circles,
        List<ArcEntity> arcs,
        BoundingBox2D apertureBox,
        Point2D rawWorldPoint,
        double aperture,
        ref SnapResult? best)
    {
        // Spatial pre-filter against aperture box to avoid O(N²) intersection checks across the entire drawing.
        var nearSegments = new List<SegmentCandidate>();
        foreach (SegmentCandidate seg in segments)
        {
            if (seg.Box.Intersects(apertureBox))
            {
                nearSegments.Add(seg);
            }
        }

        var nearCircles = new List<CircleCandidate>();
        foreach (CircleEntity circle in circles)
        {
            BoundingBox2D box = circle.GetBoundingBox();
            if (box.Intersects(apertureBox))
            {
                nearCircles.Add(new CircleCandidate(circle, box));
            }
        }

        var nearArcs = new List<ArcCandidate>();
        foreach (ArcEntity arc in arcs)
        {
            BoundingBox2D box = arc.GetBoundingBox();
            if (box.Intersects(apertureBox))
            {
                nearArcs.Add(new ArcCandidate(arc, box));
            }
        }

        // Segment–Segment intersections
        for (int i = 0; i < nearSegments.Count; i++)
        {
            SegmentCandidate s1 = nearSegments[i];
            for (int j = i + 1; j < nearSegments.Count; j++)
            {
                SegmentCandidate s2 = nearSegments[j];

                // Skip segments of the same Rectangle or adjacent segments of the same Polyline
                // (their shared corners are already handled by Endpoint snap).
                if (ReferenceEquals(s1.Owner, s2.Owner))
                {
                    if (s1.Owner is RectangleEntity)
                    {
                        continue;
                    }

                    if (s1.Owner is PolylineEntity poly && AreAdjacentPolylineSegments(s1.Index, s2.Index, poly))
                    {
                        continue;
                    }
                }

                if (!s1.Box.Intersects(s2.Box))
                {
                    continue;
                }

                if (GeometryMath.TryIntersectSegments(s1.A, s1.B, s2.A, s2.B, out Point2D hit))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }

            // Segment–Circle intersections
            foreach (CircleCandidate cc in nearCircles)
            {
                if (!s1.Box.Intersects(cc.Box))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectSegmentWithCircle(s1.A, s1.B, cc.Circle.Center, cc.Circle.Radius))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }

            // Segment–Arc intersections
            foreach (ArcCandidate ac in nearArcs)
            {
                if (!s1.Box.Intersects(ac.Box))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectSegmentWithArc(
                    s1.A, s1.B, ac.Arc.Center, ac.Arc.Radius, ac.Arc.StartAngle, ac.Arc.SweepAngle))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }
        }

        // Circle–Circle & Circle–Arc intersections
        for (int i = 0; i < nearCircles.Count; i++)
        {
            CircleCandidate c1 = nearCircles[i];
            for (int j = i + 1; j < nearCircles.Count; j++)
            {
                CircleCandidate c2 = nearCircles[j];
                if (!c1.Box.Intersects(c2.Box))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectCircles(c1.Circle.Center, c1.Circle.Radius, c2.Circle.Center, c2.Circle.Radius))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }

            foreach (ArcCandidate ac in nearArcs)
            {
                if (!c1.Box.Intersects(ac.Box))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectCircleWithArc(
                    c1.Circle.Center, c1.Circle.Radius, ac.Arc.Center, ac.Arc.Radius, ac.Arc.StartAngle, ac.Arc.SweepAngle))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }
        }

        // Arc–Arc intersections
        for (int i = 0; i < nearArcs.Count; i++)
        {
            ArcCandidate a1 = nearArcs[i];
            for (int j = i + 1; j < nearArcs.Count; j++)
            {
                ArcCandidate a2 = nearArcs[j];
                if (!a1.Box.Intersects(a2.Box))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectArcs(
                    a1.Arc.Center, a1.Arc.Radius, a1.Arc.StartAngle, a1.Arc.SweepAngle,
                    a2.Arc.Center, a2.Arc.Radius, a2.Arc.StartAngle, a2.Arc.SweepAngle))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }
        }
    }

    private static bool AreAdjacentPolylineSegments(int i, int j, PolylineEntity poly)
    {
        if (Math.Abs(i - j) == 1)
        {
            return true;
        }

        if (poly.IsClosed && poly.Vertices.Count >= 3)
        {
            int lastSeg = poly.Vertices.Count - 1;
            return (i == 0 && j == lastSeg) || (j == 0 && i == lastSeg);
        }

        return false;
    }

    private static void EvaluatePerpendicularSnaps(
        List<SegmentCandidate> segments,
        List<CircleEntity> circles,
        List<ArcEntity> arcs,
        Point2D fromPoint,
        Point2D rawWorldPoint,
        double aperture,
        ref SnapResult? best)
    {
        foreach (SegmentCandidate seg in segments)
        {
            if (GeometryMath.TryGetPerpendicularFootOnSegment(fromPoint, seg.A, seg.B, out Point2D foot))
            {
                ConsiderCandidate(foot, SnapType.Perpendicular, rawWorldPoint, aperture, ref best);
            }
        }

        foreach (CircleEntity circle in circles)
        {
            foreach (Point2D pt in GeometryMath.GetPerpendicularPointsOnCircle(fromPoint, circle.Center, circle.Radius))
            {
                ConsiderCandidate(pt, SnapType.Perpendicular, rawWorldPoint, aperture, ref best);
            }
        }

        foreach (ArcEntity arc in arcs)
        {
            foreach (Point2D pt in GeometryMath.GetPerpendicularPointsOnCircle(fromPoint, arc.Center, arc.Radius))
            {
                if (GeometryMath.IsAngleWithinSweep((pt - arc.Center).Angle, arc.StartAngle, arc.SweepAngle, 1e-6))
                {
                    ConsiderCandidate(pt, SnapType.Perpendicular, rawWorldPoint, aperture, ref best);
                }
            }
        }
    }

    private static void ConsiderCandidate(
        Point2D candidate,
        SnapType type,
        Point2D rawWorldPoint,
        double aperture,
        ref SnapResult? best)
    {
        double dist = rawWorldPoint.DistanceTo(candidate);
        if (dist > aperture)
        {
            return;
        }

        if (best is not SnapResult current)
        {
            best = new SnapResult(candidate, type, dist);
            return;
        }

        if (dist < current.Distance - 1e-6 ||
            (Math.Abs(dist - current.Distance) <= 1e-6 && GetPriority(type) < GetPriority(current.Type)))
        {
            best = new SnapResult(candidate, type, dist);
        }
    }

    private static int GetPriority(SnapType type) => type switch
    {
        SnapType.Endpoint => 0,
        SnapType.Intersection => 1,
        SnapType.Midpoint => 2,
        SnapType.Center => 3,
        SnapType.Quadrant => 4,
        SnapType.Perpendicular => 5,
        _ => 10
    };

    private static double SnapToStep(double value, double step) => Math.Round(value / step) * step;
}
