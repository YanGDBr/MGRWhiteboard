using System.Diagnostics;

using MGR.Core.Geometry;
using MGR.Rendering.Ink;

using Point = (double X, double Y);

namespace MGR.Rendering.Tests.Ink;

public sealed class StrokeOutlineTests(ITestOutputHelper output)
{
    [Fact]
    public void EmptyInputProducesNoPointsOrOutline()
    {
        Assert.Empty(StrokeOutline.Points([], new()));
        Assert.Empty(StrokeOutline.Outline([], new()));
    }

    [Fact]
    public void ClickProducesACircleCenteredOnTheInput()
    {
        InkPoint click = new(15, -8, 0);
        var options = new StrokeOutlineOptions { Size = 10, Thinning = 0.8 };

        StrokePoint point = Assert.Single(StrokeOutline.Points([click], options));
        Assert.Equal((click.X, click.Y), (point.X, point.Y));
        Assert.Equal(0, point.Distance);
        Assert.Equal((0d, 0d), point.Vector);

        IReadOnlyList<Point> outline = StrokeOutline.Outline([click], options);
        Assert.True(outline.Count >= 12);
        Assert.All(outline, vertex => Assert.Equal(5, double.Hypot(vertex.X - click.X, vertex.Y - click.Y), 9));
    }

    [Fact]
    public void RepeatedCoordinatesProduceTheSameFiniteResult()
    {
        InkPoint[] input = [new(0, 0, 0), new(4, 1, 2), new(2, 1, 4), new(10, 0, 6)];
        InkPoint[] repeated = input.SelectMany(point => new[] { point, point with { TimestampMs = point.TimestampMs + 1 } }).ToArray();
        var options = new StrokeOutlineOptions { Streamline = 0 };

        IReadOnlyList<StrokePoint> points = StrokeOutline.Points(repeated, options);
        Assert.Equal(StrokeOutline.Points(input, options).ToArray(), points.ToArray());
        Assert.All(points, point =>
        {
            Assert.True(double.IsFinite(point.Distance));
            Assert.True(double.IsFinite(point.RunningLength));
            Assert.True(double.IsFinite(point.Pressure));
            Assert.Equal(1, double.Hypot(point.Vector.X, point.Vector.Y), 9);
        });

        IReadOnlyList<Point> outline = StrokeOutline.Outline(repeated, options);
        Assert.Equal(StrokeOutline.Outline(input, options).ToArray(), outline.ToArray());
        Assert.All(outline, point => Assert.True(double.IsFinite(point.X) && double.IsFinite(point.Y)));

        Assert.Equal(
            StrokeOutline.Outline([input[0]], options).ToArray(),
            StrokeOutline.Outline([input[0], input[0], input[0]], options).ToArray());
    }

    [Fact]
    public void StraightLineWithoutThinningKeepsTheBaseWidth()
    {
        InkPoint[] input = Enumerable.Range(0, 70).Select(i => new InkPoint(2 * i, 30, i)).ToArray();
        var options = new StrokeOutlineOptions { Size = 8, Thinning = 0 };

        IReadOnlyList<Point> outline = StrokeOutline.Outline(input, options);
        Point[] body = outline.Where(point => point.X > 10 && point.X < 128).ToArray();
        Assert.Contains(body, point => point.Y < 30);
        Assert.Contains(body, point => point.Y > 30);
        Assert.All(body, point => Assert.Equal(4, Math.Abs(point.Y - 30), 9));
        Assert.Equal(outline.ToArray(), StrokeOutline.Outline(input, options).ToArray());
    }

    [Fact]
    public void SShapedStrokeDoesNotCrossItsBody()
    {
        InkPoint[] input = Enumerable.Range(0, 121)
            .Select(i => new InkPoint(i, 12 * Math.Sin(Math.Tau * i / 120), i)).ToArray();
        var options = new StrokeOutlineOptions { Size = 6 };
        IReadOnlyList<Point> outline = StrokeOutline.Outline(input, options);

        Assert.True(outline.Count > 50);
        // Verifica o corpo e deixa de fora a volta local da ponta original do perfect-freehand.
        for (int i = 0; i < outline.Count; i++)
        {
            Point a = outline[i];
            Point b = outline[(i + 1) % outline.Count];
            for (int j = i + 1; j < outline.Count; j++)
            {
                Point c = outline[j];
                Point d = outline[(j + 1) % outline.Count];
                double minX = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
                double maxX = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
                if (maxX > 6 && minX < 114)
                {
                    Assert.False(Cross(a, b, c) * Cross(a, b, d) < 0 && Cross(c, d, a) * Cross(c, d, b) < 0);
                }
            }
        }
    }

    [Fact]
    public void StreamlineReducesAlternatingMouseJitter()
    {
        InkPoint[] input = Enumerable.Range(0, 80)
            .Select(i => new InkPoint(2 * i, i % 2 == 0 ? 2 : -2, i)).ToArray();

        IReadOnlyList<StrokePoint> raw = StrokeOutline.Points(input, new() { Streamline = 0 });
        IReadOnlyList<StrokePoint> smooth = StrokeOutline.Points(input, new() { Streamline = 0.7 });

        double originalDeviation = input.Average(point => Math.Abs(point.Y));
        Assert.Equal(originalDeviation, raw.Average(point => Math.Abs(point.Y)), 9);
        Assert.True(smooth.Average(point => Math.Abs(point.Y)) < originalDeviation / 2);
    }

    [Fact]
    public void FinishedStrokeReachesTheLastSample()
    {
        InkPoint[] input = [new(0, 0, 0), new(22, 8, 2)];
        var options = new StrokeOutlineOptions { Last = false };

        IReadOnlyList<StrokePoint> pendingPoints = StrokeOutline.Points(input, options);
        Assert.Equal(5, pendingPoints.Count);
        StrokePoint pending = pendingPoints[^1];
        StrokePoint finished = StrokeOutline.Points(input, options with { Last = true })[^1];

        Assert.True(pending.X < input[^1].X && pending.Y < input[^1].Y);
        Assert.Equal((input[^1].X, input[^1].Y), (finished.X, finished.Y));
        Assert.True(finished.RunningLength > pending.RunningLength);
        Assert.True(StrokeOutline.Outline(input, options).Max(point => point.X)
            < StrokeOutline.Outline(input, options with { Last = true }).Max(point => point.X));
    }

    [Fact]
    public void SimulatedPressureDropsWhenMovementPerSampleIncreases()
    {
        InkPoint[] input = Enumerable.Range(0, 61)
            .Select(i => new InkPoint(i <= 30 ? i : 30 + ((i - 30) * 10), 0, i)).ToArray();
        var options = new StrokeOutlineOptions { Size = 8, Streamline = 0 };

        IReadOnlyList<StrokePoint> points = StrokeOutline.Points(input, options);
        Assert.True(points.First(point => point.X >= 30).Pressure > 0.6);
        Assert.True(points[^1].Pressure < 0.05);

        IReadOnlyList<StrokePoint> fixedPressure = StrokeOutline.Points(input, options with { SimulatePressure = false });
        Assert.Equal(0.25, fixedPressure[0].Pressure);
        Assert.All(fixedPressure.Skip(1), point => Assert.Equal(0.5, point.Pressure));
    }

    [Fact]
    public void FlatCapsAndTapersStayWithinTheEndpoints()
    {
        InkPoint[] input = Enumerable.Range(0, 51).Select(i => new InkPoint(2 * i, 0, i)).ToArray();
        var options = new StrokeOutlineOptions { Size = 10, Thinning = 0, Streamline = 0 };

        IReadOnlyList<Point> round = StrokeOutline.Outline(input, options);
        Assert.True(round.Min(point => point.X) < -4);
        Assert.True(round.Max(point => point.X) > 104);

        IReadOnlyList<Point> flat = StrokeOutline.Outline(input, options with { CapStart = false, CapEnd = false });
        Assert.All(flat, point => Assert.InRange(point.X, 0, 100));

        IReadOnlyList<Point> tapered = StrokeOutline.Outline(input, options with { TaperStart = 20, TaperEnd = 20 });
        Assert.Contains((100d, 0d), tapered);
        Assert.DoesNotContain(tapered, point => point.X < 0 || point.X > 100);
        Assert.All(tapered.Where(point => point.X is 0 or 100), point => Assert.InRange(Math.Abs(point.Y), 0, 0.011));
        Assert.Contains(tapered, point => point.X is > 30 and < 70 && point.Y == 5);
    }

    [Fact]
    public void FiveThousandSamplesFitWithinTheTimeBudget()
    {
        InkPoint[] input = Enumerable.Range(0, 5_000)
            .Select(i => new InkPoint(i, 20 * Math.Sin(i / 70.0), i)).ToArray();
        var options = new StrokeOutlineOptions();

        // Aquece o JIT e usa a mediana para reduzir a influência do escalonador e do GC.
        for (int i = 0; i < 5; i++)
        {
            _ = StrokeOutline.Outline(input, options);
        }

        var elapsed = new double[11];
        for (int i = 0; i < elapsed.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            IReadOnlyList<Point> outline = StrokeOutline.Outline(input, options);
            elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.NotEmpty(outline);
        }

        Array.Sort(elapsed);
        double median = elapsed[elapsed.Length / 2];
        output.WriteLine($"5.000 pontos: mediana de {median:F3} ms em {elapsed.Length} execuções após aquecimento.");
#if DEBUG
        const double budgetMs = 200;
#else
        const double budgetMs = 20;
#endif
        Assert.True(median < budgetMs, $"Mediana de {median:F3} ms, limite de {budgetMs} ms.");
    }

    private static double Cross(Point a, Point b, Point c) =>
        ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
}