using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Selection;
using SpearCAD.Core.Serialization;
using Xunit;

namespace SpearCAD.Tests;

public class TransformAndAnnotationTests
{
    [Fact]
    public void GeometryTransformEngine_RotateAndMirror_HandleRectanglesAndArcsCorrectly()
    {
        var rect = new RectangleEntity(new Point2D(0, 0), 4.0, 2.0) { LayerName = "Walls" };

        // 90° rotation preserves RectangleEntity
        CadEntity rot90 = GeometryTransformEngine.Rotate(rect, Point2D.Zero, Math.PI * 0.5);
        var rect90 = Assert.IsType<RectangleEntity>(rot90);
        Assert.True(rect90.Corner.ApproximatelyEquals(new Point2D(-2, 0)));
        Assert.Equal(2.0, rect90.Width, 6);
        Assert.Equal(4.0, rect90.Height, 6);

        // 45° rotation promotes RectangleEntity to a closed 4-vertex PolylineEntity
        CadEntity rot45 = GeometryTransformEngine.Rotate(rect, Point2D.Zero, Math.PI * 0.25);
        var poly45 = Assert.IsType<PolylineEntity>(rot45);
        Assert.True(poly45.IsClosed);
        Assert.Equal(4, poly45.Vertices.Count);

        // Mirroring an Arc across the Y-axis reflects StartAngle and negates SweepAngle
        var arc = new ArcEntity(new Point2D(2, 0), 1.0, 0.0, Math.PI * 0.5);
        var mirroredArc = Assert.IsType<ArcEntity>(
            GeometryTransformEngine.Mirror(arc, new Point2D(0, 0), new Point2D(0, 5)));
        Assert.True(mirroredArc.Center.ApproximatelyEquals(new Point2D(-2, 0)));
        Assert.Equal(Math.PI, mirroredArc.StartAngle, 6);
        Assert.Equal(-Math.PI * 0.5, mirroredArc.SweepAngle, 6);
    }

    [Fact]
    public void DimensionEntity_AlignedHorizontalVerticalAndGrips_ComputeAccurateMeasurements()
    {
        var aligned = new DimensionEntity(
            new Point2D(0, 0),
            new Point2D(3, 4),
            new Point2D(0, 2),
            DimensionMode.Aligned);

        DimensionLayout layout = aligned.ComputeLayout();
        Assert.Equal(5.0, layout.MeasuredDistance, 6);
        Assert.Equal("5.00", layout.FormattedText);
        Assert.Equal(3, aligned.GetGripPoints().Count);

        // Horizontal vs Vertical modes on the same diagonal endpoints
        var horiz = new DimensionEntity(new Point2D(0, 0), new Point2D(3, 4), new Point2D(1, 5), DimensionMode.Horizontal);
        Assert.Equal(3.0, horiz.MeasuredDistance, 6);
        Assert.Equal("3.00", horiz.FormattedText);

        var vert = new DimensionEntity(new Point2D(0, 0), new Point2D(3, 4), new Point2D(5, 2), DimensionMode.Vertical);
        Assert.Equal(4.0, vert.MeasuredDistance, 6);
        Assert.Equal("4.00", vert.FormattedText);

        // Dragging grip 1 dynamically recalculates measured distance
        horiz.MoveGripPoint(1, new Point2D(6.5, 4));
        Assert.Equal(6.5, horiz.MeasuredDistance, 6);
        Assert.Equal("6.50", horiz.FormattedText);

        // Opt-in unit suffix
        horiz.ShowUnitSuffix = true;
        Assert.Equal("6.50 m", horiz.FormattedText);
    }

    [Fact]
    public void TextEntity_MultilingualArabicFrenchEnglish_HitTestSelectionAndJsonRoundTrip()
    {
        CadDocument doc = CadDocument.CreateDefault();
        doc.AddEntity(new DimensionEntity(new Point2D(0, 0), new Point2D(4.2, 0), new Point2D(2.1, -0.6))
        {
            LayerName = "Dimensions"
        });

        var arabicLabel = new TextEntity(new Point2D(1.0, 2.0), "غرفة النوم", 0.35, 0.0)
        {
            LayerName = "Text",
            MeasuredWidthWorld = 1.80
        };
        var frenchLabel = new TextEntity(new Point2D(5.0, 2.0), "Salon", 0.30, Math.PI * 0.5)
        {
            LayerName = "Text",
            MeasuredWidthWorld = 1.00
        };

        doc.AddEntity(arabicLabel);
        doc.AddEntity(frenchLabel);

        Assert.True(arabicLabel.HitTest(new Point2D(1.9, 2.1), 0.05));
        Assert.False(arabicLabel.HitTest(new Point2D(4.0, 2.1), 0.05));

        // Crossing selection selects rotated French label
        IReadOnlyList<CadEntity> hits = SelectionEngine.SelectByBox(
            doc,
            new BoundingBox2D(4.7, 2.2, 5.2, 2.8),
            SelectionMode.Crossing);
        Assert.Contains(frenchLabel, hits);

        // Round-trip serialization preserves DimensionEntity and Arabic TextEntity
        string json = SpearCadSerializer.Serialize(doc);
        CadDocument loaded = SpearCadSerializer.Deserialize(json);

        Assert.Equal(3, loaded.Entities.Count);
        var loadedDim = Assert.IsType<DimensionEntity>(loaded.Entities[0]);
        var loadedArabic = Assert.IsType<TextEntity>(loaded.Entities[1]);
        var loadedFrench = Assert.IsType<TextEntity>(loaded.Entities[2]);

        Assert.Equal("4.20", loadedDim.FormattedText);
        Assert.Equal("غرفة النوم", loadedArabic.Content);
        Assert.Equal(1.80, loadedArabic.MeasuredWidthWorld!.Value, 6);
        Assert.Equal("Salon", loadedFrench.Content);
        Assert.Equal(Math.PI * 0.5, loadedFrench.RotationRadians, 6);
    }

    [Fact]
    public void GeometryTransformEngine_RotateDimensionEntity_UpdatesModeAndPreservesMeasuredDistance()
    {
        var horizontal = new DimensionEntity(
            new Point2D(0, 0),
            new Point2D(4, 0),
            new Point2D(2, -0.5),
            DimensionMode.Horizontal)
        {
            LayerName = "Dimensions"
        };

        var rot90 = Assert.IsType<DimensionEntity>(
            GeometryTransformEngine.Rotate(horizontal, Point2D.Zero, Math.PI * 0.5));
        Assert.Equal(DimensionMode.Vertical, rot90.Mode);
        Assert.Equal(4.0, rot90.MeasuredDistance, 6);
        Assert.Equal("4.00", rot90.FormattedText);

        var rot180 = Assert.IsType<DimensionEntity>(
            GeometryTransformEngine.Rotate(horizontal, Point2D.Zero, Math.PI));
        Assert.Equal(DimensionMode.Horizontal, rot180.Mode);
        Assert.Equal(4.0, rot180.MeasuredDistance, 6);

        var rot270 = Assert.IsType<DimensionEntity>(
            GeometryTransformEngine.Rotate(horizontal, Point2D.Zero, Math.PI * 1.5));
        Assert.Equal(DimensionMode.Vertical, rot270.Mode);
        Assert.Equal(4.0, rot270.MeasuredDistance, 6);

        var rot45 = Assert.IsType<DimensionEntity>(
            GeometryTransformEngine.Rotate(horizontal, Point2D.Zero, Math.PI * 0.25));
        Assert.Equal(DimensionMode.Aligned, rot45.Mode);
        Assert.Equal(4.0, rot45.MeasuredDistance, 6);
        Assert.Equal("4.00", rot45.FormattedText);

        var vertical = new DimensionEntity(
            new Point2D(0, 0),
            new Point2D(0, 3),
            new Point2D(0.5, 1.5),
            DimensionMode.Vertical);
        var vertRot90 = Assert.IsType<DimensionEntity>(
            GeometryTransformEngine.Rotate(vertical, Point2D.Zero, Math.PI * 0.5));
        Assert.Equal(DimensionMode.Horizontal, vertRot90.Mode);
        Assert.Equal(3.0, vertRot90.MeasuredDistance, 6);
    }
}
