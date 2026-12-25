using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Extracts the minimal closed planar face enclosing a clicked seed point from intersecting
/// visible <see cref="LineEntity"/>, <see cref="RectangleEntity"/>, and <see cref="PolylineEntity"/>
/// segments (AutoCAD BHATCH-style wall-cavity / room auto-detection).
/// </summary>
public static class HatchBoundaryFinder
{
    private const int MaxWalkSteps = 512;

    public static bool TryFindEnclosingPolygon(
        CadDocument document,
        Point2D seedPoint,
        out List<Point2D> polygon,
        double snapTolerance = 1e-4)
    {
        polygon = [];
        ArgumentNullException.ThrowIfNull(document);

        double tol = Math.Max(1e-6, snapTolerance);
        List<(Point2D A, Point2D B)> rawSegments = CollectVisibleSegments(document, tol);
        if (rawSegments.Count < 3)
        {
            return false;
        }

        // Quick bounding check against seed point.
        double minX = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity;
        double maxY = double.NegativeInfinity;
        foreach ((Point2D a, Point2D b) in rawSegments)
        {
            if (a.X < minX) minX = a.X;
            if (b.X < minX) minX = b.X;
            if (a.X > maxX) maxX = a.X;
            if (b.X > maxX) maxX = b.X;
            if (a.Y < minY) minY = a.Y;
            if (b.Y < minY) minY = b.Y;
            if (a.Y > maxY) maxY = a.Y;
            if (b.Y > maxY) maxY = b.Y;
        }

        if (seedPoint.X <= minX || seedPoint.X >= maxX || seedPoint.Y <= minY || seedPoint.Y >= maxY)
        {
            return false;
        }

        // Precompute segment AABBs for fast overlap filtering during splitting.
        var boxes = new BoundingBox2D[rawSegments.Count];
        for (int i = 0; i < rawSegments.Count; i++)
        {
            boxes[i] = BoundingBox2D.FromPoints(rawSegments[i].A, rawSegments[i].B).Inflate(tol);
        }

        var splitParams = new List<double>[rawSegments.Count];
        for (int i = 0; i < rawSegments.Count; i++)
        {
            splitParams[i] = [0.0, 1.0];
        }

        for (int i = 0; i < rawSegments.Count; i++)
        {
            (Point2D a1, Point2D a2) = rawSegments[i];
            BoundingBox2D boxI = boxes[i];

            for (int j = i + 1; j < rawSegments.Count; j++)
            {
                if (!boxI.Intersects(boxes[j]))
                {
                    continue;
                }

                (Point2D b1, Point2D b2) = rawSegments[j];

                if (GeometryMath.TryIntersectSegments(a1, a2, b1, b2, out Point2D hit))
                {
                    double tI = Math.Clamp(GeometryMath.ProjectParameterOnSegment(hit, a1, a2), 0.0, 1.0);
                    double tJ = Math.Clamp(GeometryMath.ProjectParameterOnSegment(hit, b1, b2), 0.0, 1.0);
                    splitParams[i].Add(tI);
                    splitParams[j].Add(tJ);
                }
                else
                {
                    // Split touching T-junctions and overlapping collinear segments at endpoints.
                    TryAddEndpointSplit(splitParams[i], a1, a2, b1, tol);
                    TryAddEndpointSplit(splitParams[i], a1, a2, b2, tol);
                    TryAddEndpointSplit(splitParams[j], b1, b2, a1, tol);
                    TryAddEndpointSplit(splitParams[j], b1, b2, a2, tol);
                }
            }
        }

        // Build planar graph with snapped canonical vertices.
        var vertices = new List<Point2D>();
        var bucketMap = new Dictionary<(long, long), List<int>>();
        var edgeSet = new HashSet<(int, int)>();
        var adjacency = new List<List<int>>();

        int GetOrAddVertex(Point2D p)
        {
            long bx = (long)Math.Floor(p.X / tol);
            long by = (long)Math.Floor(p.Y / tol);

            for (long dx = -1; dx <= 1; dx++)
            {
                for (long dy = -1; dy <= 1; dy++)
                {
                    if (bucketMap.TryGetValue((bx + dx, by + dy), out List<int>? candidates))
                    {
                        foreach (int idx in candidates)
                        {
                            if (vertices[idx].DistanceTo(p) <= tol)
                            {
                                return idx;
                            }
                        }
                    }
                }
            }

            int newIdx = vertices.Count;
            vertices.Add(p);
            adjacency.Add([]);
            if (!bucketMap.TryGetValue((bx, by), out List<int>? list))
            {
                list = [];
                bucketMap[(bx, by)] = list;
            }
            list.Add(newIdx);
            return newIdx;
        }

        void AddEdge(int u, int v)
        {
            if (u == v)
            {
                return;
            }

            int lo = Math.Min(u, v);
            int hi = Math.Max(u, v);
            if (!edgeSet.Add((lo, hi)))
            {
                return;
            }

            adjacency[u].Add(v);
            adjacency[v].Add(u);
        }

        for (int i = 0; i < rawSegments.Count; i++)
        {
            (Point2D a, Point2D b) = rawSegments[i];
            List<double> ts = splitParams[i];
            ts.Sort();

            Point2D prevPt = a;
            int prevIdx = GetOrAddVertex(prevPt);

            for (int k = 1; k < ts.Count; k++)
            {
                double t = ts[k];
                Point2D curPt = a + (b - a) * t;
                if (curPt.DistanceTo(prevPt) <= tol)
                {
                    continue;
                }

                int curIdx = GetOrAddVertex(curPt);
                AddEdge(prevIdx, curIdx);
                prevPt = curPt;
                prevIdx = curIdx;
            }
        }

        // Iteratively prune dangling degree-1 vertices (wall spurs).
        var queue = new Queue<int>();
        for (int v = 0; v < vertices.Count; v++)
        {
            if (adjacency[v].Count == 1)
            {
                queue.Enqueue(v);
            }
        }

        while (queue.Count > 0)
        {
            int v = queue.Dequeue();
            if (adjacency[v].Count != 1)
            {
                continue;
            }

            int neighbor = adjacency[v][0];
            adjacency[v].Clear();
            adjacency[neighbor].Remove(v);
            if (adjacency[neighbor].Count == 1)
            {
                queue.Enqueue(neighbor);
            }
        }

        // Cast a +X horizontal ray from seedPoint using half-open [minY, maxY) rule
        // (and jitter fallback if seed sits exactly on an edge Y) to pick the closest edge on the right.
        if (!TryFindClosestRayHitEdge(vertices, adjacency, seedPoint, out int hitU, out int hitV))
        {
            return false;
        }

        Point2D pU = vertices[hitU];
        Point2D pV = vertices[hitV];
        double cross = (pV - pU).Cross(seedPoint - pU);
        if (Math.Abs(cross) <= 1e-10)
        {
            return false;
        }

        int startPrev = cross > 0.0 ? hitU : hitV;
        int startCurr = cross > 0.0 ? hitV : hitU;

        // Walk the minimal CCW interior face keeping seedPoint on the left.
        var walked = new List<Point2D> { vertices[startPrev] };
        int prev = startPrev;
        int curr = startCurr;

        for (int step = 0; step < MaxWalkSteps; step++)
        {
            walked.Add(vertices[curr]);
            List<int> neighbors = adjacency[curr];
            if (neighbors.Count < 2)
            {
                return false;
            }

            double backAngle = (vertices[prev] - vertices[curr]).Angle;
            int bestNext = -1;
            double bestCwTurn = double.PositiveInfinity;

            foreach (int next in neighbors)
            {
                if (next == prev)
                {
                    continue;
                }

                double outAngle = (vertices[next] - vertices[curr]).Angle;
                double cwTurn = NormalizePositiveAngle(backAngle - outAngle);
                if (cwTurn < bestCwTurn)
                {
                    bestCwTurn = cwTurn;
                    bestNext = next;
                }
            }

            if (bestNext < 0)
            {
                return false;
            }

            prev = curr;
            curr = bestNext;

            if (prev == startPrev && curr == startCurr)
            {
                break;
            }
        }

        if (prev != startPrev || curr != startCurr)
        {
            return false;
        }

        // Last vertex duplicates startPrev.
        if (walked.Count > 1 && walked[^1].DistanceTo(walked[0]) <= tol)
        {
            walked.RemoveAt(walked.Count - 1);
        }

        List<Point2D> simplified = SimplifyCollinearClosed(walked, tol);
        if (simplified.Count < 3)
        {
            return false;
        }

        double signedArea = GeometryMath.ComputePolygonSignedArea(simplified);
        if (signedArea <= 1e-6)
        {
            // Negative area means we walked the unbounded outer face.
            return false;
        }

        if (!GeometryMath.IsPointInPolygon(seedPoint, simplified))
        {
            return false;
        }

        polygon = simplified;
        return true;
    }

    private static List<(Point2D A, Point2D B)> CollectVisibleSegments(CadDocument document, double tol)
    {
        var segments = new List<(Point2D A, Point2D B)>();

        void AddSeg(Point2D a, Point2D b)
        {
            if (a.DistanceTo(b) > tol)
            {
                segments.Add((a, b));
            }
        }

        foreach (CadEntity entity in document.Entities)
        {
            if (!document.GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            switch (entity)
            {
                case LineEntity line:
                    AddSeg(line.Start, line.End);
                    break;

                case RectangleEntity rect:
                    AddSeg(rect.BottomLeft, rect.BottomRight);
                    AddSeg(rect.BottomRight, rect.TopRight);
                    AddSeg(rect.TopRight, rect.TopLeft);
                    AddSeg(rect.TopLeft, rect.BottomLeft);
                    break;

                case PolylineEntity poly when poly.Vertices.Count >= 2:
                    for (int i = 0; i < poly.Vertices.Count - 1; i++)
                    {
                        AddSeg(poly.Vertices[i], poly.Vertices[i + 1]);
                    }

                    if (poly.IsClosed && poly.Vertices.Count >= 3)
                    {
                        AddSeg(poly.Vertices[^1], poly.Vertices[0]);
                    }
                    break;
            }
        }

        return segments;
    }

    private static void TryAddEndpointSplit(List<double> targetParams, Point2D segA, Point2D segB, Point2D point, double tol)
    {
        double t = GeometryMath.ProjectParameterOnSegment(point, segA, segB);
        if (t <= 1e-6 || t >= 1.0 - 1e-6)
        {
            return;
        }

        Point2D proj = segA + (segB - segA) * t;
        if (proj.DistanceTo(point) <= tol)
        {
            targetParams.Add(t);
        }
    }

    private static bool TryFindClosestRayHitEdge(
        List<Point2D> vertices,
        List<List<int>> adjacency,
        Point2D seedPoint,
        out int hitU,
        out int hitV)
    {
        hitU = -1;
        hitV = -1;
        double[] yOffsets = [0.0, 1.37e-6, -2.11e-6];

        foreach (double yOff in yOffsets)
        {
            double rayY = seedPoint.Y + yOff;
            double bestX = double.PositiveInfinity;
            int bestU = -1;
            int bestV = -1;
            bool ambiguousVertexHit = false;

            for (int u = 0; u < vertices.Count; u++)
            {
                Point2D pu = vertices[u];
                foreach (int v in adjacency[u])
                {
                    if (v <= u)
                    {
                        continue;
                    }

                    Point2D pv = vertices[v];
                    double dy = pv.Y - pu.Y;
                    if (Math.Abs(dy) <= 1e-10)
                    {
                        if (Math.Abs(rayY - pu.Y) <= 1e-8 && Math.Max(pu.X, pv.X) > seedPoint.X)
                        {
                            ambiguousVertexHit = true;
                        }
                        continue;
                    }

                    double minY = Math.Min(pu.Y, pv.Y);
                    double maxY = Math.Max(pu.Y, pv.Y);
                    if (rayY < minY || rayY >= maxY)
                    {
                        continue;
                    }

                    if (Math.Abs(rayY - pu.Y) <= 1e-8 && pu.X > seedPoint.X)
                    {
                        ambiguousVertexHit = true;
                    }

                    double t = (rayY - pu.Y) / dy;
                    double ix = pu.X + t * (pv.X - pu.X);
                    if (ix <= seedPoint.X + 1e-9)
                    {
                        continue;
                    }

                    if (ix < bestX)
                    {
                        bestX = ix;
                        bestU = u;
                        bestV = v;
                    }
                }
            }

            if (!ambiguousVertexHit && bestU >= 0)
            {
                hitU = bestU;
                hitV = bestV;
                return true;
            }
        }

        // Final fallback: accept closest hit even if ray brushed a vertex.
        double fallbackBestX = double.PositiveInfinity;
        for (int u = 0; u < vertices.Count; u++)
        {
            Point2D pu = vertices[u];
            foreach (int v in adjacency[u])
            {
                if (v <= u)
                {
                    continue;
                }

                Point2D pv = vertices[v];
                double dy = pv.Y - pu.Y;
                if (Math.Abs(dy) <= 1e-10)
                {
                    continue;
                }

                double minY = Math.Min(pu.Y, pv.Y);
                double maxY = Math.Max(pu.Y, pv.Y);
                if (seedPoint.Y < minY || seedPoint.Y >= maxY)
                {
                    continue;
                }

                double t = (seedPoint.Y - pu.Y) / dy;
                double ix = pu.X + t * (pv.X - pu.X);
                if (ix > seedPoint.X + 1e-9 && ix < fallbackBestX)
                {
                    fallbackBestX = ix;
                    hitU = u;
                    hitV = v;
                }
            }
        }

        return hitU >= 0;
    }

    private static double NormalizePositiveAngle(double radians)
    {
        double a = radians % GeometryMath.TwoPi;
        if (a <= 1e-12)
        {
            a += GeometryMath.TwoPi;
        }

        return a;
    }

    private static List<Point2D> SimplifyCollinearClosed(List<Point2D> pts, double tol)
    {
        if (pts.Count <= 3)
        {
            return [.. pts];
        }

        var result = new List<Point2D>(pts.Count);
        int n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            Point2D prev = pts[(i - 1 + n) % n];
            Point2D curr = pts[i];
            Point2D next = pts[(i + 1) % n];

            Vector2D v1 = curr - prev;
            Vector2D v2 = next - curr;
            if (v1.Length <= tol || v2.Length <= tol)
            {
                continue;
            }

            Vector2D u1 = v1.Normalized();
            Vector2D u2 = v2.Normalized();
            if (Math.Abs(u1.Cross(u2)) <= 1e-6 && u1.Dot(u2) > 0.0)
            {
                continue;
            }

            result.Add(curr);
        }

        return result;
    }
}
