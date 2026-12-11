using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using Xunit;

namespace SpearCAD.Tests;

public class OffsetEngineTests
{
    [Fact]
    public void OffsetLine_CreatesParallelCopyOnChosenSide()
    {
        var wall = new LineEntity(new Point2D(0, 0), new Point2D(6, 0))
        {
            LayerName = "Walls",
            ColorOverride = CadColor.Amber
        };

        Assert.True(OffsetEngine.TryOffset(wall, 0.20, new Point2D(3, 1.5), out CadEntity? topResult));
        var topLine = Assert.IsType<LineEntity>(topResult);
        Assert.True(topLine.Start.ApproximatelyEquals(new Point2D(0, 0.20)));
        Assert.True(topLine.End.ApproximatelyEquals(new Point2D(6, 0.20)));
        Assert.Equal("Walls", topLine.LayerName);
        Assert.Equal(CadColor.Amber, topLine.ColorOverride);

        Assert.True(OffsetEngine.TryOffset(wall, 0.10, new Point2D(3, -1.0), out CadEntity? bottomResult));
        var bottomLine = Assert.IsType<LineEntity>(bottomResult);
        Assert.True(bottomLine.Start.ApproximatelyEquals(new Point2D(0, -0.10)));
        Assert.True(bottomLine.End.ApproximatelyEquals(new Point2D(6, -0.10)));
    }

    [Fact]
    public void OffsetRectangle_SupportsOutwardInward_AndRejectsCollapsedInwardOffset()
    {
        var room = new RectangleEntity(new Point2D(1, 1), 4.0, 3.0) { LayerName = "Walls" };

        // Outward by 0.20 m
        Assert.True(OffsetEngine.TryOffset(room, 0.20, new Point2D(3, 5.0), out CadEntity? outward));
        var outRect = Assert.IsType<RectangleEntity>(outward);
        Assert.True(outRect.Corner.ApproximatelyEquals(new Point2D(0.80, 0.80)));
        Assert.Equal(4.40, outRect.Width, 6);
        Assert.Equal(3.40, outRect.Height, 6);

        // Inward by 0.10 m
        Assert.True(OffsetEngine.TryOffset(room, 0.10, new Point2D(3, 2.5), out CadEntity? inward));
        var inRect = Assert.IsType<RectangleEntity>(inward);
        Assert.True(inRect.Corner.ApproximatelyEquals(new Point2D(1.10, 1.10)));
        Assert.Equal(3.80, inRect.Width, 6);
        Assert.Equal(2.80, inRect.Height, 6);

        // Inward offset >= half height (1.5 m) must fail instead of producing zero/negative geometry
        Assert.False(OffsetEngine.TryOffset(room, 1.50, new Point2D(3, 2.5), out _));
    }

    [Fact]
    public void OffsetPolyline_OpenAndClosed_ComputesCleanMiterCorners()
    {
        var lWall = new PolylineEntity(
            [new Point2D(0, 0), new Point2D(4, 0), new Point2D(4, 3)],
            isClosed: false)
        {
            LayerName = "Walls"
        };

        // Offset to interior/upper-left side by 0.20 m: corner (4, 0) miters to (3.80, 0.20)
        Assert.True(OffsetEngine.TryOffset(lWall, 0.20, new Point2D(2, 1.0), out CadEntity? openOffset));
        var openPoly = Assert.IsType<PolylineEntity>(openOffset);
        Assert.False(openPoly.IsClosed);
        Assert.Equal(3, openPoly.Vertices.Count);
        Assert.True(openPoly.Vertices[0].ApproximatelyEquals(new Point2D(0, 0.20)));
        Assert.True(openPoly.Vertices[1].ApproximatelyEquals(new Point2D(3.80, 0.20)));
        Assert.True(openPoly.Vertices[2].ApproximatelyEquals(new Point2D(3.80, 3.0)));

        var closedLoop = new PolylineEntity(
            [new Point2D(0, 0), new Point2D(5, 0), new Point2D(5, 4), new Point2D(0, 4)],
            isClosed: true);

        Assert.True(OffsetEngine.TryOffset(closedLoop, 0.20, new Point2D(2.5, 2.0), out CadEntity? closedInward));
        var inwardPoly = Assert.IsType<PolylineEntity>(closedInward);
        Assert.True(inwardPoly.IsClosed);
        Assert.Equal(4, inwardPoly.Vertices.Count);
        Assert.True(inwardPoly.Vertices[0].ApproximatelyEquals(new Point2D(0.20, 0.20)));
        Assert.True(inwardPoly.Vertices[2].ApproximatelyEquals(new Point2D(4.80, 3.80)));
    }
}
