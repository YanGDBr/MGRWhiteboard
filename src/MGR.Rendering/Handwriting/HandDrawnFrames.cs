using System.Collections.Immutable;

using MGR.Core.Geometry;

namespace MGR.Rendering.Handwriting;

/// <summary>Moldura de destaque desenhada à mão em volta de uma expressão ou resultado.</summary>
public enum FrameKind
{
    /// <summary>Retângulo de cantos arredondados em volta (o resultado final, como no caderno).</summary>
    Box,

    /// <summary>Chave "{" à esquerda (um sistema de equações, uma lista de casos).</summary>
    BraceLeft,

    /// <summary>Chave "}" à direita.</summary>
    BraceRight,
}

/// <summary>
/// Gera o traçado de uma moldura como alguém desenharia com a caneta: cantos arredondados, um tremor
/// leve e, no retângulo, o fim passando um pouco do começo. O resultado é um traço comum da lousa:
/// dá para mover, apagar e mudar como qualquer outro.
/// </summary>
public static class HandDrawnFrames
{
    private const double Step = 2;

    /// <summary>Trajetória da moldura em volta de <paramref name="area"/>; <paramref name="seed"/> decide o tremor.</summary>
    public static ImmutableArray<InkPoint> Draw(FrameKind kind, Bounds area, int seed)
    {
        if (area.IsEmpty)
        {
            throw new ArgumentException("A moldura precisa de uma área.", nameof(area));
        }

        var random = new Random(seed);
        double margin = Math.Clamp(0.2 * Math.Max(area.Height, 1), 6, 20);
        List<(double X, double Y)> path = kind == FrameKind.Box ? Box(area, margin) : Brace(area, margin, kind == FrameKind.BraceLeft);
        return Wobble(path, random, kind == FrameKind.Box ? Math.Clamp(0.006 * (area.Width + area.Height), 0.6, 2.2) : 0.5);
    }

    /// <summary>Retângulo de cantos arredondados, no sentido horário a partir do alto à esquerda, passando um pouco do começo.</summary>
    private static List<(double X, double Y)> Box(Bounds area, double margin)
    {
        double left = area.Left - margin, top = area.Top - margin, right = area.Right + margin, bottom = area.Bottom + margin;
        double radius = Math.Min(12, 0.25 * Math.Min(right - left, bottom - top));
        var path = new List<(double X, double Y)>();
        Line(path, (left + radius, top), (right - radius, top));
        Arc(path, right - radius, top + radius, radius, -90, 0);
        Line(path, (right, top + radius), (right, bottom - radius));
        Arc(path, right - radius, bottom - radius, radius, 0, 90);
        Line(path, (right - radius, bottom), (left + radius, bottom));
        Arc(path, left + radius, bottom - radius, radius, 90, 180);
        Line(path, (left, bottom - radius), (left, top + radius));
        Arc(path, left + radius, top + radius, radius, 180, 270);

        // A mão fecha a moldura passando do ponto de partida, um pouco acima da primeira linha.
        double overshoot = Math.Min(0.15 * (right - left), 30);
        double lift = Math.Min(3, 0.1 * margin);
        Line(path, (left + radius, top), (left + radius + overshoot, top - lift));
        return path;
    }

    /// <summary>Chave da altura da área, um pouco afastada dela, desenhada de cima para baixo.</summary>
    private static List<(double X, double Y)> Brace(Bounds area, double margin, bool left)
    {
        double top = area.Top - (margin / 2), bottom = area.Bottom + (margin / 2);
        double height = bottom - top, middle = (top + bottom) / 2;
        double width = Math.Clamp(0.14 * height, 6, 22);
        // "outer" é a ponta do meio; "inner", as pontas de cima e de baixo (do lado da área).
        double inner = left ? area.Left - (0.6 * margin) : area.Right + (0.6 * margin);
        double direction = left ? -1 : 1;
        double outer = inner + (direction * width);
        double spine = inner + (direction * width / 2);
        double h = height;

        var path = new List<(double X, double Y)>();
        Cubic(path, (inner, top), (spine, top), (spine, top + (0.05 * h)), (spine, top + (0.14 * h)));
        Line(path, (spine, top + (0.14 * h)), (spine, middle - (0.12 * h)));
        Cubic(path, (spine, middle - (0.12 * h)), (spine, middle - (0.04 * h)), (outer - (direction * 0.25 * width), middle), (outer, middle));
        Cubic(path, (outer, middle), (outer - (direction * 0.25 * width), middle), (spine, middle + (0.04 * h)), (spine, middle + (0.12 * h)));
        Line(path, (spine, middle + (0.12 * h)), (spine, bottom - (0.14 * h)));
        Cubic(path, (spine, bottom - (0.14 * h)), (spine, bottom - (0.05 * h)), (spine, bottom), (inner, bottom));
        return path;
    }

    /// <summary>Tremor suave da mão: duas ondas ao longo do traço, na direção perpendicular a ele.</summary>
    private static ImmutableArray<InkPoint> Wobble(List<(double X, double Y)> path, Random random, double amplitude)
    {
        double[] along = new double[path.Count];
        for (int i = 1; i < path.Count; i++)
        {
            along[i] = along[i - 1] + Math.Sqrt(((path[i].X - path[i - 1].X) * (path[i].X - path[i - 1].X)) + ((path[i].Y - path[i - 1].Y) * (path[i].Y - path[i - 1].Y)));
        }

        double total = Math.Max(along[^1], 1);
        double f1 = 2 * Math.PI * (1.5 + random.NextDouble()) / total, p1 = 2 * Math.PI * random.NextDouble();
        double f2 = 2 * Math.PI * (4 + (3 * random.NextDouble())) / total, p2 = 2 * Math.PI * random.NextDouble();
        var result = ImmutableArray.CreateBuilder<InkPoint>(path.Count);
        for (int i = 0; i < path.Count; i++)
        {
            (double X, double Y) before = path[Math.Max(0, i - 1)], after = path[Math.Min(path.Count - 1, i + 1)];
            double tx = after.X - before.X, ty = after.Y - before.Y;
            double length = Math.Max(Math.Sqrt((tx * tx) + (ty * ty)), 1e-9);
            double offset = amplitude * ((0.7 * Math.Sin((f1 * along[i]) + p1)) + (0.3 * Math.Sin((f2 * along[i]) + p2)));
            result.Add(new InkPoint(path[i].X - (ty / length * offset), path[i].Y + (tx / length * offset), i * 8L));
        }

        return result.MoveToImmutable();
    }

    private static void Line(List<(double X, double Y)> path, (double X, double Y) from, (double X, double Y) to)
    {
        double length = Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
        int steps = Math.Max(1, (int)Math.Ceiling(length / Step));
        for (int k = path.Count == 0 ? 0 : 1; k <= steps; k++)
        {
            double t = (double)k / steps;
            path.Add((from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t)));
        }
    }

    private static void Arc(List<(double X, double Y)> path, double cx, double cy, double radius, double fromDegrees, double toDegrees)
    {
        int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(toDegrees - fromDegrees) * Math.PI / 180 * radius / Step));
        for (int k = 1; k <= steps; k++)
        {
            double a = (fromDegrees + ((toDegrees - fromDegrees) * k / steps)) * Math.PI / 180;
            path.Add((cx + (radius * Math.Cos(a)), cy + (radius * Math.Sin(a))));
        }
    }

    private static void Cubic(List<(double X, double Y)> path, (double X, double Y) p0, (double X, double Y) c1, (double X, double Y) c2, (double X, double Y) p1)
    {
        double estimate = Math.Sqrt(((p1.X - p0.X) * (p1.X - p0.X)) + ((p1.Y - p0.Y) * (p1.Y - p0.Y))) * 1.3;
        int steps = Math.Max(6, (int)Math.Ceiling(estimate / Step));
        for (int k = path.Count == 0 ? 0 : 1; k <= steps; k++)
        {
            double t = (double)k / steps, u = 1 - t;
            double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
            path.Add(((a * p0.X) + (b * c1.X) + (c * c2.X) + (d * p1.X), (a * p0.Y) + (b * c1.Y) + (c * c2.Y) + (d * p1.Y)));
        }
    }
}
