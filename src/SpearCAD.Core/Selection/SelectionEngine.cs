using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Selection;

/// <summary>
/// Performs exact geometric Window (enclosed) and Crossing (intersected/enclosed) marquee selection
/// over a <see cref="CadDocument"/>.
/// </summary>
public static class SelectionEngine
{
    /// <summary>
    /// Returns all selectable entities in <paramref name="document"/> matching <paramref name="box"/>
    /// according to <paramref name="mode"/>, skipping invisible and locked layers.
    /// </summary>
    public static IReadOnlyList<CadEntity> SelectByBox(
        CadDocument document,
        BoundingBox2D box,
        SelectionMode mode)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (box.IsEmpty)
        {
            return [];
        }

        var selected = new List<CadEntity>();
        foreach (CadEntity entity in document.Entities)
        {
            CadLayer layer = document.GetEffectiveLayer(entity);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            bool matches = mode switch
            {
                SelectionMode.Window => IsEntityEnclosedInBox(entity, box),
                SelectionMode.Crossing => DoesEntityIntersectBox(entity, box),
                _ => false
            };

            if (matches)
            {
                selected.Add(entity);
            }
        }

        return selected;
    }

    public static bool IsEntityEnclosedInBox(CadEntity entity, BoundingBox2D box)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (box.IsEmpty)
        {
            return false;
        }

        BoundingBox2D eb = entity.GetBoundingBox();
        return !eb.IsEmpty &&
               eb.MinX >= box.MinX - GeometryMath.Epsilon &&
               eb.MaxX <= box.MaxX + GeometryMath.Epsilon &&
               eb.MinY >= box.MinY - GeometryMath.Epsilon &&
               eb.MaxY <= box.MaxY + GeometryMath.Epsilon;
    }

    public static bool DoesEntityIntersectBox(CadEntity entity, BoundingBox2D box)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (box.IsEmpty || !entity.GetBoundingBox().Intersects(box))
        {
            return false;
        }

        if (IsEntityEnclosedInBox(entity, box))
        {
            return true;
        }

        return entity switch
        {
            LineEntity line => GeometryMath.SegmentIntersectsBox(line.Start, line.End, box),
            RectangleEntity rect => RectangleIntersectsBox(rect, box),
            PolylineEntity poly => PolylineIntersectsBox(poly, box),
            CircleEntity circle => CircleIntersectsBox(circle, box),
            ArcEntity arc => ArcIntersectsBox(arc, box),
            DimensionEntity dim => DimensionIntersectsBox(dim, box),
            TextEntity text => TextIntersectsBox(text, box),
            _ => true
        };
    }

    private static bool DimensionIntersectsBox(DimensionEntity dim, BoundingBox2D box)
    {
        DimensionLayout layout = dim.ComputeLayout();
        return GeometryMath.SegmentIntersectsBox(layout.DimStart, layout.DimEnd, box) ||
               GeometryMath.SegmentIntersectsBox(layout.Ext1Start, layout.Ext1End, box) ||
               GeometryMath.SegmentIntersectsBox(layout.Ext2Start, layout.Ext2End, box);
    }

    private static bool TextIntersectsBox(TextEntity text, BoundingBox2D box)
    {
        if (box.Contains(text.InsertionPoint))
        {
            return true;
        }

        IReadOnlyList<Point2D> corners = text.GetBoundingCorners();
        return GeometryMath.SegmentIntersectsBox(corners[0], corners[1], box) ||
               GeometryMath.SegmentIntersectsBox(corners[1], corners[2], box) ||
               GeometryMath.SegmentIntersectsBox(corners[2], corners[3], box) ||
               GeometryMath.SegmentIntersectsBox(corners[3], corners[0], box);
    }

    private static bool RectangleIntersectsBox(RectangleEntity rect, BoundingBox2D box)
    {
        Point2D bl = rect.BottomLeft;
        Point2D br = rect.BottomRight;
        Point2D tr = rect.TopRight;
        Point2D tl = rect.TopLeft;

        return GeometryMath.SegmentIntersectsBox(bl, br, box) ||
               GeometryMath.SegmentIntersectsBox(br, tr, box) ||
               GeometryMath.SegmentIntersectsBox(tr, tl, box) ||
               GeometryMath.SegmentIntersectsBox(tl, bl, box);
    }

    private static bool PolylineIntersectsBox(PolylineEntity poly, BoundingBox2D box)
    {
        if (poly.Vertices.Count == 0)
        {
            return false;
        }

        if (poly.Vertices.Count == 1)
        {
            return box.Contains(poly.Vertices[0]);
        }

        for (int i = 0; i < poly.Vertices.Count - 1; i++)
        {
            if (GeometryMath.SegmentIntersectsBox(poly.Vertices[i], poly.Vertices[i + 1], box))
            {
                return true;
            }
        }

        return poly.IsClosed &&
               poly.Vertices.Count >= 3 &&
               GeometryMath.SegmentIntersectsBox(poly.Vertices[^1], poly.Vertices[0], box);
    }

    private static bool CircleIntersectsBox(CircleEntity circle, BoundingBox2D box)
    {
        Point2D c = circle.Center;
        double clampedX = Math.Clamp(c.X, box.MinX, box.MaxX);
        double clampedY = Math.Clamp(c.Y, box.MinY, box.MaxY);
        double minDist = c.DistanceTo(new Point2D(clampedX, clampedY));

        double maxDist = Math.Max(
            Math.Max(c.DistanceTo(new Point2D(box.MinX, box.MinY)), c.DistanceTo(new Point2D(box.MaxX, box.MinY))),
            Math.Max(c.DistanceTo(new Point2D(box.MaxX, box.MaxY)), c.DistanceTo(new Point2D(box.MinX, box.MaxY))));

        // Circumference crosses the box iff the box is neither wholly outside nor wholly inside the circle.
        return minDist <= circle.Radius + GeometryMath.Epsilon &&
               maxDist >= circle.Radius - GeometryMath.Epsilon;
    }

    private static bool ArcIntersectsBox(ArcEntity arc, BoundingBox2D box)
    {
        if (box.Contains(arc.StartPoint) || box.Contains(arc.EndPoint))
        {
            return true;
        }

        Point2D bl = new(box.MinX, box.MinY);
        Point2D br = new(box.MaxX, box.MinY);
        Point2D tr = new(box.MaxX, box.MaxY);
        Point2D tl = new(box.MinX, box.MaxY);

        return GeometryMath.IntersectSegmentWithArc(bl, br, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle).Count > 0 ||
               GeometryMath.IntersectSegmentWithArc(br, tr, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle).Count > 0 ||
               GeometryMath.IntersectSegmentWithArc(tr, tl, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle).Count > 0 ||
               GeometryMath.IntersectSegmentWithArc(tl, bl, arc.Center, arc.Radius, arc.StartAngle, arc.SweepAngle).Count > 0;
    }
}
