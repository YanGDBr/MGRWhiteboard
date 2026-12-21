using MGR.Core.Geometry;
using MGR.Recognition.Geometry;

namespace MGR.Recognition.Tests;

/// <summary>Exercita o mesmo corte de confiança usado pela caneta e altera o sentido dos traços.</summary>
public sealed class RoughShapeTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AShakyArrowCanBeDrawnWithSeparateWings(int count)
    {
        InkPoint[] shaft = Sketch((0, 0), (150, 0));
        InkPoint[][] paths = count switch
        {
            1 => [Sketch((0, 0), (150, 0), (115, -24), (150, 0), (116, 24))],
            2 => [shaft, Sketch((114, -22), (155, 2), (111, 26))],
            _ => [Sketch((119, 22), (146, 2)), shaft, Sketch((153, 3), (115, -23))],
        };

        var result = ShapeFitter.Fit(paths);
        Assert.NotNull(result);
        Assert.Equal(ShapeDetail.Arrow, result.Detail);
        Assert.True(result.Confidence >= 0.5);
        Assert.InRange(result.ControlPoints[1].X, 143, 157);
    }

    [Fact]
    public void FastTriangleCanCutACornerWhenItsSidesAreStraight()
    {
        (int X, int Y)[] points = [(3, 0), (18, -30), (30, -56), (47, -78), (61, -99), (79, -124),
            (90, -151), (60, -161), (15, -161), (-34, -158), (-79, -154), (-93, -135),
            (-69, -94), (-35, -57), (-5, -13)];
        var path = points.Select((p, i) => new InkPoint(p.X, p.Y, i)).ToArray();
        Assert.True(ShapeFitter.Fit([path]) is { Kind: GeometricShapeKind.Triangle, Confidence: >= 0.5 });
    }

    [Fact]
    public void EllipseCanBeDrawnAsTwoUnevenArcs()
    {
        static InkPoint[] Arc(double start, double span) => [.. Enumerable.Range(0, 72).Select(i =>
        {
            double angle = Math.Tau * (start + (span * i / 71));
            return new InkPoint((72 * Math.Cos(angle)) + (2 * Math.Sin(i * 0.39)),
                (38 * Math.Sin(angle)) + (2.4 * Math.Cos(i * 0.5)), i);
        })];

        var result = ShapeFitter.Fit([Arc(0, 0.49), Arc(0.97, -0.46)]);
        Assert.NotNull(result);
        Assert.Equal(ShapeDetail.Ellipse, result.Detail);
        Assert.True(result.Confidence >= 0.5);
    }

    [Fact]
    public void WobbleIsAllowedButReversalsAndDetachedHeadsAreNot()
    {
        InkPoint[] line = Sketch((0, 0), (150, 6));
        Assert.True(ShapeFitter.Fit([line]) is { Detail: ShapeDetail.Line, Confidence: >= 0.5 });
        Assert.Null(ShapeFitter.Fit([Sketch((0, 0), (120, 2), (25, 2), (150, 0))]));
        Assert.Null(ShapeFitter.Fit([line, Sketch((180, -24), (215, 0), (180, 24))]));
        Assert.Null(ShapeFitter.Fit([line, Sketch((109, -24), (150, 1)), Sketch((150, 0), (105, -35))]));
    }

    private static InkPoint[] Sketch(params (double X, double Y)[] corners) =>
        [.. corners.Zip(corners.Skip(1)).SelectMany(pair => Enumerable.Range(0, 21).Select(i =>
            new InkPoint(pair.First.X + ((pair.Second.X - pair.First.X) * i / 20) + Math.Sin(i * 0.6),
                pair.First.Y + ((pair.Second.Y - pair.First.Y) * i / 20) + (3 * Math.Sin(i * 0.4)), i)))];
}
