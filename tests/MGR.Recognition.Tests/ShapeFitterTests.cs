using MGR.Core.Geometry;
using MGR.Recognition.Geometry;

namespace MGR.Recognition.Tests;

public sealed class ShapeFitterTests(ITestOutputHelper output)
{
    private const int Seeds = 60;

    public static TheoryData<string, GeometricShapeKind?> Sketches => new()
    {
        { "reta horizontal", GeometricShapeKind.Line },
        { "reta vertical", GeometricShapeKind.Line },
        { "seta em um traço", GeometricShapeKind.Arrow },
        { "seta em dois traços", GeometricShapeKind.Arrow },
        { "seta com uma asa separada", GeometricShapeKind.Arrow },
        { "seta em três traços", GeometricShapeKind.Arrow },
        { "círculo", GeometricShapeKind.Ellipse },
        { "elipse", GeometricShapeKind.Ellipse },
        { "retângulo a 3°", GeometricShapeKind.Rectangle },
        { "retângulo a 27°", GeometricShapeKind.Rectangle },
        { "retângulo em quatro traços", GeometricShapeKind.Rectangle },
        { "triângulo", GeometricShapeKind.Triangle },
        { "x", null },
        { "2", null },
        { "zigue-zague", null },
        { "rabisco sobre a reta", null },
        { "rabisco fechado", null },
        { "círculo percorrido duas vezes", null },
        { "pentágono", GeometricShapeKind.Polygon },
        // Desde 20/12/2026 uma volta quase completa vira a forma (com o mouse, a ponta raramente encosta);
        // o "U", que perdeu um lado inteiro, continua manuscrito.
        { "arco quase fechado", GeometricShapeKind.Ellipse },
        { "retângulo sem um lado", null },
    };

    [Theory]
    [MemberData(nameof(Sketches))]
    public void FitsAndRejectsSketchesAcrossSeeds(string sketch, GeometricShapeKind? expected)
    {
        var misses = new List<string>();
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var random = new Random(seed);
            double scale = 0.35 + (2.65 * random.NextDouble());
            double x = (random.NextDouble() - 0.5) * 1000;
            double y = (random.NextDouble() - 0.5) * 1000;
            (double X, double Y)[][] paths = CreateSketch(sketch, random);
            IReadOnlyList<InkPoint>[] strokes = [.. paths.Select(path => path.Select((point, i) => new InkPoint(
                x + (scale * (point.X + Tremor(random))), y + (scale * (point.Y + Tremor(random))), i)).ToArray())];

            FittedShape? result = ShapeFitter.Fit(strokes);
            if (result?.Kind != expected || (result is not null && !HasExpectedGeometry(sketch, result, x, y, scale)))
            {
                misses.Add($"semente {seed}: {result?.Kind.ToString() ?? "nulo"}");
            }
        }

        output.WriteLine($"{sketch}: {Seeds - misses.Count}/{Seeds} acertos ({(Seeds - misses.Count) / (double)Seeds:P0})");
        Assert.True(misses.Count == 0, string.Join(", ", misses));
    }

    [Fact]
    public void DegenerateOrInvalidInkIsRejected()
    {
        Assert.Null(ShapeFitter.Fit([]));
        Assert.Null(ShapeFitter.Fit([[]]));
        Assert.Null(ShapeFitter.Fit([[new InkPoint(1, 2, 0), new InkPoint(1, 2, 1)]]));
        Assert.Null(ShapeFitter.Fit([[new InkPoint(0, 0, 0), new InkPoint(double.NaN, 2, 1)]]));
    }

    [Theory]
    [InlineData(4.9, true)]
    [InlineData(5, true)]
    [InlineData(5.1, false)]
    public void StraightLineSnapsOnlyWithinFiveDegrees(double angle, bool aligned)
    {
        (double X, double Y) end = Rotate((100, 0), angle);
        FittedShape? shape = ShapeFitter.Fit([[new InkPoint(0, 0, 0), new InkPoint(end.X, end.Y, 1)]]);
        Assert.NotNull(shape);
        Assert.Equal(GeometricShapeKind.Line, shape.Kind);
        Assert.Equal(aligned, shape.ControlPoints[0].Y == shape.ControlPoints[1].Y);
    }

    [Fact]
    public void ConfidenceDecreasesWithResidualError()
    {
        FittedShape? straight = ShapeFitter.Fit([[new InkPoint(0, 0, 0), new InkPoint(100, 0, 2)]]);
        FittedShape? bent = ShapeFitter.Fit([[new InkPoint(0, 0, 0), new InkPoint(50, 2, 1), new InkPoint(100, 0, 2)]]);
        Assert.NotNull(straight);
        Assert.NotNull(bent);
        Assert.Equal(GeometricShapeKind.Line, bent.Kind);
        Assert.True(bent.Confidence < straight.Confidence);
    }

    private static bool HasExpectedGeometry(string sketch, FittedShape shape, double x, double y, double scale)
    {
        if (shape.Confidence is not (> 0 and <= 1) || shape.ControlPoints.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
        {
            return false;
        }

        switch (shape.Kind)
        {
            case GeometricShapeKind.Line:
                return shape.ControlPoints.Length == 2 && (sketch == "reta horizontal"
                    ? shape.ControlPoints[0].Y == shape.ControlPoints[1].Y
                    : shape.ControlPoints[0].X == shape.ControlPoints[1].X);
            case GeometricShapeKind.Arrow:
                double tip = sketch == "seta em três traços" ? 0 : 100;
                return shape.ControlPoints.Length == 2
                    && Math.Abs(shape.ControlPoints[1].X - (x + (tip * scale))) < 2 * scale;
            case GeometricShapeKind.Ellipse when sketch == "arco quase fechado":
                // O arco de 45 × 40 que não fechou: o centro no lugar e os raios perto dos desenhados.
                (double cx, double cy) = shape.ControlPoints[0];
                return shape.ControlPoints.Length == 3 && double.Hypot(cx - x, cy - y) < 3 * scale
                    && shape.ControlPoints.Skip(1).All(p => double.Hypot(p.X - cx, p.Y - cy) / scale is > 37 and < 48);
            case GeometricShapeKind.Ellipse:
                return CheckEllipse(shape, sketch == "círculo", x, y, scale);
            case GeometricShapeKind.Rectangle:
                return CheckRectangle(shape, sketch != "retângulo a 27°");
            case GeometricShapeKind.Polygon:
                return shape.ControlPoints.Length == 5 && shape.Detail == ShapeDetail.RegularPentagon;
            case GeometricShapeKind.Triangle:
                return shape.ControlPoints.Length == 3
                    && shape.ControlPoints.Any(p => Math.Abs(p.X - (x + (33 * scale))) < 2 * scale
                        && Math.Abs(p.Y - (y - (12 * scale))) < 2 * scale);
            default:
                return false;
        }
    }

    private static bool CheckEllipse(FittedShape shape, bool circle, double x, double y, double scale)
    {
        if (shape.ControlPoints.Length != 3)
        {
            return false;
        }

        (double cx, double cy) = shape.ControlPoints[0];
        (double ax, double ay) = shape.ControlPoints[1];
        (double bx, double by) = shape.ControlPoints[2];
        double major = double.Hypot(ax - cx, ay - cy) / scale;
        double minor = double.Hypot(bx - cx, by - cy) / scale;
        return double.Hypot(cx - x, cy - y) < scale
            && (circle ? Math.Abs(major - minor) < 1e-9 && Math.Abs(major - 41.5) < 1
                : Math.Abs(major - 55) < 1 && Math.Abs(minor - 25) < 1
                    && Math.Abs(Math.Atan2(ay - cy, ax - cx) - Radians(31)) < Radians(2));
    }

    private static bool CheckRectangle(FittedShape shape, bool aligned)
    {
        if (shape.ControlPoints.Length != 4)
        {
            return false;
        }

        for (int i = 0; i < shape.ControlPoints.Length; i++)
        {
            (double x0, double y0) = shape.ControlPoints[i];
            (double x1, double y1) = shape.ControlPoints[(i + 1) % 4];
            (double x2, double y2) = shape.ControlPoints[(i + 2) % 4];
            if (aligned != (x0 == x1 || y0 == y1)
                || Math.Abs(((x1 - x0) * (x2 - x1)) + ((y1 - y0) * (y2 - y1))) > 1e-8)
            {
                return false;
            }
        }

        return true;
    }

    private static (double X, double Y)[][] CreateSketch(string sketch, Random random) => sketch switch
    {
        "reta horizontal" => [Polyline((0, 0), (100, 6))],
        "reta vertical" => [Polyline((0, 0), (6, -100))],
        "seta em um traço" => [Polyline((0, 0), (100, 5), (80, -11), (100, 5), (80, 21))],
        "seta em dois traços" => [Polyline((100, 0), (0, 0)), Polyline((81, -16), (100, 0), (81, 15))],
        "seta com uma asa separada" => [Polyline((81, 15), (100, 0)), Polyline((81, -16), (100, 0), (0, 0))],
        "seta em três traços" => [Polyline((20, -13), (1, 1)), Polyline((100, -8), (0, 0)), Polyline((1, 0), (19, 15))],
        "círculo" => [Oval(43, 40, 0, 1, random)],
        "elipse" => [Oval(55, 25, 31, 1, random)],
        "retângulo a 3°" => [Rectangle(3, random)],
        "retângulo a 27°" => [Rectangle(27, random)],
        "retângulo em quatro traços" => [Polyline((0, 0), (0, 65)), Polyline((100, 65), (100, 0)),
            Polyline((0, 0), (100, 0)), Polyline((100, 65), (0, 65))],
        "triângulo" => [Polyline((21.5, 24), (33, -12), (93, 60), (10, 60), (21.5, 24))],
        "x" => [Polyline((12, 10), (78, 92)), Polyline((78, 10), (12, 92))],
        "2" => [Polyline((12, 18), (21, 5), (39, 0), (58, 4), (67, 15), (64, 30),
            (49, 47), (23, 68), (10, 85), (73, 85))],
        "zigue-zague" => [Polyline((0, 0), (30, 40), (60, 0), (90, 40), (120, 0))],
        "rabisco sobre a reta" => [Polyline((0, 0), (85, 0), (15, 0), (100, 0))],
        "rabisco fechado" => [Polyline((0, 0), (100, 70), (100, 0), (0, 70), (0, 0))],
        "círculo percorrido duas vezes" => [Oval(45, 45, 0, 2, random)],
        "pentágono" => [Polyline([.. Enumerable.Range(0, 6).Select(i => Rotate((50, 0), 72 * (i % 5)))])],
        "arco quase fechado" => [Oval(45, 40, 0, 0.87, random)],
        "retângulo sem um lado" => [Polyline((0, 0), (100, 0), (100, 60), (0, 60))],
        _ => throw new ArgumentOutOfRangeException(nameof(sketch)),
    };

    private static (double X, double Y)[] Rectangle(double angle, Random random)
    {
        // Varia o ponto inicial e o sentido, incluindo início no meio de um lado.
        (double X, double Y)[] corners = [(40, 0), (100, 0), (100, 60), (0, 60), (0, 0)];
        int start = random.Next(corners.Length);
        (double X, double Y)[] loop = [.. corners.Skip(start), .. corners.Take(start + 1)];
        if (random.Next(2) == 0)
        {
            Array.Reverse(loop);
        }

        return Polyline([.. loop.Select(p => Rotate(p, angle))]);
    }

    private static (double X, double Y)[] Oval(double rx, double ry, double angle, double turns, Random random)
    {
        double start = random.NextDouble() * Math.Tau;
        double travel = (random.Next(2) == 0 ? 1 : -1) * Math.Tau * turns;
        return [.. Enumerable.Range(0, 73).Select(i =>
        {
            double t = start + (travel * Math.Pow(i / 72.0, 1.35));
            return Rotate((rx * Math.Cos(t), ry * Math.Sin(t)), angle);
        })];
    }

    private static (double X, double Y)[] Polyline(params (double X, double Y)[] vertices)
    {
        var points = new List<(double X, double Y)> { vertices[0] };
        for (int i = 1; i < vertices.Length; i++)
        {
            (double x, double y) = vertices[i - 1];
            (double endX, double endY) = vertices[i];
            int steps = Math.Max(2, (int)Math.Ceiling(double.Hypot(endX - x, endY - y) / 4));
            for (int j = 1; j <= steps; j++)
            {
                double t = j / (double)steps;
                points.Add((x + (t * (endX - x)), y + (t * (endY - y))));
            }
        }

        return [.. points];
    }

    private static double Radians(double angle) => angle * Math.PI / 180;

    private static (double X, double Y) Rotate((double X, double Y) point, double angle)
    {
        (double sine, double cosine) = Math.SinCos(Radians(angle));
        return ((point.X * cosine) - (point.Y * sine), (point.X * sine) + (point.Y * cosine));
    }

    private static double Tremor(Random random) => (random.NextDouble() - 0.5) * 1.3;
}