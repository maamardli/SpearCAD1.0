using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Samples;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public class SamplePlanGeneratorTests
{
    [Fact]
    public void CreateSmallApartmentF2_GeneratesAccurateMultiLayerPlan()
    {
        CadDocument doc = SamplePlanGenerator.CreateSmallApartmentF2();

        Assert.Equal("Walls", doc.ActiveLayerName);
        Assert.Equal(5, doc.Layers.Count);

        List<CadEntity> wallEntities = doc.Entities.Where(e => e.LayerName == "Walls").ToList();
        List<CadEntity> doorWindowEntities = doc.Entities.Where(e => e.LayerName == "Doors_Windows").ToList();
        List<DimensionEntity> dims = doc.Entities.OfType<DimensionEntity>().ToList();
        List<TextEntity> texts = doc.Entities.OfType<TextEntity>().ToList();

        Assert.NotEmpty(wallEntities);
        Assert.NotEmpty(doorWindowEntities);

        // Exterior wall extents are strictly 6.00 m × 8.00 m
        BoundingBox2D wallBox = BoundingBox2D.Empty;
        foreach (CadEntity wall in wallEntities)
        {
            wallBox = wallBox.Union(wall.GetBoundingBox());
        }

        Assert.Equal(0.0, wallBox.MinX, 6);
        Assert.Equal(0.0, wallBox.MinY, 6);
        Assert.Equal(6.0, wallBox.MaxX, 6);
        Assert.Equal(8.0, wallBox.MaxY, 6);

        // Five 0.90 m architectural door swing arcs
        List<ArcEntity> doorArcs = doorWindowEntities.OfType<ArcEntity>().ToList();
        Assert.Equal(5, doorArcs.Count);
        Assert.All(doorArcs, arc =>
        {
            Assert.Equal(0.90, arc.Radius, 6);
            Assert.Equal(Math.PI * 0.5, arc.SweepAngle, 6);
        });

        // Dimensions include overall 6.00 and 8.00 (clean architectural formatting without unit suffix)
        Assert.Contains(dims, d => d.FormattedText == "6.00");
        Assert.Contains(dims, d => d.FormattedText == "8.00");

        // Trilingual room labels include Arabic, French, and English
        Assert.Contains(texts, t => t.Content.Contains("قاعة الاستقبال"));
        Assert.Contains(texts, t => t.Content.Contains("غرفة النوم"));
        Assert.Contains(texts, t => t.Content.Contains("المطبخ"));
        Assert.Contains(texts, t => t.Content.Contains("Salon"));
        Assert.Contains(texts, t => t.Content.Contains("Kitchen"));

        // Lossless JSON round-trip
        string json = SpearCadSerializer.Serialize(doc);
        CadDocument roundTripped = SpearCadSerializer.Deserialize(json);
        Assert.Equal(doc.Entities.Count, roundTripped.Entities.Count);
    }
}
