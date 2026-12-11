using SpearCAD.Core.Geometry;
using Xunit;

namespace SpearCAD.Tests;

public class Matrix2DTests
{
    [Fact]
    public void WorldToScreen_And_ScreenToWorld_InvertYAxisAndRoundTrip()
    {
        var originOnScreen = new Point2D(100.0, 500.0);
        const double zoom = 50.0; // 50 DIPs per meter

        Matrix2D w2s = Matrix2D.CreateWorldToScreen(originOnScreen, zoom);
        Matrix2D s2w = Matrix2D.CreateScreenToWorld(originOnScreen, zoom);

        // World (0, 0) maps to (100, 500)
        Assert.True(w2s.Transform(Point2D.Zero).ApproximatelyEquals(originOnScreen));

        // World +X (2, 0) moves right on screen (+100 DIP); World +Y (0, 3) moves UP on screen (-150 DIP)
        Point2D worldPt = new(2.0, 3.0);
        Point2D screenPt = w2s.Transform(worldPt);
        Assert.True(screenPt.ApproximatelyEquals(new Point2D(200.0, 350.0)));

        // Round-trip back to world
        Assert.True(s2w.Transform(screenPt).ApproximatelyEquals(worldPt));
        Assert.True((w2s * s2w).Transform(screenPt).ApproximatelyEquals(screenPt));
    }

    [Fact]
    public void Invert_SingularMatrix_ReturnsFalse()
    {
        var singular = new Matrix2D(1, 2, 2, 4, 5, 6);
        Assert.False(singular.IsInvertible);
        Assert.False(singular.TryInvert(out _));
        Assert.Throws<InvalidOperationException>(() => singular.Invert());
    }

    [Fact]
    public void Composition_TranslationThenRotation_TransformsExpectedPoint()
    {
        Matrix2D translate = Matrix2D.CreateTranslation(2.0, 0.0);
        Matrix2D rotate90 = Matrix2D.CreateRotation(Math.PI * 0.5);
        Matrix2D combined = rotate90 * translate;

        // (0,0) -> translate to (2,0) -> rotate 90° CCW to (0,2)
        Point2D result = combined.Transform(Point2D.Zero);
        Assert.True(result.ApproximatelyEquals(new Point2D(0.0, 2.0)));
    }
}
