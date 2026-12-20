using MGR.Core.Geometry;
using MGR.Recognition.Geometry;

namespace MGR.Recognition.Tests;

/// <summary>
/// Formas como a pessoa desenha com o mouse sem caprichar: o fim não chega ao começo (a porcentagem é o
/// trecho que falta, medido pelo tamanho da forma) ou a forma sai em mais de um traço (dois "L" no retângulo, dois arcos no
/// círculo, um "V" e uma base no triângulo).
/// </summary>
public sealed class OpenAndMultiStrokeShapeTests(ITestOutputHelper output)
{
    private const int Seeds = 40;

    public static TheoryData<string, GeometricShapeKind, int> Cases => new()
    {
        { "retângulo aberto 30%", GeometricShapeKind.Rectangle, 34 },
        { "retângulo aberto 50%", GeometricShapeKind.Rectangle, 32 },
        { "triângulo aberto 40%", GeometricShapeKind.Triangle, 32 },
        { "círculo aberto 30%", GeometricShapeKind.Ellipse, 36 },
        { "círculo aberto 60%", GeometricShapeKind.Ellipse, 32 },
        { "elipse aberta 20%", GeometricShapeKind.Ellipse, 30 },
        { "retângulo em dois L", GeometricShapeKind.Rectangle, 34 },
        { "retângulo em quatro lados soltos", GeometricShapeKind.Rectangle, 30 },
        { "triângulo em V e base", GeometricShapeKind.Triangle, 30 },
        { "círculo em dois arcos", GeometricShapeKind.Ellipse, 30 },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void LooseSketchesBecomeTheShape(string sketch, GeometricShapeKind expected, int minimum)
    {
        var results = new Dictionary<string, int>();
        int hits = 0;
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var random = new Random(seed);
            FittedShape? fit = ShapeFitter.Fit(Strokes(sketch, random));
            string name = fit is null ? "manuscrito" : fit.Kind.ToString();
            results[name] = results.GetValueOrDefault(name) + 1;
            hits += fit?.Kind == expected ? 1 : 0;

        }

        output.WriteLine($"{sketch}: {string.Join(", ", results.OrderByDescending(r => r.Value).Select(r => $"{r.Key} {r.Value}"))}");
        Assert.True(hits >= minimum, $"{sketch}: {hits}/{Seeds}");
    }

    [Fact]
    public void AnOpenCurveOrAZigzagIsNotForcedIntoAShape()
    {
        // Meia volta de círculo e um "Z" continuam manuscritos.
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var random = new Random(seed);
            Assert.Null(ShapeFitter.Fit([Arc(80, 80, 60, 60, 0, 0.5, random)]));
            Assert.Null(ShapeFitter.Fit([Path([(0, 0), (120, 0), (0, 90), (120, 90)], random)]));
        }
    }

    private static IReadOnlyList<IReadOnlyList<InkPoint>> Strokes(string sketch, Random random)
    {
        (double X, double Y)[] rectangle = [(0, 0), (170, 0), (170, 100), (0, 100)];
        (double X, double Y)[] triangle = [(70, 0), (140, 120), (0, 120)];
        return sketch switch
        {
            "retângulo aberto 30%" => [Open(rectangle, 0.3, random)],
            "retângulo aberto 50%" => [Open(rectangle, 0.5, random)],
            "triângulo aberto 40%" => [Open(triangle, 0.4, random)],
            "círculo aberto 30%" => [Arc(80, 80, 70, 70, random.NextDouble(), 1 - (0.3 * 140 / (Math.Tau * 70)), random)],
            "círculo aberto 60%" => [Arc(80, 80, 70, 70, random.NextDouble(), 1 - (0.6 * 140 / (Math.Tau * 70)), random)],
            "elipse aberta 20%" => [Arc(100, 60, 100, 55, random.NextDouble(), 0.80, random)],
            "retângulo em dois L" => [Path([(0, 0), (170, 0), (170, 100)], random), Path([(166, 104), (4, 102), (2, 6)], random)],
            "retângulo em quatro lados soltos" =>
            [
                Path([(0, 0), (170, 0)], random), Path([(174, 6), (172, 100)], random),
                Path([(166, 106), (4, 102)], random), Path([(-4, 96), (-2, 8)], random),
            ],
            "triângulo em V e base" => [Path([(0, 120), (70, 0), (140, 120)], random), Path([(134, 126), (6, 124)], random)],
            "círculo em dois arcos" =>
            [
                Arc(80, 80, 70, 70, 0, 0.5, random),
                Arc(80, 80, 70, 70, 0.52, 0.47, random),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(sketch)),
        };
    }

    /// <summary>Contorno fechado percorrido até faltar um trecho de <paramref name="gap"/> vezes o tamanho da forma.</summary>
    private static List<InkPoint> Open((double X, double Y)[] corners, double gap, Random random)
    {
        int start = random.Next(corners.Length);
        List<(double X, double Y)> loop = [.. Enumerable.Range(0, corners.Length + 1).Select(i => corners[(start + i) % corners.Length])];
        List<(double X, double Y)> dense = Densify(loop);
        double size = Math.Max(corners.Max(c => c.X) - corners.Min(c => c.X), corners.Max(c => c.Y) - corners.Min(c => c.Y));
        int missing = (int)(gap * size / 3);
        return Jitter(dense.Take(dense.Count - missing).ToList(), random);
    }

    private static List<InkPoint> Path((double X, double Y)[] points, Random random) => Jitter(Densify([.. points]), random);

    /// <summary>Arco de elipse a partir de uma fração da volta, cobrindo <paramref name="span"/> da volta.</summary>
    private static List<InkPoint> Arc(double cx, double cy, double rx, double ry, double from, double span, Random random)
    {
        int count = (int)(span * 120);
        return Jitter([.. Enumerable.Range(0, count).Select(i =>
        {
            double angle = (from + (span * i / count)) * Math.Tau;
            return (cx + (rx * Math.Cos(angle)), cy + (ry * Math.Sin(angle)));
        })], random);
    }

    private static List<(double X, double Y)> Densify(List<(double X, double Y)> points)
    {
        var path = new List<(double X, double Y)>();
        for (int i = 1; i < points.Count; i++)
        {
            (double ax, double ay) = points[i - 1];
            (double bx, double by) = points[i];
            int steps = Math.Max(2, (int)(Math.Sqrt(((bx - ax) * (bx - ax)) + ((by - ay) * (by - ay))) / 3));
            for (int k = 0; k < steps; k++)
            {
                path.Add((ax + ((bx - ax) * k / steps), ay + ((by - ay) * k / steps)));
            }
        }

        path.Add(points[^1]);
        return path;
    }

    /// <summary>Cantos arredondados, ondulação lenta e tremor de mouse.</summary>
    private static List<InkPoint> Jitter(List<(double X, double Y)> path, Random random)
    {
        double phase = random.NextDouble() * Math.Tau, wobble = 1.5 + (1.5 * random.NextDouble());
        var ink = new List<InkPoint>(path.Count);
        for (int i = 0; i < path.Count; i++)
        {
            double sx = 0, sy = 0;
            int count = 0;
            for (int j = Math.Max(0, i - 2); j <= Math.Min(path.Count - 1, i + 2); j++)
            {
                sx += path[j].X;
                sy += path[j].Y;
                count++;
            }

            double w = wobble * Math.Sin((i * 0.07) + phase);
            ink.Add(new InkPoint((sx / count) + w + ((random.NextDouble() - 0.5) * 2.5), (sy / count) - w + ((random.NextDouble() - 0.5) * 2.5), i * 8));
        }

        return ink;
    }
}
