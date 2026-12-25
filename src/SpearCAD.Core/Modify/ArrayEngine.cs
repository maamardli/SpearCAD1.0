using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Pure engine for generating Rectangular (rows × columns) and Polar (circular) arrays
/// with per-instance <see cref="CadEntity.GroupId"/> remapping and live preview reuse.
/// </summary>
public static class ArrayEngine
{
    public const int MaxArrayItems = 500;

    public static IReadOnlyList<CadEntity> BuildRectangularPreview(
        IReadOnlyList<CadEntity> originals,
        int rows,
        int columns,
        double rowSpacing,
        double colSpacing)
    {
        ArgumentNullException.ThrowIfNull(originals);
        if (!IsValidRectangularParams(originals.Count, rows, columns, rowSpacing, colSpacing))
        {
            return [];
        }

        var results = new List<CadEntity>(originals.Count * (rows * columns - 1));
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                if (r == 0 && c == 0)
                {
                    continue;
                }

                var delta = new Vector2D(c * colSpacing, r * rowSpacing);
                var groupRemap = new Dictionary<Guid, Guid>();
                foreach (CadEntity orig in originals)
                {
                    CadEntity copy = GeometryTransformEngine.Translate(orig, delta);
                    RemapGroupId(orig, copy, groupRemap);
                    results.Add(copy);
                }
            }
        }

        return results;
    }

    public static ICommandAction CreateRectangularArrayCommand(
        CadDocument document,
        IReadOnlyList<CadEntity> originals,
        int rows,
        int columns,
        double rowSpacing,
        double colSpacing,
        string description = "Array")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(originals);

        if (rows < 1 || columns < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(rows), "Rows and columns must be at least 1.");
        }

        long total = (long)rows * columns;
        if (total < 2 || total > MaxArrayItems)
        {
            throw new ArgumentOutOfRangeException(nameof(rows), $"Array item count must be between 2 and {MaxArrayItems}.");
        }

        if (!double.IsFinite(rowSpacing) || !double.IsFinite(colSpacing))
        {
            throw new ArgumentOutOfRangeException(nameof(rowSpacing), "Spacing values must be finite.");
        }

        IReadOnlyList<CadEntity> added = BuildRectangularPreview(originals, rows, columns, rowSpacing, colSpacing);
        return new AddEntitiesCommand(document, added, description);
    }

    public static IReadOnlyList<CadEntity> BuildPolarPreview(
        IReadOnlyList<CadEntity> originals,
        Point2D center,
        int count,
        double totalAngleDegrees,
        bool rotateItems)
    {
        ArgumentNullException.ThrowIfNull(originals);
        if (!IsValidPolarParams(originals.Count, count, totalAngleDegrees))
        {
            return [];
        }

        double stepDegrees = Math.Abs(Math.Abs(totalAngleDegrees) - 360.0) <= 1e-6
            ? totalAngleDegrees / count
            : totalAngleDegrees / (count - 1);

        Point2D anchor = ComputeCombinedCenter(originals);
        var results = new List<CadEntity>(originals.Count * (count - 1));

        for (int i = 1; i < count; i++)
        {
            double angleRad = GeometryMath.DegreesToRadians(stepDegrees * i);
            var groupRemap = new Dictionary<Guid, Guid>();

            foreach (CadEntity orig in originals)
            {
                CadEntity copy;
                if (rotateItems)
                {
                    copy = GeometryTransformEngine.Rotate(orig, center, angleRad);
                }
                else
                {
                    Point2D rotatedAnchor = GeometryMath.RotatePoint(anchor, center, angleRad);
                    copy = GeometryTransformEngine.Translate(orig, rotatedAnchor - anchor);
                }

                RemapGroupId(orig, copy, groupRemap);
                results.Add(copy);
            }
        }

        return results;
    }

    public static ICommandAction CreatePolarArrayCommand(
        CadDocument document,
        IReadOnlyList<CadEntity> originals,
        Point2D center,
        int count,
        double totalAngleDegrees,
        bool rotateItems,
        string description = "Array")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(originals);

        if (count < 2 || count > MaxArrayItems)
        {
            throw new ArgumentOutOfRangeException(nameof(count), $"Polar array count must be between 2 and {MaxArrayItems}.");
        }

        if (!double.IsFinite(totalAngleDegrees) || Math.Abs(totalAngleDegrees) <= 1e-6)
        {
            throw new ArgumentOutOfRangeException(nameof(totalAngleDegrees), "Total angle must be a non-zero finite value.");
        }

        IReadOnlyList<CadEntity> added = BuildPolarPreview(originals, center, count, totalAngleDegrees, rotateItems);
        return new AddEntitiesCommand(document, added, description);
    }

    private static bool IsValidRectangularParams(int entityCount, int rows, int columns, double rowSpacing, double colSpacing)
    {
        if (entityCount == 0 || rows < 1 || columns < 1)
        {
            return false;
        }

        long total = (long)rows * columns;
        return total >= 2 &&
               total <= MaxArrayItems &&
               double.IsFinite(rowSpacing) &&
               double.IsFinite(colSpacing);
    }

    private static bool IsValidPolarParams(int entityCount, int count, double totalAngleDegrees) =>
        entityCount > 0 &&
        count >= 2 &&
        count <= MaxArrayItems &&
        double.IsFinite(totalAngleDegrees) &&
        Math.Abs(totalAngleDegrees) > 1e-6;

    private static Point2D ComputeCombinedCenter(IReadOnlyList<CadEntity> entities)
    {
        BoundingBox2D combined = BoundingBox2D.Empty;
        foreach (CadEntity e in entities)
        {
            BoundingBox2D b = e.GetBoundingBox();
            if (!b.IsEmpty)
            {
                combined = combined.Union(b);
            }
        }

        return combined.IsEmpty ? Point2D.Zero : combined.Center;
    }

    private static void RemapGroupId(CadEntity original, CadEntity copy, Dictionary<Guid, Guid> groupRemap)
    {
        if (original.GroupId is Guid oldGroupId)
        {
            if (!groupRemap.TryGetValue(oldGroupId, out Guid newGroupId))
            {
                newGroupId = Guid.NewGuid();
                groupRemap[oldGroupId] = newGroupId;
            }

            copy.GroupId = newGroupId;
        }
    }
}
