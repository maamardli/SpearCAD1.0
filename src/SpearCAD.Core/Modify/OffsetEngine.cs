using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Offsets Line, Rectangle, and Polyline entities by a positive world distance in meters
/// toward the chosen cursor side (ideal for 0.20 m exterior walls and 0.10 m interior partitions).
/// </summary>
public static class OffsetEngine
{
    public static bool TryOffset(
        CadEntity source,
        double distance,
        Point2D sidePoint,
        out CadEntity? result)
    {
        ArgumentNullException.ThrowIfNull(source);
        result = null;

        if (distance <= 1e-6 || double.IsNaN(distance) || double.IsInfinity(distance))
        {
            return false;
        }

        return source switch
        {
            LineEntity line => TryOffsetLine(line, distance, sidePoint, out result),
            RectangleEntity rect => TryOffsetRectangle(rect, distance, sidePoint, out result),
            PolylineEntity poly => TryOffsetPolyline(poly, distance, sidePoint, out result),
            _ => false
        };
    }

    private static bool TryOffsetLine(
        LineEntity line,
        double distance,
        Point2D sidePoint,
        out CadEntity? result)
    {
        Vector2D dir = line.End - line.Start;
        if (dir.Length <= 1e-9)
        {
            result = null;
            return false;
        }

        Vector2D normal = dir.Normalized().Perpendicular();
        double sign = (sidePoint - line.Start).Dot(normal) >= 0.0 ? 1.0 : -1.0;
        Vector2D shift = normal * (sign * distance);

        result = new LineEntity(line.Start + shift, line.End + shift)
        {
            LayerName = line.LayerName,
            ColorOverride = line.ColorOverride
        };
        return true;
    }

    private static bool TryOffsetRectangle(
        RectangleEntity rect,
        double distance,
        Point2D sidePoint,
        out CadEntity? result)
    {
        bool isInside = rect.GetBoundingBox().Contains(sidePoint);

        if (isInside)
        {
            double newWidth = rect.Width - 2.0 * distance;
            double newHeight = rect.Height - 2.0 * distance;
            if (newWidth <= 1e-6 || newHeight <= 1e-6)
            {
                result = null;
                return false;
            }

            result = new RectangleEntity(
                new Point2D(rect.Corner.X + distance, rect.Corner.Y + distance),
                newWidth,
                newHeight)
            {
                LayerName = rect.LayerName,
                ColorOverride = rect.ColorOverride
            };
            return true;
        }

        result = new RectangleEntity(
            new Point2D(rect.Corner.X - distance, rect.Corner.Y - distance),
            rect.Width + 2.0 * distance,
            rect.Height + 2.0 * distance)
        {
            LayerName = rect.LayerName,
            ColorOverride = rect.ColorOverride
        };
        return true;
    }

    private static bool TryOffsetPolyline(
        PolylineEntity poly,
        double distance,
        Point2D sidePoint,
        out CadEntity? result)
    {
        result = null;
        if (poly.Vertices.Count < 2)
        {
            return false;
        }

        var rawSegments = new List<(Point2D A, Point2D B)>();
        for (int i = 0; i < poly.Vertices.Count - 1; i++)
        {
            Point2D a = poly.Vertices[i];
            Point2D b = poly.Vertices[i + 1];
            if (a.DistanceTo(b) > 1e-9)
            {
                rawSegments.Add((a, b));
            }
        }

        bool isClosed = poly.IsClosed && poly.Vertices.Count >= 3;
        if (isClosed && poly.Vertices[^1].DistanceTo(poly.Vertices[0]) > 1e-9)
        {
            rawSegments.Add((poly.Vertices[^1], poly.Vertices[0]));
        }

        if (rawSegments.Count == 0)
        {
            return false;
        }

        // Determine consistent left/right orientation from the segment closest to the user's cursor.
        int closestIdx = 0;
        double minDist = double.PositiveInfinity;
        for (int i = 0; i < rawSegments.Count; i++)
        {
            double d = GeometryMath.DistancePointToSegment(sidePoint, rawSegments[i].A, rawSegments[i].B);
            if (d < minDist)
            {
                minDist = d;
                closestIdx = i;
            }
        }

        (Point2D refA, Point2D refB) = rawSegments[closestIdx];
        Vector2D refNormal = (refB - refA).Normalized().Perpendicular();
        double sideSign = (sidePoint - refA).Dot(refNormal) >= 0.0 ? 1.0 : -1.0;

        var shifted = new List<(Point2D S, Point2D E, Point2D OriginalStart)>(rawSegments.Count);
        foreach ((Point2D a, Point2D b) in rawSegments)
        {
            Vector2D n = (b - a).Normalized().Perpendicular() * (sideSign * distance);
            shifted.Add((a + n, b + n, a));
        }

        var offsetVertices = new List<Point2D>(rawSegments.Count + 1);
        double maxMiterDistance = distance * 10.0;

        if (isClosed && shifted.Count >= 2)
        {
            for (int i = 0; i < shifted.Count; i++)
            {
                var prev = shifted[(i - 1 + shifted.Count) % shifted.Count];
                var curr = shifted[i];
                offsetVertices.Add(ComputeMiterVertex(prev.S, prev.E, curr.S, curr.E, curr.OriginalStart, maxMiterDistance));
            }
        }
        else
        {
            offsetVertices.Add(shifted[0].S);
            for (int i = 1; i < shifted.Count; i++)
            {
                var prev = shifted[i - 1];
                var curr = shifted[i];
                offsetVertices.Add(ComputeMiterVertex(prev.S, prev.E, curr.S, curr.E, curr.OriginalStart, maxMiterDistance));
            }
            offsetVertices.Add(shifted[^1].E);
        }

        result = new PolylineEntity(offsetVertices, isClosed)
        {
            LayerName = poly.LayerName,
            ColorOverride = poly.ColorOverride
        };
        return true;
    }

    private static Point2D ComputeMiterVertex(
        Point2D prevStart,
        Point2D prevEnd,
        Point2D currStart,
        Point2D currEnd,
        Point2D originalCorner,
        double maxMiterDistance)
    {
        if (GeometryMath.TryIntersectInfiniteLines(prevStart, prevEnd, currStart, currEnd, out Point2D miter) &&
            miter.DistanceTo(originalCorner) <= maxMiterDistance)
        {
            return miter;
        }

        return prevEnd.MidpointTo(currStart);
    }
}
