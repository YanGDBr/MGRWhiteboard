using MGR.Core.Geometry;

using Shape = System.Collections.Generic.List<System.Collections.Generic.List<(double X, double Y)>>;

namespace MGR.Recognition.Shapes;

/// <summary>
/// Exemplos padrão sintéticos: cada forma é descrita por traços numa caixa unitária
/// (y cresce para baixo) e recebe variações determinísticas de inclinação, proporção,
/// rotação e tremor. Servem para a lousa funcionar antes do cadastro da caligrafia pessoal;
/// serão complementados por escritas reais gravadas em <c>data/templates</c>.
/// </summary>
public static class DefaultTemplates
{
    private const int VariantsPerShape = 6;
    private const int PointsPerArc = 14;

    public static IReadOnlyList<ShapeTemplate> Create(int seed = 1234)
    {
        var random = new Random(seed);
        var templates = new List<ShapeTemplate>();
        foreach ((string shapeClass, Shape shape) in BaseShapes())
        {
            templates.Add(new ShapeTemplate(shapeClass, ToInk(shape), TemplateSource.Default));
            for (int i = 0; i < VariantsPerShape; i++)
            {
                templates.Add(new ShapeTemplate(shapeClass, ToInk(Vary(shape, random)), TemplateSource.Default));
            }
        }

        return templates;
    }

    /// <summary>Formas-base. Algumas classes têm mais de uma maneira comum de escrever.</summary>
    internal static IEnumerable<(string ShapeClass, Shape Shape)> BaseShapes()
    {
        // x: dois riscos cruzados, ou dois arcos de costas ")(".
        yield return (ShapeClasses.X, [Line((0, 0), (1, 1)), Line((1, 0), (0, 1))]);
        yield return (ShapeClasses.X, [Arc(0.05, 0.5, 0.45, 0.5, 90, -90), Arc(0.95, 0.5, 0.45, 0.5, 90, 270)]);

        yield return (ShapeClasses.HorizontalLine, [Line((0, 0.5), (1, 0.5))]);
        yield return (ShapeClasses.EqualsSign, [Line((0, 0.3), (1, 0.3)), Line((0, 0.7), (1, 0.7))]);
        yield return (ShapeClasses.Plus, [Line((0.5, 0), (0.5, 1)), Line((0, 0.5), (1, 0.5))]);

        // Setas: haste e ponta em traços separados, ou ponta em dois riscos.
        yield return (ShapeClasses.ArrowRight, [Line((0, 0.5), (1, 0.5)), Poly((0.8, 0.32), (1, 0.5), (0.8, 0.68))]);
        yield return (ShapeClasses.ArrowRight, [Poly((0, 0.5), (1, 0.5), (0.8, 0.32)), Line((1, 0.5), (0.8, 0.68))]);
        yield return (ShapeClasses.ArrowLeft, [Line((1, 0.5), (0, 0.5)), Poly((0.2, 0.32), (0, 0.5), (0.2, 0.68))]);
        yield return (ShapeClasses.ArrowLeft, [Poly((1, 0.5), (0, 0.5), (0.2, 0.32)), Line((0, 0.5), (0.2, 0.68))]);

        // Meias-setas que formam o ⇌: a de cima aponta para a direita com a farpa para cima,
        // a de baixo aponta para a esquerda com a farpa para baixo.
        yield return (ShapeClasses.HarpoonRight, [Poly((0, 0.6), (1, 0.6), (0.78, 0.4))]);
        yield return (ShapeClasses.HarpoonRight, [Line((0, 0.6), (1, 0.6)), Line((0.78, 0.4), (1, 0.6))]);
        yield return (ShapeClasses.HarpoonLeft, [Poly((1, 0.4), (0, 0.4), (0.22, 0.6))]);
        yield return (ShapeClasses.HarpoonLeft, [Line((1, 0.4), (0, 0.4)), Line((0.22, 0.6), (0, 0.4))]);

        yield return (ShapeClasses.Digit(0), [Arc(0.3, 0.5, 0.28, 0.48, 90, 450)]);
        yield return (ShapeClasses.Digit(1), [Line((0.35, 0), (0.35, 1))]);
        yield return (ShapeClasses.Digit(1), [Poly((0.12, 0.22), (0.35, 0), (0.35, 1))]);
        yield return (ShapeClasses.Digit(1), [Poly((0.12, 0.22), (0.35, 0), (0.35, 1)), Line((0.12, 1), (0.58, 1))]);
        yield return (ShapeClasses.Digit(2), [Concat(Arc(0.3, 0.27, 0.25, 0.25, 160, -30), Poly((0.05, 1), (0.6, 1)))]);
        yield return (ShapeClasses.Digit(3), [Concat(Arc(0.3, 0.25, 0.22, 0.22, 150, -90), Arc(0.3, 0.72, 0.27, 0.27, 90, -150))]);
        yield return (ShapeClasses.Digit(4), [Poly((0.45, 0), (0.05, 0.65), (0.6, 0.65)), Line((0.45, 0.3), (0.45, 1))]);
        yield return (ShapeClasses.Digit(5), [Concat(Poly((0.55, 0), (0.1, 0), (0.08, 0.42)), Arc(0.3, 0.68, 0.28, 0.3, 125, -150))]);
        yield return (ShapeClasses.Digit(5), [Concat(Poly((0.1, 0), (0.08, 0.42)), Arc(0.3, 0.68, 0.28, 0.3, 125, -150)), Line((0.1, 0), (0.55, 0))]);
        yield return (ShapeClasses.Digit(6), [Concat(Poly((0.5, 0.02), (0.25, 0.25), (0.07, 0.62)), Arc(0.3, 0.74, 0.24, 0.24, 180, -180))]);
        yield return (ShapeClasses.Digit(7), [Poly((0.02, 0), (0.6, 0), (0.2, 1))]);
        yield return (ShapeClasses.Digit(8), [Concat(Arc(0.3, 0.24, 0.21, 0.23, -90, 270), Arc(0.3, 0.73, 0.27, 0.26, 90, -270))]);
        yield return (ShapeClasses.Digit(9), [Concat(Arc(0.3, 0.28, 0.25, 0.27, 0, 360), Poly((0.55, 0.28), (0.5, 1)))]);
    }

    internal static Shape Vary(Shape shape, Random random)
    {
        double slant = Next(random, -0.18, 0.18);
        double aspect = Next(random, 0.85, 1.2);
        double angle = Next(random, -6, 6) * Math.PI / 180;
        double cos = Math.Cos(angle);
        double sin = Math.Sin(angle);
        const double Jitter = 0.012;

        return
        [
            .. shape.Select(stroke => (List<(double X, double Y)>)
            [
                .. stroke.Select(p =>
                {
                    double x = (p.X - 0.5) * aspect;
                    double y = p.Y - 0.5;
                    x -= slant * y;
                    double rx = (x * cos) - (y * sin);
                    double ry = (x * sin) + (y * cos);
                    return (rx + Next(random, -Jitter, Jitter), ry + Next(random, -Jitter, Jitter));
                }),
            ]),
        ];
    }

    internal static IReadOnlyList<IReadOnlyList<InkPoint>> ToInk(Shape shape, double size = 100)
    {
        long time = 0;
        var strokes = new List<IReadOnlyList<InkPoint>>();
        foreach (List<(double X, double Y)> stroke in shape)
        {
            var points = new List<InkPoint>();
            foreach ((double x, double y) in Densify(stroke))
            {
                points.Add(new InkPoint(x * size, y * size, time));
                time += 8;
            }

            strokes.Add(points);
            time += 200;
        }

        return strokes;
    }

    private static IEnumerable<(double X, double Y)> Densify(List<(double X, double Y)> stroke)
    {
        if (stroke.Count == 1)
        {
            yield return stroke[0];
            yield break;
        }

        for (int i = 1; i < stroke.Count; i++)
        {
            (double ax, double ay) = stroke[i - 1];
            (double bx, double by) = stroke[i];
            const int Steps = 6;
            for (int s = 0; s < Steps; s++)
            {
                double t = s / (double)Steps;
                yield return (ax + ((bx - ax) * t), ay + ((by - ay) * t));
            }
        }

        yield return stroke[^1];
    }

    private static double Next(Random random, double min, double max) => min + (random.NextDouble() * (max - min));

    private static List<(double X, double Y)> Line((double X, double Y) a, (double X, double Y) b) => [a, b];

    private static List<(double X, double Y)> Poly(params (double X, double Y)[] points) => [.. points];

    private static List<(double X, double Y)> Concat(List<(double X, double Y)> first, List<(double X, double Y)> second) =>
        [.. first, .. second];

    /// <summary>Arco de elipse, em graus, no sentido matemático (y para cima), convertido para a tela.</summary>
    private static List<(double X, double Y)> Arc(double cx, double cy, double rx, double ry, double fromDegrees, double toDegrees)
    {
        var points = new List<(double X, double Y)>(PointsPerArc + 1);
        for (int i = 0; i <= PointsPerArc; i++)
        {
            double angle = (fromDegrees + ((toDegrees - fromDegrees) * i / PointsPerArc)) * Math.PI / 180;
            points.Add((cx + (rx * Math.Cos(angle)), cy - (ry * Math.Sin(angle))));
        }

        return points;
    }
}
