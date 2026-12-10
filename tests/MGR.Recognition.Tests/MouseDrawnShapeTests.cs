using MGR.Core.Geometry;
using MGR.Recognition.Geometry;

namespace MGR.Recognition.Tests;

/// <summary>
/// Polígonos desenhados como com o mouse: tremor ponto a ponto, uma ondulação lenta, cantos arredondados
/// e um fechamento que não acerta o ponto de partida. Cada forma precisa ser reconhecida na maioria das
/// tentativas e sair regular de verdade (lados iguais, ângulo reto exato); e nunca virar outra coisa.
/// </summary>
public sealed class MouseDrawnShapeTests(ITestOutputHelper output)
{
    private const int Seeds = 60;

    public static TheoryData<string, ShapeDetail, int> Cases => new()
    {
        { "quadrado", ShapeDetail.Square, 54 },
        { "quadrado inclinado", ShapeDetail.Square, 54 },
        { "retângulo", ShapeDetail.Rectangle, 57 },
        { "triângulo retângulo", ShapeDetail.RightTriangle, 57 },
        { "triângulo isósceles", ShapeDetail.IsoscelesTriangle, 54 },
        { "triângulo equilátero", ShapeDetail.EquilateralTriangle, 45 },
        { "triângulo escaleno", ShapeDetail.ScaleneTriangle, 42 },
        { "losango", ShapeDetail.Rhombus, 48 },
        { "paralelogramo", ShapeDetail.Parallelogram, 54 },
        { "trapézio isósceles", ShapeDetail.IsoscelesTrapezoid, 54 },
        { "pentágono", ShapeDetail.RegularPentagon, 42 },
        { "hexágono", ShapeDetail.RegularHexagon, 36 },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void MouseDrawnPolygonIsRecognizedAndRegular(string shape, ShapeDetail expected, int minimum)
    {
        var results = new Dictionary<string, int>();
        int hits = 0;
        for (int seed = 1; seed <= Seeds; seed++)
        {
            FittedShape? fit = ShapeFitter.Fit([Draw(Corners(shape), new Random(seed))]);
            string name = fit is null ? "manuscrito" : fit.Detail.ToString();
            results[name] = results.GetValueOrDefault(name) + 1;
            if (fit?.Detail == expected)
            {
                Assert.True(IsRegular(expected, fit.ControlPoints), $"{shape}, semente {seed}: não ficou regular");
                hits++;
            }
        }

        output.WriteLine($"{shape}: {string.Join(", ", results.OrderByDescending(r => r.Value).Select(r => $"{r.Key} {r.Value}"))}");
        Assert.True(hits >= minimum, $"{shape}: {hits}/{Seeds}");
        // O losango não pode virar quadrado ou retângulo (o ajustador antigo fazia isso).
        Assert.False(shape == "losango" && (results.ContainsKey(nameof(ShapeDetail.Square)) || results.ContainsKey(nameof(ShapeDetail.Rectangle))));
    }

    private static bool IsRegular(ShapeDetail detail, IReadOnlyList<(double X, double Y)> p)
    {
        int n = p.Count;
        double[] sides = [.. Enumerable.Range(0, n).Select(i => Distance(p[i], p[(i + 1) % n]))];
        bool Equal(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(a, b);
        bool RightAt(int i) => Math.Abs(Dot(Sub(p[(i + n - 1) % n], p[i]), Sub(p[(i + 1) % n], p[i]))) <= 1e-6 * sides.Max() * sides.Max();
        bool ParallelSides(int i, int j) => Math.Abs(Cross(Sub(p[(i + 1) % n], p[i]), Sub(p[(j + 1) % n], p[j]))) <= 1e-6 * sides.Max() * sides.Max();
        return detail switch
        {
            ShapeDetail.Square => sides.All(s => Equal(s, sides[0])) && Enumerable.Range(0, 4).All(RightAt),
            ShapeDetail.Rectangle => Enumerable.Range(0, 4).All(RightAt),
            ShapeDetail.RightTriangle or ShapeDetail.RightIsoscelesTriangle => Enumerable.Range(0, 3).Any(RightAt),
            ShapeDetail.IsoscelesTriangle => Equal(sides[0], sides[1]) || Equal(sides[1], sides[2]) || Equal(sides[0], sides[2]),
            ShapeDetail.EquilateralTriangle or ShapeDetail.Rhombus or ShapeDetail.RegularPentagon or ShapeDetail.RegularHexagon =>
                sides.All(s => Equal(s, sides[0])),
            ShapeDetail.Parallelogram => ParallelSides(0, 2) && ParallelSides(1, 3) && Equal(sides[0], sides[2]),
            ShapeDetail.IsoscelesTrapezoid => (ParallelSides(0, 2) && Equal(sides[1], sides[3])) || (ParallelSides(1, 3) && Equal(sides[0], sides[2])),
            _ => true,
        };
    }

    private static (double X, double Y)[] Corners(string shape) => shape switch
    {
        "quadrado" => [(0, 0), (120, 0), (120, 120), (0, 120)],
        "quadrado inclinado" => [.. new (double X, double Y)[] { (0, 0), (120, 0), (120, 120), (0, 120) }.Select(p => Rotate(p, 20))],
        "retângulo" => [(0, 0), (170, 0), (170, 95), (0, 95)],
        "triângulo retângulo" => [(0, 0), (0, 110), (140, 110)],
        "triângulo isósceles" => [(50, 0), (100, 140), (0, 140)],
        "triângulo equilátero" => [(65, 0), (130, 112.6), (0, 112.6)],
        "triângulo escaleno" => [(0, 0), (200, 0), (170, 50)],
        "losango" => [(70, 0), (140, 90), (70, 180), (0, 90)],
        "paralelogramo" => [(50, 0), (190, 0), (140, 100), (0, 100)],
        "trapézio isósceles" => [(40, 0), (130, 0), (170, 100), (0, 100)],
        "pentágono" => [.. Enumerable.Range(0, 5).Select(i => (70 + (70 * Math.Sin(i * 2 * Math.PI / 5)), 70 - (70 * Math.Cos(i * 2 * Math.PI / 5))))],
        "hexágono" => [.. Enumerable.Range(0, 6).Select(i => (70 + (70 * Math.Cos(i * Math.PI / 3)), 70 + (70 * Math.Sin(i * Math.PI / 3))))],
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    /// <summary>Contorno começando num canto qualquer, em qualquer sentido, com os defeitos de um traço de mouse.</summary>
    private static List<InkPoint> Draw((double X, double Y)[] corners, Random random)
    {
        int start = random.Next(corners.Length);
        List<(double X, double Y)> loop = [.. Enumerable.Range(0, corners.Length + 1).Select(i => corners[(start + i) % corners.Length])];
        if (random.Next(2) == 0)
        {
            loop.Reverse();
        }

        var path = new List<(double X, double Y)>();
        for (int i = 1; i < loop.Count; i++)
        {
            (double ax, double ay) = loop[i - 1];
            (double bx, double by) = loop[i];
            int steps = (int)(Distance(loop[i - 1], loop[i]) / 3);
            for (int k = 0; k < steps; k++)
            {
                path.Add((ax + ((bx - ax) * k / steps), ay + ((by - ay) * k / steps)));
            }
        }

        // Cantos arredondados (média móvel), ondulação lenta, tremor e fechamento fora do lugar.
        double phase = random.NextDouble() * Math.Tau, wobble = 0.75 * (2 + (2 * random.NextDouble()));
        double gapX = (random.NextDouble() - 0.5) * 12, gapY = (random.NextDouble() - 0.5) * 12;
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

            double t = (double)i / path.Count;
            double w = wobble * Math.Sin((t * 9) + phase);
            ink.Add(new InkPoint(
                (sx / count) + w + ((random.NextDouble() - 0.5) * 2.5) + (gapX * t),
                (sy / count) - w + ((random.NextDouble() - 0.5) * 2.5) + (gapY * t),
                i * 8));
        }

        return ink;
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static (double X, double Y) Sub((double X, double Y) a, (double X, double Y) b) => (a.X - b.X, a.Y - b.Y);

    private static double Dot((double X, double Y) a, (double X, double Y) b) => (a.X * b.X) + (a.Y * b.Y);

    private static double Cross((double X, double Y) a, (double X, double Y) b) => (a.X * b.Y) - (a.Y * b.X);

    private static (double X, double Y) Rotate((double X, double Y) p, double degrees)
    {
        (double sine, double cosine) = Math.SinCos(degrees * Math.PI / 180);
        return ((p.X * cosine) - (p.Y * sine), (p.X * sine) + (p.Y * cosine));
    }
}
