using System.Text.Json.Serialization;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Entities;

/// <summary>
/// Abstract base class for all 2D geometric entities stored in a <see cref="Document.CadDocument"/>.
/// Supports polymorphic JSON serialization via the "$type" discriminator.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(LineEntity), "line")]
[JsonDerivedType(typeof(RectangleEntity), "rectangle")]
[JsonDerivedType(typeof(PolylineEntity), "polyline")]
[JsonDerivedType(typeof(CircleEntity), "circle")]
[JsonDerivedType(typeof(ArcEntity), "arc")]
[JsonDerivedType(typeof(DimensionEntity), "dimension")]
[JsonDerivedType(typeof(TextEntity), "text")]
[JsonDerivedType(typeof(HatchEntity), "hatch")]
public abstract class CadEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string LayerName { get; set; } = CadLayer.DefaultLayerName;

    /// <summary>
    /// Optional lightweight group identifier shared by entities grouped via Ctrl+G.
    /// </summary>
    public Guid? GroupId { get; set; }

    /// <summary>
    /// Optional per-entity color override. When null, the entity inherits its layer's color (ByLayer).
    /// </summary>
    public CadColor? ColorOverride { get; set; }

    /// <summary>Computes the tight axis-aligned world bounding box of this entity.</summary>
    public abstract BoundingBox2D GetBoundingBox();

    /// <summary>Returns true if <paramref name="worldPoint"/> lies within <paramref name="worldTolerance"/> of the entity.</summary>
    public abstract bool HitTest(Point2D worldPoint, double worldTolerance);

    /// <summary>Returns interactive grip points used for selection handles and direct manipulation.</summary>
    public abstract IReadOnlyList<Point2D> GetGripPoints();

    /// <summary>Updates the entity's geometry when grip <paramref name="gripIndex"/> is dragged to <paramref name="newPosition"/>.</summary>
    public abstract void MoveGripPoint(int gripIndex, Point2D newPosition);

    /// <summary>Creates a deep geometric copy with a fresh <see cref="Id"/>.</summary>
    public abstract CadEntity Clone();

    /// <summary>Copies geometry and metadata from <paramref name="source"/> in-place while preserving <see cref="Id"/>.</summary>
    public abstract void CopyStateFrom(CadEntity source);

    /// <summary>Copies shared base metadata (excluding <see cref="Id"/>, which stays fresh).</summary>
    protected void CopyMetadataTo(CadEntity target)
    {
        target.LayerName = LayerName;
        target.ColorOverride = ColorOverride;
        target.GroupId = GroupId;
    }

    /// <summary>Copies shared base metadata from <paramref name="source"/> into this instance (preserving <see cref="Id"/>).</summary>
    protected void CopyMetadataFrom(CadEntity source)
    {
        LayerName = source.LayerName;
        ColorOverride = source.ColorOverride;
        GroupId = source.GroupId;
    }
}
