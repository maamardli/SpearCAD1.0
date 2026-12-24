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

    /// <summary>
    /// Resolves <paramref name="rawWorldPoint"/> using OSNAP (highest priority), Ortho, and Grid Snap.
    /// </summary>
    public static SnapResolution ResolvePoint(
        CadDocument document,
        Point2D rawWorldPoint,
        double snapApertureWorld,
        SnapOptions options,
        Point2D? basePoint = null,
        CadEntity? excludeEntity = null)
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
                excludeEntity);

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
                // Keep the Ortho-locked axis exact and snap only the free axis to the grid.
                resolved = Math.Abs(resolved.Y - orthoAnchor.Y) <= 1e-9
                    ? new Point2D(SnapToStep(resolved.X, step), orthoAnchor.Y)
                    : new Point2D(orthoAnchor.X, SnapToStep(resolved.Y, step));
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
        CadEntity? excludeEntity = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (snapApertureWorld <= 0.0 || enabledSnaps == SnapType.None)
        {
            return null;
        }

        SnapResult? best = null;
        var segments = new List<SegmentCandidate>();
        var circles = new List<CircleEntity>();
        var arcs = new List<ArcEntity>();

        foreach (CadEntity entity in document.Entities)
        {
            if (ShouldExclude(entity, excludeEntity) || !document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            CollectEntityGeometry(entity, segments, circles, arcs);
            EvaluateDirectEntitySnaps(entity, rawWorldPoint, snapApertureWorld, enabledSnaps, basePoint, ref best);
        }

        if ((enabledSnaps & SnapType.Intersection) != 0)
        {
            EvaluateIntersectionSnaps(segments, circles, arcs, rawWorldPoint, snapApertureWorld, ref best);
        }

        if ((enabledSnaps & SnapType.Perpendicular) != 0 && basePoint is Point2D fromPt)
        {
            EvaluatePerpendicularSnaps(segments, circles, arcs, fromPt, rawWorldPoint, snapApertureWorld, ref best);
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
        Point2D rawWorldPoint,
        double aperture,
        ref SnapResult? best)
    {
        // Segment–Segment intersections
        for (int i = 0; i < segments.Count; i++)
        {
            SegmentCandidate s1 = segments[i];
            for (int j = i + 1; j < segments.Count; j++)
            {
                SegmentCandidate s2 = segments[j];

                // Skip segments of the same Rectangle or adjacent segments of the same Polyline
                // (their shared corners are already handled by Endpoint snap).
                if (ReferenceEquals(s1.Owner, s2.Owner) && s1.Owner is RectangleEntity)
                {
                    continue;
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
            foreach (CircleEntity circle in circles)
            {
                if (!s1.Box.Intersects(circle.GetBoundingBox()))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectSegmentWithCircle(s1.A, s1.B, circle.Center, circle.Radius))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }

            // Segment–Arc intersections
            foreach (ArcEntity arc in arcs)
            {
                if (!s1.Box.Intersects(arc.GetBoundingBox()))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectSegmentWithArc(
                    s1.A, s1.B, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }
        }

        // Circle–Circle intersections
        for (int i = 0; i < circles.Count; i++)
        {
            CircleEntity c1 = circles[i];
            BoundingBox2D box1 = c1.GetBoundingBox();
            for (int j = i + 1; j < circles.Count; j++)
            {
                CircleEntity c2 = circles[j];
                if (!box1.Intersects(c2.GetBoundingBox()))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectCircles(c1.Center, c1.Radius, c2.Center, c2.Radius))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }

            // Circle–Arc intersections
            foreach (ArcEntity arc in arcs)
            {
                if (!box1.Intersects(arc.GetBoundingBox()))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectCircleWithArc(
                    c1.Center, c1.Radius, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }
        }

        // Arc–Arc intersections
        for (int i = 0; i < arcs.Count; i++)
        {
            ArcEntity a1 = arcs[i];
            BoundingBox2D box1 = a1.GetBoundingBox();
            for (int j = i + 1; j < arcs.Count; j++)
            {
                ArcEntity a2 = arcs[j];
                if (!box1.Intersects(a2.GetBoundingBox()))
                {
                    continue;
                }

                foreach (Point2D hit in GeometryMath.IntersectArcs(
                    a1.Center, a1.Radius, a1.StartAngle, a1.SweepAngle,
                    a2.Center, a2.Radius, a2.StartAngle, a2.SweepAngle))
                {
                    ConsiderCandidate(hit, SnapType.Intersection, rawWorldPoint, aperture, ref best);
                }
            }
        }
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
