using MGR.Core.Geometry;
using MGR.Rendering.Ink;

using Point = (double X, double Y);

namespace MGR.Rendering.Tests.Ink;

public sealed class InkStrokeTests
{
    private const double Width = 8;
    private const double Stabilizer = 0.5;

    public static TheoryData<InkLook, InkCurve> LooksAndCurves
    {
        get
        {
            var data = new TheoryData<InkLook, InkCurve>();
            foreach (InkLook look in Enum.GetValues<InkLook>())
            {
                foreach (InkCurve curve in Enum.GetValues<InkCurve>())
                {
                    data.Add(look, curve);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(LooksAndCurves))]
    public void OnlyVariableInkRespondsToMeasuredPressure(InkLook look, InkCurve curve)
    {
        InkShape Draw(float pressure) => InkStroke.Build(
            [.. Straight(8).Select(p => p with { Pressure = pressure })], Width, true, look, Stabilizer, curve);
        static double Height(InkShape shape)
        {
            var values = shape.SmoothOutline.Select(p => p.Y)
                .Concat(shape.Quads.SelectMany(Vertices).Select(p => p.Y))
                .Concat(shape.Disks.SelectMany(d => new[] { d.Center.Y - d.Radius, d.Center.Y + d.Radius })).ToArray();
            return values.Max() - values.Min();
        }

        var light = Draw(0.1f);
        var heavy = Draw(0.9f);
        if (look is InkLook.Uniform or InkLook.Exact)
        {
            SameShape(light, heavy);
        }
        else
        {
            Assert.True(Height(heavy) > 1.5 * Height(light));
        }
    }

    [Theory]
    [MemberData(nameof(LooksAndCurves))]
    public void StrokesStayFiniteAndCoverThePointerPath(InkLook look, InkCurve curve)
    {
        InkPoint[] straight = Straight(8);
        InkPoint[] turning = straight.Select((point, i) => point with { Y = 10 + (12 * Math.Sin(i / 6.0)) }).ToArray();
        InkPoint[] repeated = turning.SelectMany(point => new[] { point with { TimestampMs = 1 }, point with { TimestampMs = 1 } }).ToArray();
        InkPoint[] retraced = [.. straight, .. straight.Reverse().Select(point => point with { TimestampMs = 500 - point.TimestampMs })];
        InkPoint click = straight[0];

        foreach (InkPoint[] input in new[] { straight, turning, repeated, retraced })
        {
            InkShape shape = InkStroke.Build(input, Width, true, look, Stabilizer, curve);
            AssertFinite(shape);
            Assert.All(input, point => Assert.InRange(DistanceToInk(shape, (point.X, point.Y)), 0, Width / 3));
        }

        InkShape dot = InkStroke.Build([click], Width, false, look, Stabilizer, curve);
        AssertFinite(dot);
        AssertRound(dot, click, look == InkLook.Brush ? Width * 1.3 / 2 : Width / 2);
        SameShape(dot, InkStroke.Build([click, click with { TimestampMs = 33 }, click], Width, true, look, Stabilizer, curve));

        InkShape overlap = InkStroke.Build(retraced, Width, true, look, Stabilizer, curve);
        Assert.Equal(0, DistanceToInk(overlap, (straight[15].X + 0.5, straight[15].Y)));
    }

    [Theory]
    [InlineData(InkLook.SignaturePad, InkCurve.CubicBezier)]
    [InlineData(InkLook.Atrament, InkCurve.Linear)]
    [InlineData(InkLook.GoogleInk, InkCurve.Linear)]
    [InlineData(InkLook.CatmullRom, InkCurve.CatmullRom)]
    public void NewInksThinWithSpeedAndKeepTheirShapeOnRelease(InkLook look, InkCurve automaticCurve)
    {
        InkPoint[] slow = Straight(20);
        InkPoint[] fast = Straight(1);
        foreach (InkCurve curve in Enum.GetValues<InkCurve>())
        {
            InkShape slowShape = InkStroke.Build(slow, Width, true, look, Stabilizer, curve);
            InkShape fastShape = InkStroke.Build(fast, Width, true, look, Stabilizer, curve);
            SameShape(slowShape, InkStroke.Build(slow, Width, false, look, Stabilizer, curve));
            InkDisk[] slowBody = slowShape.Disks.Where(disk => disk.Center.X is > 30 and < 55).ToArray();
            InkDisk[] fastBody = fastShape.Disks.Where(disk => disk.Center.X is > 30 and < 55).ToArray();
            Assert.True(slowBody.Average(disk => disk.Radius) > fastBody.Average(disk => disk.Radius) + 0.1);
        }

        InkShape automatic = InkStroke.Build(slow, Width, true, look, Stabilizer);
        SameShape(automatic, InkStroke.Build(slow, Width, true, look, Stabilizer, automaticCurve));
        Assert.NotEqual(automatic.Disks.ToArray(), InkStroke.Build(slow, Width, true, look, 0).Disks.ToArray());
    }

    [Theory]
    [InlineData(InkLook.SignaturePad)]
    [InlineData(InkLook.Atrament)]
    [InlineData(InkLook.GoogleInk)]
    [InlineData(InkLook.CatmullRom)]
    public void ThousandsOfSamplesHaveBoundedSubdivision(InkLook look)
    {
        InkPoint[] input = Enumerable.Range(0, 5_000)
            .Select(i => new InkPoint(i, 20 * Math.Sin(i / 17.0), i / 3)).ToArray();
        foreach (InkCurve curve in Enum.GetValues<InkCurve>())
        {
            InkShape shape = InkStroke.Build(input, Width, false, look, 0.9, curve);
            Assert.InRange(shape.Disks.Count, input.Length, input.Length * 16);
            Assert.InRange(shape.Quads.Count, 1, shape.Disks.Count - 1);
            AssertFinite(shape);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutomaticRetainsTheOriginalSmoothOutlinesAndChiselSweep(bool finished)
    {
        InkPoint[] input = Straight(8).Select((point, i) => point with { Y = 4 * Math.Sin(i / 3.0) }).ToArray();
        var smooth = new StrokeOutlineOptions { Size = Width, Thinning = 0.1, Streamline = Stabilizer, Last = finished };
        (InkLook Look, StrokeOutlineOptions Options)[] references =
        [
            (InkLook.Smooth, smooth),
            (InkLook.Uniform, smooth with { Thinning = 0, SimulatePressure = false }),
            (InkLook.Exact, smooth with { Thinning = 0, SimulatePressure = false, Streamline = 0, Smoothing = 0 }),
            (InkLook.Brush, smooth with { Size = Width * 1.3, Thinning = 0.65, Smoothing = 0.6, TaperStart = Width * 2.5, TaperEnd = Width * 3 }),
        ];
        foreach ((InkLook look, StrokeOutlineOptions options) in references)
        {
            InkShape expected = new(StrokeOutline.Outline(input, options), [], []);
            SameShape(expected, InkStroke.Build(input, Width, finished, look, Stabilizer));
            if (look == InkLook.Exact)
            {
                Assert.All(Enum.GetValues<InkCurve>(), curve => SameShape(expected, InkStroke.Build(input, Width, finished, look, Stabilizer, curve)));
            }
        }

        var calligraphy = new StrokeOutlineOptions { Size = Width, Streamline = Stabilizer, SimulatePressure = false };
        IReadOnlyList<StrokePoint> path = StrokeOutline.Points(input, calligraphy);
        double x = Width * 0.95 * Math.Cos(40 * Math.PI / 180);
        double y = -Width * 0.95 * Math.Sin(40 * Math.PI / 180);
        InkShape chisel = InkStroke.Build(input, Width, finished, InkLook.Calligraphy, Stabilizer);
        Assert.Equal(path.Count - 1, chisel.Quads.Count);
        for (int i = 1; i < path.Count; i++)
        {
            StrokePoint a = path[i - 1], b = path[i];
            Point[] quad = [(a.X + x, a.Y + y), (b.X + x, b.Y + y), (b.X - x, b.Y - y), (a.X - x, a.Y - y)];
            double edgeSum = 0;
            for (int j = 0; j < quad.Length; j++)
            {
                Point from = quad[j], to = quad[(j + 1) % quad.Length];
                edgeSum += (from.X * to.Y) - (to.X * from.Y);
            }

            if (edgeSum < 0)
            {
                Array.Reverse(quad);
            }

            Assert.Equal(quad, Vertices(chisel.Quads[i - 1]));
        }
    }

    private static InkPoint[] Straight(long interval) => Enumerable.Range(0, 41)
        .Select(i => new InkPoint(2 + (2 * i), 10, interval * i)).ToArray();

    private static void AssertFinite(InkShape shape)
    {
        Assert.True(shape.SmoothOutline.Count + shape.Quads.Count + shape.Disks.Count > 0);
        Assert.All(shape.SmoothOutline, AssertFinitePoint);
        Assert.All(shape.Quads, quad =>
        {
            Point[] vertices = Vertices(quad);
            Assert.All(vertices, AssertFinitePoint);
            Assert.True(InkStroke.SignedArea(vertices) >= -1e-9);
        });
        Assert.All(shape.Disks, disk =>
        {
            AssertFinitePoint(disk.Center);
            Assert.True(double.IsFinite(disk.Radius) && disk.Radius > 0);
        });
    }

    private static void AssertRound(InkShape shape, InkPoint click, double radius)
    {
        Assert.Empty(shape.Quads);
        if (shape.Disks.Count > 0)
        {
            Assert.Equal(new InkDisk((click.X, click.Y), radius), Assert.Single(shape.Disks));
            return;
        }

        Point center = (click.X, click.Y);
        Assert.All(shape.SmoothOutline, vertex => Assert.Equal(radius, Distance(center, vertex), 9));
    }

    private static void SameShape(InkShape expected, InkShape actual)
    {
        Assert.Equal(expected.SmoothOutline.ToArray(), actual.SmoothOutline.ToArray());
        Assert.Equal(expected.Quads.ToArray(), actual.Quads.ToArray());
        Assert.Equal(expected.Disks.ToArray(), actual.Disks.ToArray());
    }

    private static double DistanceToInk(InkShape shape, Point point)
    {
        double best = DistanceToPolygon(shape.SmoothOutline, point);
        foreach (InkQuad quad in shape.Quads)
        {
            best = Math.Min(best, DistanceToPolygon(Vertices(quad), point));
        }

        foreach (InkDisk disk in shape.Disks)
        {
            best = Math.Min(best, Math.Max(0, Distance(disk.Center, point) - disk.Radius));
        }

        return best;
    }

    private static double DistanceToPolygon(IReadOnlyList<Point> polygon, Point point)
    {
        int winding = 0;
        double best = double.PositiveInfinity;
        for (int i = 0; i < polygon.Count; i++)
        {
            Point a = polygon[i], b = polygon[(i + 1) % polygon.Count];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double px = point.X - a.X, py = point.Y - a.Y;
            double cross = (dx * py) - (dy * px);
            if (a.Y <= point.Y && b.Y > point.Y && cross > 0)
            {
                winding++;
            }
            else if (a.Y > point.Y && b.Y <= point.Y && cross < 0)
            {
                winding--;
            }

            double lengthSquared = (dx * dx) + (dy * dy);
            double t = lengthSquared == 0 ? 0 : Math.Clamp(((dx * px) + (dy * py)) / lengthSquared, 0, 1);
            best = Math.Min(best, double.Hypot(px - (t * dx), py - (t * dy)));
        }

        return winding == 0 ? best : 0;
    }

    private static Point[] Vertices(InkQuad quad) => [quad.A, quad.B, quad.C, quad.D];

    private static double Distance(Point a, Point b) => double.Hypot(a.X - b.X, a.Y - b.Y);

    private static void AssertFinitePoint(Point point) => Assert.True(double.IsFinite(point.X) && double.IsFinite(point.Y));
}
