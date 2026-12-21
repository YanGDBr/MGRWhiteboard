using System.Collections.Immutable;

namespace MGR.Core.Geometry;

/// <summary>
/// Borracha parcial: o que sobra de um traço depois que uma borracha redonda passa por ele. A borracha
/// anda em segmentos (de onde o mouse estava até onde está), então cada passada é uma cápsula: os pontos
/// a até <c>radius</c> do segmento somem e o traço se parte nos pedaços que ficaram de fora.
/// </summary>
public static class StrokeCutter
{
    /// <summary>
    /// Pedaços de <paramref name="points"/> fora da cápsula de <paramref name="from"/> a <paramref name="to"/>.
    /// Nulo se a borracha não tocou o traço; vazio se ele sumiu inteiro. Migalhas menores que meio raio somem também.
    /// </summary>
    public static IReadOnlyList<ImmutableArray<InkPoint>>? Cut(
        IReadOnlyList<InkPoint> points, (double X, double Y) from, (double X, double Y) to, double radius)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        if (points.Count == 0)
        {
            return null;
        }

        Bounds capsule = new Bounds(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y)).Inflate(radius);
        if (!Bounds.FromPoints(points).Intersects(capsule))
        {
            return null;
        }

        // Pontos a cada terço do raio, para o corte cair perto da borda da borracha mesmo em retas longas.
        List<InkPoint> samples = Densify(points, radius / 3);
        bool[] erased = [.. samples.Select(p => DistanceToSegment(p.X, p.Y, from, to) <= radius)];
        if (!erased.Contains(true))
        {
            return null;
        }

        var pieces = new List<ImmutableArray<InkPoint>>();
        var current = new List<InkPoint>();
        for (int i = 0; i <= samples.Count; i++)
        {
            if (i < samples.Count && !erased[i])
            {
                current.Add(samples[i]);
                continue;
            }

            if (current.Count >= 2 && Length(current) >= radius / 2)
            {
                pieces.Add([.. current]);
            }

            current.Clear();
        }

        return pieces;
    }

    private static List<InkPoint> Densify(IReadOnlyList<InkPoint> points, double step)
    {
        var result = new List<InkPoint>(points.Count) { points[0] };
        for (int i = 1; i < points.Count; i++)
        {
            InkPoint a = points[i - 1], b = points[i];
            double length = Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));
            int parts = Math.Max(1, (int)Math.Ceiling(length / step));
            for (int k = 1; k <= parts; k++)
            {
                double t = (double)k / parts;
                result.Add(new InkPoint(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t),
                    a.TimestampMs + (long)((b.TimestampMs - a.TimestampMs) * t), a.PressureTowards(b, t)));
            }
        }

        return result;
    }

    private static double Length(List<InkPoint> points)
    {
        double total = 0;
        for (int i = 1; i < points.Count; i++)
        {
            total += Math.Sqrt(((points[i].X - points[i - 1].X) * (points[i].X - points[i - 1].X)) + ((points[i].Y - points[i - 1].Y) * (points[i].Y - points[i - 1].Y)));
        }

        return total;
    }

    private static double DistanceToSegment(double x, double y, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared <= double.Epsilon ? 0 : Math.Clamp((((x - a.X) * dx) + ((y - a.Y) * dy)) / lengthSquared, 0, 1);
        double px = a.X + (t * dx) - x, py = a.Y + (t * dy) - y;
        return Math.Sqrt((px * px) + (py * py));
    }
}
