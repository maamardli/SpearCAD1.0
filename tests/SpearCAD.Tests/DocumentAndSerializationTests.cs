using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public class DocumentAndSerializationTests
{
    [Fact]
    public void CreateDefault_PopulatesFiveArchitecturalLayers()
    {
        CadDocument doc = CadDocument.CreateDefault();

        Assert.Equal(CadLayer.DefaultLayerName, doc.ActiveLayerName);
        Assert.Equal(5, doc.Layers.Count);

        CadLayer? walls = doc.GetLayer("Walls");
        Assert.NotNull(walls);
        Assert.Equal(0.35, walls.LineWeight, 6);

        Assert.NotNull(doc.GetLayer("0"));
        Assert.NotNull(doc.GetLayer("Doors_Windows"));
        Assert.NotNull(doc.GetLayer("Dimensions"));
        Assert.NotNull(doc.GetLayer("Text"));

        Assert.Throws<InvalidOperationException>(() =>
            doc.AddLayer(new CadLayer("walls", CadColor.White)));
    }

    [Fact]
    public void HitTestTopmost_RespectsLayerVisibilityAndLockState()
    {
        CadDocument doc = CadDocument.CreateDefault();
        var wallLine = new LineEntity(new Point2D(0, 0), new Point2D(5, 0)) { LayerName = "Walls" };
        doc.AddEntity(wallLine);

        Assert.Same(wallLine, doc.HitTestTopmost(new Point2D(2.5, 0.02), 0.1));

        doc.GetLayer("Walls")!.IsLocked = true;
        Assert.Null(doc.HitTestTopmost(new Point2D(2.5, 0.02), 0.1));

        doc.GetLayer("Walls")!.IsLocked = false;
        doc.GetLayer("Walls")!.IsVisible = false;
        Assert.Null(doc.HitTestTopmost(new Point2D(2.5, 0.02), 0.1));
        Assert.True(doc.GetExtents().IsEmpty);
    }

    [Fact]
    public void SpearCadSerializer_RoundTripsAllEntitiesLayersAndColorOverrides()
    {
        CadDocument original = CadDocument.CreateDefault();
        original.ActiveLayerName = "Walls";

        original.AddEntity(new LineEntity(new Point2D(0, 0), new Point2D(6, 0))
        {
            LayerName = "Walls"
        });
        original.AddEntity(new RectangleEntity(new Point2D(0, 0), 6.0, 4.5)
        {
            LayerName = "Walls",
            ColorOverride = CadColor.FromRgb(255, 100, 50)
        });
        original.AddEntity(new PolylineEntity(
            [new Point2D(1, 1), new Point2D(3, 1), new Point2D(3, 3)],
            isClosed: true)
        {
            LayerName = "0"
        });
        original.AddEntity(new CircleEntity(new Point2D(4, 2), 0.45)
        {
            LayerName = "Doors_Windows"
        });
        original.AddEntity(new ArcEntity(new Point2D(1.5, 0), 0.90, 0.0, Math.PI * 0.5)
        {
            LayerName = "Doors_Windows"
        });

        string tempPath = Path.Combine(
            Path.GetTempPath(),
            $"spearcad-test-{Guid.NewGuid():N}{SpearCadSerializer.FileExtension}");

        try
        {
            SpearCadSerializer.SaveToFile(original, tempPath);
            CadDocument loaded = SpearCadSerializer.LoadFromFile(tempPath);

            Assert.Equal("Walls", loaded.ActiveLayerName);
            Assert.Equal(5, loaded.Layers.Count);
            Assert.Equal(5, loaded.Entities.Count);

            var line = Assert.IsType<LineEntity>(loaded.Entities[0]);
            var rect = Assert.IsType<RectangleEntity>(loaded.Entities[1]);
            var poly = Assert.IsType<PolylineEntity>(loaded.Entities[2]);
            var circle = Assert.IsType<CircleEntity>(loaded.Entities[3]);
            var arc = Assert.IsType<ArcEntity>(loaded.Entities[4]);

            Assert.Equal(original.Entities[0].Id, line.Id);
            Assert.Equal(new Point2D(6, 0), line.End);

            Assert.Equal(6.0, rect.Width, 9);
            Assert.Equal(4.5, rect.Height, 9);
            Assert.Equal(CadColor.FromRgb(255, 100, 50), rect.ColorOverride);

            Assert.True(poly.IsClosed);
            Assert.Equal(3, poly.Vertices.Count);

            Assert.Equal(0.45, circle.Radius, 9);
            Assert.Equal(Math.PI * 0.5, arc.SweepAngle, 9);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
