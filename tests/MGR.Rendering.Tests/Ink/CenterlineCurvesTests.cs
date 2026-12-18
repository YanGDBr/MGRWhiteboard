using MGR.Core.Geometry;
using MGR.Rendering.Ink;

namespace MGR.Rendering.Tests.Ink;

public sealed class CenterlineCurvesTests
{
    private static readonly CenterlineSample[] Knots =
    [
        new(0, 0, 0, 1),
        new(4, 12, 10, 4),
        new(6, 0, 14, 1),
        new(26, 2, 30, 3),
    ];

    [Fact]
    public void LinearKeepsOnlyTheKnots()
    {
        Assert.Equal(Knots, CenterlineCurves.Sample(Knots, InkCurve.Linear, 5));
    }

    [Theory]
    [InlineData(InkCurve.CubicBezier)]
    [InlineData(InkCurve.CatmullRom)]
    public void InterpolatingCurvesPassThroughKnotsWithTheirTimeAndWidth(InkCurve curve)
    {
        IReadOnlyList<CenterlineSample> path = CenterlineCurves.Sample(Knots, curve, 5);
        Assert.True(path.Count > Knots.Length);
        Assert.Equal(Knots, path.Where(sample => Knots.Any(knot => knot.TimeMs == sample.TimeMs)));
        Assert.All(path, sample => Assert.InRange(sample.Radius, 1, 4));
    }

    [Fact]
    public void UniformBSplineApproximatesInteriorKnotsAndKeepsTheEndpoints()
    {
        IReadOnlyList<CenterlineSample> path = CenterlineCurves.Sample(Knots, InkCurve.BSpline, 5);
        Assert.Equal(Knots[0], path[0]);
        Assert.Equal(Knots[^1], path[^1]);
        Assert.DoesNotContain(path, point => point.DistanceTo(Knots[1]) < 0.01);

        // No primeiro nó interno, os pesos da B-spline cúbica são 1/6, 4/6 e 1/6.
        CenterlineSample knot = Assert.Single(path, sample => Math.Abs(sample.X - (22.0 / 6)) < 1e-9);
        Assert.Equal(8, knot.Y, 9);
        Assert.Equal(9, knot.TimeMs, 9);
        Assert.Equal(3, knot.Radius, 9);
    }

    [Fact]
    public void CalligraphySweepsTheNibAfterInterpolatingTheCenterline()
    {
        InkPoint[] input = Knots.Select(knot => new InkPoint(knot.X, knot.Y, (long)knot.TimeMs)).ToArray();
        InkShape linear = InkStroke.Build(input, 3, true, InkLook.Calligraphy, 0, InkCurve.Linear);
        InkShape curved = InkStroke.Build(input, 3, true, InkLook.Calligraphy, 0, InkCurve.CatmullRom);

        Assert.Equal(input.Length - 1, linear.Quads.Count);
        Assert.True(curved.Quads.Count > linear.Quads.Count);
        Assert.Empty(curved.Disks);
        Assert.Empty(curved.SmoothOutline);
    }
}
