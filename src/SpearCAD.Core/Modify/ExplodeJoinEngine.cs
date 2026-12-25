using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Pure engine for Explode (Décomposer: Rectangle / Polyline / Hatch → primitive Lines/Circle)
/// and Join (Joindre: contiguous Lines / open Polylines → Polyline or simplified collinear Line).
/// </summary>
public static class ExplodeJoinEngine
{
    public const double DefaultJoinTolerance = 1e-3;

    public static bool TryExplode(
        CadDocument document,
        IReadOnlyList<CadEntity> selection,
        out ICommandAction? command,
        out IReadOnlyList<CadEntity> createdEntities)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(selection);

        var toRemove = new List<CadEntity>();
        var created = new List<CadEntity>();
        var seen = new HashSet<Guid>();

        foreach (CadEntity entity in selection)
        {
            if (!seen.Add(entity.Id))
            {
                continue;
            }

            CadLayer layer = document.GetEffectiveLayer(entity);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            List<CadEntity> parts = DecomposeEntity(entity);
            if (parts.Count == 0)
            {
                continue;
            }

            toRemove.Add(entity);
            created.AddRange(parts);
        }

        if (toRemove.Count == 0)
        {
            command = null;
            createdEntities = [];
            return false;
        }

        command = new ReplaceEntitiesCommand(document, toRemove, created, "Explode");
        createdEntities = created;
        return true;
    }

    public static bool TryJoin(
        CadDocument document,
        IReadOnlyList<CadEntity> selection,
        double tolerance,
        out ICommandAction? command,
        out IReadOnlyList<CadEntity> createdEntities)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(selection);

        double tol = Math.Max(1e-6, tolerance);
        var chains = new List<JoinChain>();
        var seen = new HashSet<Guid>();

        foreach (CadEntity entity in selection)
        {
            if (!seen.Add(entity.Id))
            {
                continue;
            }

            CadLayer layer = document.GetEffectiveLayer(entity);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            switch (entity)
            {
                case LineEntity line when line.Length > 1e-7:
                    chains.Add(new JoinChain([line.Start, line.End], [line], line.LayerName, line.ColorOverride));
                    break;

                case PolylineEntity poly when !poly.IsClosed && poly.Vertices.Count >= 2:
                    chains.Add(new JoinChain([.. poly.Vertices], [poly], poly.LayerName, poly.ColorOverride));
                    break;
            }
        }

        if (chains.Count < 2)
        {
            command = null;
            createdEntities = [];
            return false;
        }

        var consumed = new List<CadEntity>();
        var created = new List<CadEntity>();
        var used = new bool[chains.Count];

        for (int i = 0; i < chains.Count; i++)
        {
            if (used[i])
            {
                continue;
            }

            used[i] = true;
            JoinChain current = chains[i];
            bool extended;

            do
            {
                extended = false;
                for (int j = 0; j < chains.Count; j++)
                {
                    if (used[j])
                    {
                        continue;
                    }

                    JoinChain candidate = chains[j];
                    Point2D curStart = current.Points[0];
                    Point2D curEnd = current.Points[^1];
                    Point2D candStart = candidate.Points[0];
                    Point2D candEnd = candidate.Points[^1];

                    if (curEnd.DistanceTo(candStart) <= tol)
                    {
                        AppendPoints(current.Points, candidate.Points, reverseCandidate: false);
                    }
                    else if (curEnd.DistanceTo(candEnd) <= tol)
                    {
                        AppendPoints(current.Points, candidate.Points, reverseCandidate: true);
                    }
                    else if (curStart.DistanceTo(candEnd) <= tol)
                    {
                        PrependPoints(current.Points, candidate.Points, reverseCandidate: false);
                    }
                    else if (curStart.DistanceTo(candStart) <= tol)
                    {
                        PrependPoints(current.Points, candidate.Points, reverseCandidate: true);
                    }
                    else
                    {
                        continue;
                    }

                    current.Sources.AddRange(candidate.Sources);
                    used[j] = true;
                    extended = true;
                }
            }
            while (extended);

            if (current.Sources.Count < 2)
            {
                continue;
            }

            bool isClosed = false;
            if (current.Points.Count >= 4 && current.Points[0].DistanceTo(current.Points[^1]) <= tol)
            {
                current.Points.RemoveAt(current.Points.Count - 1);
                isClosed = true;
            }

            List<Point2D> simplified = SimplifyCollinearVertices(current.Points, isClosed);
            if (simplified.Count < 2)
            {
                continue;
            }

            CadEntity joinedEntity = !isClosed && simplified.Count == 2
                ? new LineEntity(simplified[0], simplified[1])
                {
                    LayerName = current.LayerName,
                    ColorOverride = current.ColorOverride
                }
                : new PolylineEntity(simplified, isClosed)
                {
                    LayerName = current.LayerName,
                    ColorOverride = current.ColorOverride
                };

            consumed.AddRange(current.Sources);
            created.Add(joinedEntity);
        }

        if (consumed.Count == 0 || created.Count == 0)
        {
            command = null;
            createdEntities = [];
            return false;
        }

        command = new ReplaceEntitiesCommand(document, consumed, created, "Join");
        createdEntities = created;
        return true;
    }

    private static List<CadEntity> DecomposeEntity(CadEntity entity)
    {
        var parts = new List<CadEntity>();

        void AddLine(Point2D a, Point2D b)
        {
            if (a.DistanceTo(b) > 1e-7)
            {
                parts.Add(new LineEntity(a, b)
                {
                    LayerName = entity.LayerName,
                    ColorOverride = entity.ColorOverride,
                    GroupId = null
                });
            }
        }

        switch (entity)
        {
            case RectangleEntity rect:
                AddLine(rect.BottomLeft, rect.BottomRight);
                AddLine(rect.BottomRight, rect.TopRight);
                AddLine(rect.TopRight, rect.TopLeft);
                AddLine(rect.TopLeft, rect.BottomLeft);
                break;

            case PolylineEntity poly when poly.Vertices.Count >= 2:
                for (int i = 0; i < poly.Vertices.Count - 1; i++)
                {
                    AddLine(poly.Vertices[i], poly.Vertices[i + 1]);
                }

                if (poly.IsClosed && poly.Vertices.Count >= 3)
                {
                    AddLine(poly.Vertices[^1], poly.Vertices[0]);
                }
                break;

            case HatchEntity hatch:
                if (hatch.IsCircular && hatch.CircleCenter is Point2D cc && hatch.CircleRadius > 1e-6)
                {
                    parts.Add(new CircleEntity(cc, hatch.CircleRadius)
                    {
                        LayerName = entity.LayerName,
                        ColorOverride = entity.ColorOverride,
                        GroupId = null
                    });
                }
                else if (hatch.BoundaryVertices.Count >= 3)
                {
                    for (int i = 0; i < hatch.BoundaryVertices.Count; i++)
                    {
                        Point2D a = hatch.BoundaryVertices[i];
                        Point2D b = hatch.BoundaryVertices[(i + 1) % hatch.BoundaryVertices.Count];
                        AddLine(a, b);
                    }
                }
                break;
        }

        return parts;
    }

    private sealed record JoinChain(
        List<Point2D> Points,
        List<CadEntity> Sources,
        string LayerName,
        Layers.CadColor? ColorOverride);

    private static void AppendPoints(List<Point2D> target, List<Point2D> candidate, bool reverseCandidate)
    {
        if (reverseCandidate)
        {
            for (int i = candidate.Count - 2; i >= 0; i--)
            {
                target.Add(candidate[i]);
            }
        }
        else
        {
            for (int i = 1; i < candidate.Count; i++)
            {
                target.Add(candidate[i]);
            }
        }
    }

    private static void PrependPoints(List<Point2D> target, List<Point2D> candidate, bool reverseCandidate)
    {
        var prefix = new List<Point2D>(candidate.Count - 1);
        if (reverseCandidate)
        {
            for (int i = candidate.Count - 1; i >= 1; i--)
            {
                prefix.Add(candidate[i]);
            }
        }
        else
        {
            for (int i = 0; i < candidate.Count - 1; i++)
            {
                prefix.Add(candidate[i]);
            }
        }

        target.InsertRange(0, prefix);
    }

    private static List<Point2D> SimplifyCollinearVertices(List<Point2D> points, bool isClosed)
    {
        if (points.Count <= 2)
        {
            return [.. points];
        }

        var result = new List<Point2D>(points.Count);
        int count = points.Count;

        for (int i = 0; i < count; i++)
        {
            if (!isClosed && (i == 0 || i == count - 1))
            {
                result.Add(points[i]);
                continue;
            }

            Point2D prev = points[(i - 1 + count) % count];
            Point2D curr = points[i];
            Point2D next = points[(i + 1) % count];

            Vector2D v1 = curr - prev;
            Vector2D v2 = next - curr;
            if (v1.Length <= 1e-8 || v2.Length <= 1e-8)
            {
                continue;
            }

            Vector2D u1 = v1.Normalized();
            Vector2D u2 = v2.Normalized();
            if (Math.Abs(u1.Cross(u2)) <= 1e-7 && u1.Dot(u2) > 0.0)
            {
                continue;
            }

            result.Add(curr);
        }

        return result;
    }
}
