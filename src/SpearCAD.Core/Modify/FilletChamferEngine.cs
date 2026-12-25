using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Result returned by <see cref="FilletChamferEngine.TryFillet"/> and <see cref="FilletChamferEngine.TryChamfer"/>,
/// containing both the reversible command and the live preview geometry.
/// </summary>
public sealed record FilletChamferResult(
    ICommandAction Command,
    IReadOnlyList<CadEntity> PreviewEntities);

/// <summary>
/// Pure geometric engine for Fillet (Raccord, including R = 0 sharp corner cleanup)
/// and Chamfer (Chanfrein) between two non-parallel <see cref="LineEntity"/> segments.
/// </summary>
public static class FilletChamferEngine
{
    public static bool TryFillet(
        CadDocument document,
        LineEntity line1,
        Point2D click1,
        LineEntity line2,
        Point2D click2,
        double radius,
        string arcLayerName,
        out FilletChamferResult? result)
    {
        result = null;
        if (!TryPrepareCorner(document, line1, click1, line2, click2, out CornerFrame frame))
        {
            return false;
        }

        if (!double.IsFinite(radius) || radius < -1e-9)
        {
            return false;
        }

        radius = Math.Max(0.0, radius);

        if (radius <= 1e-6)
        {
            return TryBuildSharpCorner(line1, line2, frame, "Fillet", out result);
        }

        double cosTheta = Math.Clamp(frame.Dir1.Dot(frame.Dir2), -1.0, 1.0);
        double theta = Math.Acos(cosTheta);
        if (theta <= 1e-5 || theta >= Math.PI - 1e-5)
        {
            return false;
        }

        double halfTheta = theta * 0.5;
        double tangentDist = radius / Math.Tan(halfTheta);
        double len1 = frame.Kept1.DistanceTo(frame.Intersection);
        double len2 = frame.Kept2.DistanceTo(frame.Intersection);
        if (!double.IsFinite(tangentDist) ||
            tangentDist <= 1e-6 ||
            tangentDist >= len1 - 1e-6 ||
            tangentDist >= len2 - 1e-6)
        {
            return false;
        }

        Point2D t1 = frame.Intersection + frame.Dir1 * tangentDist;
        Point2D t2 = frame.Intersection + frame.Dir2 * tangentDist;

        Vector2D bisectorSum = frame.Dir1 + frame.Dir2;
        if (bisectorSum.LengthSquared <= 1e-18)
        {
            return false;
        }

        Vector2D bisector = bisectorSum.Normalized();
        double centerDist = radius / Math.Sin(halfTheta);
        Point2D center = frame.Intersection + bisector * centerDist;

        double a1 = Math.Atan2(t1.Y - center.Y, t1.X - center.X);
        double a2 = Math.Atan2(t2.Y - center.Y, t2.X - center.X);
        double sweep = NormalizeSignedAngle(a2 - a1);
        if (Math.Abs(sweep) <= 1e-6 || Math.Abs(sweep) >= Math.PI - 1e-6)
        {
            return false;
        }

        LineEntity updated1 = BuildTrimmedLine(line1, frame.KeepStart1, t1);
        LineEntity updated2 = BuildTrimmedLine(line2, frame.KeepStart2, t2);
        if (updated1.Length <= 1e-6 || updated2.Length <= 1e-6)
        {
            return false;
        }

        string effectiveArcLayer = string.IsNullOrWhiteSpace(arcLayerName)
            ? line1.LayerName
            : arcLayerName;

        var arc = new ArcEntity(center, radius, GeometryMath.NormalizeAngle(a1), sweep)
        {
            LayerName = effectiveArcLayer
        };

        var updateCmd = new UpdateEntitiesCommand(
            [
                new EntityStateChange(line1, line1.Clone(), updated1),
                new EntityStateChange(line2, line2.Clone(), updated2)
            ],
            "Fillet");
        var addCmd = new AddEntitiesCommand(document, [arc], "Fillet");
        var composite = new CompositeCommandAction([updateCmd, addCmd], "Fillet");

        result = new FilletChamferResult(composite, [updated1, updated2, arc]);
        return true;
    }

    public static bool TryChamfer(
        CadDocument document,
        LineEntity line1,
        Point2D click1,
        LineEntity line2,
        Point2D click2,
        double dist1,
        double dist2,
        string chamferLayerName,
        out FilletChamferResult? result)
    {
        result = null;
        if (!TryPrepareCorner(document, line1, click1, line2, click2, out CornerFrame frame))
        {
            return false;
        }

        if (!double.IsFinite(dist1) || !double.IsFinite(dist2) || dist1 < -1e-9 || dist2 < -1e-9)
        {
            return false;
        }

        dist1 = Math.Max(0.0, dist1);
        dist2 = Math.Max(0.0, dist2);

        if (dist1 <= 1e-6 && dist2 <= 1e-6)
        {
            return TryBuildSharpCorner(line1, line2, frame, "Chamfer", out result);
        }

        double len1 = frame.Kept1.DistanceTo(frame.Intersection);
        double len2 = frame.Kept2.DistanceTo(frame.Intersection);
        if (dist1 >= len1 - 1e-6 || dist2 >= len2 - 1e-6)
        {
            return false;
        }

        Point2D p1 = frame.Intersection + frame.Dir1 * dist1;
        Point2D p2 = frame.Intersection + frame.Dir2 * dist2;
        if (p1.DistanceTo(p2) <= 1e-6)
        {
            return false;
        }

        LineEntity updated1 = BuildTrimmedLine(line1, frame.KeepStart1, p1);
        LineEntity updated2 = BuildTrimmedLine(line2, frame.KeepStart2, p2);
        if (updated1.Length <= 1e-6 || updated2.Length <= 1e-6)
        {
            return false;
        }

        string effectiveLayer = string.IsNullOrWhiteSpace(chamferLayerName)
            ? line1.LayerName
            : chamferLayerName;

        var chamferLine = new LineEntity(p1, p2)
        {
            LayerName = effectiveLayer
        };

        var updateCmd = new UpdateEntitiesCommand(
            [
                new EntityStateChange(line1, line1.Clone(), updated1),
                new EntityStateChange(line2, line2.Clone(), updated2)
            ],
            "Chamfer");
        var addCmd = new AddEntitiesCommand(document, [chamferLine], "Chamfer");
        var composite = new CompositeCommandAction([updateCmd, addCmd], "Chamfer");

        result = new FilletChamferResult(composite, [updated1, updated2, chamferLine]);
        return true;
    }

    private readonly record struct CornerFrame(
        Point2D Intersection,
        Point2D Kept1,
        Point2D Kept2,
        bool KeepStart1,
        bool KeepStart2,
        Vector2D Dir1,
        Vector2D Dir2);

    private static bool TryPrepareCorner(
        CadDocument document,
        LineEntity line1,
        Point2D click1,
        LineEntity line2,
        Point2D click2,
        out CornerFrame frame)
    {
        frame = default;
        if (document is null || line1 is null || line2 is null || line1.Id == line2.Id)
        {
            return false;
        }

        CadLayer layer1 = document.GetEffectiveLayer(line1);
        CadLayer layer2 = document.GetEffectiveLayer(line2);
        if (!layer1.IsVisible || layer1.IsLocked || !layer2.IsVisible || layer2.IsLocked)
        {
            return false;
        }

        if (!GeometryMath.TryIntersectInfiniteLines(
                line1.Start,
                line1.End,
                line2.Start,
                line2.End,
                out Point2D intersection))
        {
            return false;
        }

        (Point2D kept1, bool keepStart1) = ChooseKeptEndpoint(line1, intersection, click1);
        (Point2D kept2, bool keepStart2) = ChooseKeptEndpoint(line2, intersection, click2);

        Vector2D v1 = kept1 - intersection;
        Vector2D v2 = kept2 - intersection;
        if (v1.Length <= 1e-6 || v2.Length <= 1e-6)
        {
            return false;
        }

        Vector2D dir1 = v1.Normalized();
        Vector2D dir2 = v2.Normalized();
        if (Math.Abs(dir1.Cross(dir2)) <= 1e-7)
        {
            return false;
        }

        frame = new CornerFrame(intersection, kept1, kept2, keepStart1, keepStart2, dir1, dir2);
        return true;
    }

    private static (Point2D KeptPoint, bool KeepStart) ChooseKeptEndpoint(
        LineEntity line,
        Point2D intersection,
        Point2D click)
    {
        Vector2D vS = line.Start - intersection;
        Vector2D vE = line.End - intersection;

        if (vS.Dot(vE) < -1e-9)
        {
            Vector2D vC = click - intersection;
            double scoreS = vS.LengthSquared > 1e-18 ? vS.Normalized().Dot(vC) : double.NegativeInfinity;
            double scoreE = vE.LengthSquared > 1e-18 ? vE.Normalized().Dot(vC) : double.NegativeInfinity;
            return scoreS >= scoreE ? (line.Start, true) : (line.End, false);
        }

        return vS.LengthSquared >= vE.LengthSquared ? (line.Start, true) : (line.End, false);
    }

    private static bool TryBuildSharpCorner(
        LineEntity line1,
        LineEntity line2,
        CornerFrame frame,
        string description,
        out FilletChamferResult? result)
    {
        LineEntity updated1 = BuildTrimmedLine(line1, frame.KeepStart1, frame.Intersection);
        LineEntity updated2 = BuildTrimmedLine(line2, frame.KeepStart2, frame.Intersection);
        if (updated1.Length <= 1e-6 || updated2.Length <= 1e-6)
        {
            result = null;
            return false;
        }

        var updateCmd = new UpdateEntitiesCommand(
            [
                new EntityStateChange(line1, line1.Clone(), updated1),
                new EntityStateChange(line2, line2.Clone(), updated2)
            ],
            description);

        result = new FilletChamferResult(updateCmd, [updated1, updated2]);
        return true;
    }

    private static LineEntity BuildTrimmedLine(LineEntity source, bool keepStart, Point2D newOtherEndpoint)
    {
        var copy = (LineEntity)source.Clone();
        if (keepStart)
        {
            copy.End = newOtherEndpoint;
        }
        else
        {
            copy.Start = newOtherEndpoint;
        }

        return copy;
    }

    private static double NormalizeSignedAngle(double radians)
    {
        double a = radians % GeometryMath.TwoPi;
        if (a <= -Math.PI)
        {
            a += GeometryMath.TwoPi;
        }
        else if (a > Math.PI)
        {
            a -= GeometryMath.TwoPi;
        }

        return a;
    }
}
