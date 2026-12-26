using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Selection;

namespace SpearCAD.Core.Modify;

/// <summary>
/// Pure vertex-level Stretch engine using a crossing window: entities fully inside the window
/// translate cleanly, while partially crossed entities move only their vertices/anchors inside
/// the window (promoting non-orthogonal stretched rectangles to closed polylines).
/// </summary>
public static class StretchEngine
{
    public static IReadOnlyList<CadEntity> FindCrossingCandidates(CadDocument document, BoundingBox2D crossingWindow)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (crossingWindow.IsEmpty)
        {
            return [];
        }

        return SelectionEngine.SelectByBox(document, crossingWindow, SelectionMode.Crossing);
    }

    public static CadEntity? StretchEntity(CadEntity entity, BoundingBox2D crossingWindow, Vector2D delta)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (crossingWindow.IsEmpty || delta.LengthSquared <= 1e-18)
        {
            return null;
        }

        switch (entity)
        {
            case LineEntity line:
                {
                    bool sIn = crossingWindow.Contains(line.Start);
                    bool eIn = crossingWindow.Contains(line.End);
                    if (!sIn && !eIn)
                    {
                        return null;
                    }

                    var copy = (LineEntity)line.Clone();
                    if (sIn) copy.Start += delta;
                    if (eIn) copy.End += delta;
                    return copy.Length > 1e-6 ? copy : null;
                }

            case PolylineEntity poly:
                {
                    bool anyMoved = false;
                    var copy = (PolylineEntity)poly.Clone();
                    for (int i = 0; i < copy.Vertices.Count; i++)
                    {
                        if (crossingWindow.Contains(copy.Vertices[i]))
                        {
                            copy.Vertices[i] += delta;
                            anyMoved = true;
                        }
                    }

                    return anyMoved ? copy : null;
                }

            case RectangleEntity rect:
                {
                    Point2D[] corners =
                    [
                        rect.BottomLeft,
                    rect.BottomRight,
                    rect.TopRight,
                    rect.TopLeft
                    ];
                    bool[] inside =
                    [
                        crossingWindow.Contains(corners[0]),
                    crossingWindow.Contains(corners[1]),
                    crossingWindow.Contains(corners[2]),
                    crossingWindow.Contains(corners[3])
                    ];

                    int count = (inside[0] ? 1 : 0) + (inside[1] ? 1 : 0) + (inside[2] ? 1 : 0) + (inside[3] ? 1 : 0);
                    if (count == 0)
                    {
                        return null;
                    }

                    if (count == 4)
                    {
                        var translated = (RectangleEntity)rect.Clone();
                        translated.Corner += delta;
                        return translated;
                    }

                    Point2D[] moved = new Point2D[4];
                    for (int i = 0; i < 4; i++)
                    {
                        moved[i] = inside[i] ? corners[i] + delta : corners[i];
                    }

                    bool bottomEdge = inside[0] && inside[1] && !inside[2] && !inside[3];
                    bool topEdge = inside[2] && inside[3] && !inside[0] && !inside[1];
                    bool leftEdge = inside[0] && inside[3] && !inside[1] && !inside[2];
                    bool rightEdge = inside[1] && inside[2] && !inside[0] && !inside[3];

                    bool keepAxisAligned =
                        ((leftEdge || rightEdge) && Math.Abs(delta.Y) <= 1e-6) ||
                        ((bottomEdge || topEdge) && Math.Abs(delta.X) <= 1e-6);

                    if (keepAxisAligned)
                    {
                        BoundingBox2D box = BoundingBox2D.FromPoints(moved);
                        if (box.Width > 1e-6 && box.Height > 1e-6)
                        {
                            var resized = new RectangleEntity(box.Min, box.Width, box.Height)
                            {
                                LayerName = rect.LayerName,
                                ColorOverride = rect.ColorOverride,
                                GroupId = rect.GroupId
                            };
                            return resized;
                        }

                        return null;
                    }

                    var promoted = new PolylineEntity(moved, isClosed: true)
                    {
                        LayerName = rect.LayerName,
                        ColorOverride = rect.ColorOverride,
                        GroupId = rect.GroupId
                    };
                    return promoted;
                }

            case CircleEntity circle:
                {
                    if (!crossingWindow.Contains(circle.Center))
                    {
                        return null;
                    }

                    var copy = (CircleEntity)circle.Clone();
                    copy.Center += delta;
                    return copy;
                }

            case ArcEntity arc:
                {
                    if (!crossingWindow.Contains(arc.Center))
                    {
                        return null;
                    }

                    var copy = (ArcEntity)arc.Clone();
                    copy.Center += delta;
                    return copy;
                }

            case TextEntity text:
                {
                    if (!crossingWindow.Contains(text.InsertionPoint))
                    {
                        return null;
                    }

                    var copy = (TextEntity)text.Clone();
                    copy.InsertionPoint += delta;
                    return copy;
                }

            case DimensionEntity dim:
                {
                    bool p1In = crossingWindow.Contains(dim.Point1);
                    bool p2In = crossingWindow.Contains(dim.Point2);
                    bool dlIn = crossingWindow.Contains(dim.DimensionLinePoint);
                    if (!p1In && !p2In && !dlIn)
                    {
                        return null;
                    }

                    var copy = (DimensionEntity)dim.Clone();
                    if (p1In) copy.Point1 += delta;
                    if (p2In) copy.Point2 += delta;
                    if (dlIn) copy.DimensionLinePoint += delta;
                    return copy;
                }

            case HatchEntity hatch:
                {
                    if (hatch.IsCircular)
                    {
                        if (!crossingWindow.Contains(hatch.CircleCenter!.Value))
                        {
                            return null;
                        }

                        var copy = (HatchEntity)hatch.Clone();
                        copy.CircleCenter = copy.CircleCenter!.Value + delta;
                        return copy;
                    }

                    bool anyMoved = false;
                    var polyCopy = (HatchEntity)hatch.Clone();
                    for (int i = 0; i < polyCopy.BoundaryVertices.Count; i++)
                    {
                        if (crossingWindow.Contains(polyCopy.BoundaryVertices[i]))
                        {
                            polyCopy.BoundaryVertices[i] += delta;
                            anyMoved = true;
                        }
                    }

                    return anyMoved ? polyCopy : null;
                }

            default:
                return null;
        }
    }

    public static IReadOnlyList<CadEntity> BuildPreviewEntities(
        CadDocument document,
        IReadOnlyList<CadEntity> candidates,
        BoundingBox2D crossingWindow,
        Vector2D delta)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(candidates);

        var previews = new List<CadEntity>();
        var seen = new HashSet<Guid>();

        foreach (CadEntity entity in candidates)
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

            if (StretchEntity(entity, crossingWindow, delta) is CadEntity stretched)
            {
                previews.Add(stretched);
            }
        }

        return previews;
    }

    public static ICommandAction? CreateStretchCommand(
        CadDocument document,
        IReadOnlyList<CadEntity> candidates,
        BoundingBox2D crossingWindow,
        Vector2D delta,
        string description = "Stretch")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(candidates);

        if (crossingWindow.IsEmpty || delta.LengthSquared <= 1e-18)
        {
            return null;
        }

        var updates = new List<EntityStateChange>();
        var toRemove = new List<CadEntity>();
        var toAdd = new List<CadEntity>();
        var seen = new HashSet<Guid>();

        foreach (CadEntity orig in candidates)
        {
            if (!seen.Add(orig.Id))
            {
                continue;
            }

            CadLayer layer = document.GetEffectiveLayer(orig);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            CadEntity? stretched = StretchEntity(orig, crossingWindow, delta);
            if (stretched is null)
            {
                continue;
            }

            if (orig.GetType() == stretched.GetType())
            {
                updates.Add(new EntityStateChange(orig, orig.Clone(), stretched));
            }
            else
            {
                toRemove.Add(orig);
                toAdd.Add(stretched);
            }
        }

        if (updates.Count == 0 && toRemove.Count == 0)
        {
            return null;
        }

        if (toRemove.Count == 0)
        {
            return new UpdateEntitiesCommand(updates, description);
        }

        if (updates.Count == 0)
        {
            return new ReplaceEntitiesCommand(document, toRemove, toAdd, description);
        }

        return new CompositeCommandAction(
            [
                new UpdateEntitiesCommand(updates, description),
                new ReplaceEntitiesCommand(document, toRemove, toAdd, description)
            ],
            description);
    }
}
