using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Document;

/// <summary>
/// Root in-memory CAD drawing holding layers, active drafting layer, and 2D entities.
/// </summary>
public sealed class CadDocument
{
    public int FormatVersion { get; set; } = 1;
    public string Units { get; set; } = "m";
    public string ActiveLayerName { get; set; } = CadLayer.DefaultLayerName;
    public List<CadLayer> Layers { get; set; } = [];
    public List<CadEntity> Entities { get; set; } = [];

    /// <summary>
    /// Creates a new document pre-populated with SpearCAD's architectural layers.
    /// </summary>
    public static CadDocument CreateDefault() => new()
    {
        FormatVersion = 1,
        Units = "m",
        ActiveLayerName = CadLayer.DefaultLayerName,
        Layers = CadLayer.CreateDefaultArchitecturalLayers(),
        Entities = []
    };

    public CadLayer? GetLayer(string? layerName)
    {
        if (string.IsNullOrWhiteSpace(layerName))
        {
            return null;
        }

        return Layers.FirstOrDefault(l => string.Equals(l.Name, layerName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Resolves the layer assigned to <paramref name="entity"/>, falling back to Layer "0".
    /// </summary>
    public CadLayer GetEffectiveLayer(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return GetLayer(entity.LayerName)
               ?? GetLayer(CadLayer.DefaultLayerName)
               ?? new CadLayer();
    }

    /// <summary>
    /// Resolves the display color for <paramref name="entity"/> (ColorOverride or ByLayer).
    /// </summary>
    public CadColor GetEffectiveColor(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity.ColorOverride ?? GetEffectiveLayer(entity).Color;
    }

    public void AddLayer(CadLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (string.IsNullOrWhiteSpace(layer.Name))
        {
            throw new ArgumentException("Layer name cannot be empty.", nameof(layer));
        }

        layer.Name = layer.Name.Trim();

        if (GetLayer(layer.Name) is not null)
        {
            throw new InvalidOperationException($"A layer named '{layer.Name}' already exists.");
        }

        Layers.Add(layer);
    }

    public void AddEntity(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.IsNullOrWhiteSpace(entity.LayerName))
        {
            entity.LayerName = ActiveLayerName;
        }

        Entities.Add(entity);
    }

    /// <summary>
    /// Inserts <paramref name="entity"/> at <paramref name="index"/> (clamped to valid bounds) to preserve z-order on Undo.
    /// </summary>
    public void InsertEntityAt(int index, CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.IsNullOrWhiteSpace(entity.LayerName))
        {
            entity.LayerName = ActiveLayerName;
        }

        int clampedIndex = Math.Clamp(index, 0, Entities.Count);
        Entities.Insert(clampedIndex, entity);
    }

    /// <summary>
    /// Removes a non-default layer by name, resetting <see cref="ActiveLayerName"/> to Layer "0" if needed.
    /// </summary>
    public bool RemoveLayer(string layerName)
    {
        if (string.IsNullOrWhiteSpace(layerName) ||
            string.Equals(layerName, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int index = Layers.FindIndex(l => string.Equals(l.Name, layerName, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        Layers.RemoveAt(index);
        if (string.Equals(ActiveLayerName, layerName, StringComparison.OrdinalIgnoreCase))
        {
            ActiveLayerName = CadLayer.DefaultLayerName;
        }

        return true;
    }

    public bool RemoveEntity(Guid entityId)
    {
        int index = Entities.FindIndex(e => e.Id == entityId);
        if (index < 0)
        {
            return false;
        }

        Entities.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Computes the combined bounding box of all visible entities in the document.
    /// </summary>
    public BoundingBox2D GetExtents()
    {
        BoundingBox2D extents = BoundingBox2D.Empty;
        foreach (CadEntity entity in Entities)
        {
            if (!GetEffectiveLayer(entity).IsVisible)
            {
                continue;
            }

            extents = extents.Union(entity.GetBoundingBox());
        }

        return extents;
    }

    /// <summary>
    /// Finds the topmost selectable entity at <paramref name="worldPoint"/> within <paramref name="worldTolerance"/>,
    /// skipping entities on invisible or locked layers.
    /// </summary>
    public CadEntity? HitTestTopmost(Point2D worldPoint, double worldTolerance)
    {
        for (int i = Entities.Count - 1; i >= 0; i--)
        {
            CadEntity entity = Entities[i];
            CadLayer layer = GetEffectiveLayer(entity);
            if (!layer.IsVisible || layer.IsLocked)
            {
                continue;
            }

            if (entity.HitTest(worldPoint, worldTolerance))
            {
                return entity;
            }
        }

        return null;
    }

    /// <summary>
    /// Ensures Layer "0" and a valid <see cref="ActiveLayerName"/> are always present (e.g., after deserialization).
    /// </summary>
    public void EnsureDefaultLayerConsistency()
    {
        Layers ??= [];
        Entities ??= [];

        Layers.RemoveAll(l => l is null);
        Entities.RemoveAll(e => e is null);

        var seenLayerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uniqueLayers = new List<CadLayer>(Layers.Count);
        foreach (CadLayer layer in Layers)
        {
            string trimmed = layer.Name?.Trim() ?? string.Empty;
            if (trimmed.Length == 0 || !seenLayerNames.Add(trimmed))
            {
                continue;
            }

            layer.Name = trimmed;
            uniqueLayers.Add(layer);
        }

        Layers = uniqueLayers;

        if (GetLayer(CadLayer.DefaultLayerName) is null)
        {
            Layers.Insert(0, new CadLayer(
                CadLayer.DefaultLayerName,
                CadColor.White,
                0.25,
                LineType.Continuous,
                isAdaptiveColor: true));
        }

        if (string.IsNullOrWhiteSpace(ActiveLayerName) || GetLayer(ActiveLayerName) is null)
        {
            ActiveLayerName = CadLayer.DefaultLayerName;
        }
        else
        {
            ActiveLayerName = ActiveLayerName.Trim();
        }

        var seenEntityIds = new HashSet<Guid>();
        foreach (CadEntity entity in Entities)
        {
            if (entity.Id == Guid.Empty || !seenEntityIds.Add(entity.Id))
            {
                Guid freshId;
                do
                {
                    freshId = Guid.NewGuid();
                }
                while (!seenEntityIds.Add(freshId));
                entity.Id = freshId;
            }
        }
    }
}
