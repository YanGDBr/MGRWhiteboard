using MGR.Core.Geometry;

namespace MGR.Recognition.Shapes;

/// <summary>Ponto da nuvem normalizada do $Q e sua célula na tabela de distâncias.</summary>
internal readonly record struct CloudPoint(double X, double Y, int Cell);

/// <summary>
/// Desenho normalizado para o reconhecedor $Q (Vatavu, Anthony e Wobbrock, 2018):
/// reamostrado em <see cref="SampleCount"/> pontos, escalado de forma uniforme, centrado na
/// origem e acompanhado de uma tabela de limites inferiores de distância por célula.
/// A ordem e a direção dos traços não importam; a forma e a rotação importam.
/// </summary>
/// <remarks>
/// Por normalizar o tamanho, a nuvem não distingue <c>c</c> de <c>C</c> nem <c>o</c> de <c>O</c>.
/// Essa decisão cabe ao analisador espacial, pelo tamanho relativo aos vizinhos.
/// </remarks>
public sealed class PointCloud
{
    /// <summary>Pontos por nuvem; 32 é o valor do artigo e equilibra precisão e velocidade.</summary>
    public const int SampleCount = 32;

    private const int LookupSize = 64;
    private const int CellsPerUnit = LookupSize / 2;

    private PointCloud(CloudPoint[] points, double[] lookup, int strokeCount)
    {
        Points = points;
        Lookup = lookup;
        StrokeCount = strokeCount;
    }

    public int StrokeCount { get; }

    internal CloudPoint[] Points { get; }

    private double[] Lookup { get; }

    /// <summary>
    /// Normaliza um desenho de um ou mais traços. Traços sem comprimento não contam na geometria
    /// quando há algum segmento percorrido. Um desenho só de cliques equivale a um ponto.
    /// </summary>
    public static PointCloud FromStrokes(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        CloudPoint[] points = OrderedPoints(strokes);
        return new PointCloud(points, BuildLookup(points), strokes.Count);
    }

    internal static CloudPoint[] OrderedPoints(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        var raw = new List<(double X, double Y, int Stroke)>();
        for (int s = 0; s < strokes.Count; s++)
        {
            raw.AddRange(strokes[s].Select(p => (p.X, p.Y, s)));
        }

        if (raw.Count == 0)
        {
            throw new ArgumentException("O desenho precisa de pelo menos um ponto.", nameof(strokes));
        }

        List<(double X, double Y)> sampled = Resample(raw, SampleCount);
        Scale(sampled);
        TranslateToCentroid(sampled);

        return [.. sampled.Select(p => new CloudPoint(p.X, p.Y, (CellIndex(p.X) * LookupSize) + CellIndex(p.Y)))];
    }

    internal double LowerBoundSquared(CloudPoint p) => Lookup[p.Cell];

    private static List<(double X, double Y)> Resample(List<(double X, double Y, int Stroke)> points, int n)
    {
        double pathLength = 0;
        int firstSegmentEnd = 0;
        int lastSegmentEnd = 0;
        for (int i = 1; i < points.Count; i++)
        {
            if (points[i].Stroke == points[i - 1].Stroke)
            {
                double length = Distance(points[i - 1], points[i]);
                if (length > 0)
                {
                    firstSegmentEnd = firstSegmentEnd == 0 ? i : firstSegmentEnd;
                    lastSegmentEnd = i;
                    pathLength += length;
                }
            }
        }

        // Desenho sem comprimento (um ponto ou pontos repetidos): todos os pontos no mesmo lugar.
        if (pathLength <= double.Epsilon)
        {
            return [.. Enumerable.Repeat((points[0].X, points[0].Y), n)];
        }

        double interval = pathLength / (n - 1);
        double accumulated = 0;
        List<(double X, double Y, int Stroke)> source = points.GetRange(firstSegmentEnd - 1, lastSegmentEnd - firstSegmentEnd + 2);
        var result = new List<(double X, double Y)>(n) { (source[0].X, source[0].Y) };

        for (int i = 1; i < source.Count && result.Count < n; i++)
        {
            if (source[i].Stroke != source[i - 1].Stroke)
            {
                continue;
            }

            double d = Distance(source[i - 1], source[i]);
            if (accumulated + d >= interval && d > 0)
            {
                double t = Math.Clamp((interval - accumulated) / d, 0, 1);
                (double X, double Y, int Stroke) q = (
                    source[i - 1].X + (t * (source[i].X - source[i - 1].X)),
                    source[i - 1].Y + (t * (source[i].Y - source[i - 1].Y)),
                    source[i].Stroke);
                result.Add((q.X, q.Y));
                source.Insert(i, q);
                accumulated = 0;
            }
            else
            {
                accumulated += d;
            }
        }

        // Erros de arredondamento podem deixar faltando o fim do último segmento percorrido.
        while (result.Count < n)
        {
            result.Add((source[^1].X, source[^1].Y));
        }

        return result;
    }

    private static void Scale(List<(double X, double Y)> points)
    {
        double minX = points.Min(p => p.X);
        double maxX = points.Max(p => p.X);
        double minY = points.Min(p => p.Y);
        double maxY = points.Max(p => p.Y);
        double size = Math.Max(maxX - minX, maxY - minY);
        if (size <= double.Epsilon)
        {
            size = 1;
        }

        for (int i = 0; i < points.Count; i++)
        {
            points[i] = ((points[i].X - minX) / size, (points[i].Y - minY) / size);
        }
    }

    private static void TranslateToCentroid(List<(double X, double Y)> points)
    {
        double cx = points.Average(p => p.X);
        double cy = points.Average(p => p.Y);
        for (int i = 0; i < points.Count; i++)
        {
            points[i] = (points[i].X - cx, points[i].Y - cy);
        }
    }

    // Multiplicar por 32 mantém as fronteiras exatas em ponto flutuante.
    private static int CellIndex(double value) =>
        Math.Clamp((int)Math.Floor(value * CellsPerUnit) + CellsPerUnit, 0, LookupSize - 1);

    private static double[] BuildLookup(CloudPoint[] points)
    {
        var lookup = new double[LookupSize * LookupSize];
        Array.Fill(lookup, double.PositiveInfinity);
        Span<double> xDistances = stackalloc double[LookupSize];
        Span<double> yDistances = stackalloc double[LookupSize];
        foreach (CloudPoint point in points)
        {
            for (int i = 0; i < LookupSize; i++)
            {
                double min = (i - CellsPerUnit) / (double)CellsPerUnit;
                double max = min + (1.0 / CellsPerUnit);
                xDistances[i] = AxisDistanceSquared(point.X, min, max);
                yDistances[i] = AxisDistanceSquared(point.Y, min, max);
            }

            // Distância mínima do ponto ao retângulo da célula. Para qualquer consulta dentro
            // da célula, esse valor é no máximo a distância real ao mesmo ponto do molde.
            for (int x = 0; x < LookupSize; x++)
            {
                double dx = xDistances[x];
                int row = x * LookupSize;
                for (int y = 0; y < LookupSize; y++)
                {
                    double distance = dx + yDistances[y];
                    if (distance < lookup[row + y])
                    {
                        lookup[row + y] = distance;
                    }
                }
            }
        }

        return lookup;
    }

    private static double AxisDistanceSquared(double value, double min, double max)
    {
        double distance = Math.Max(0, Math.Max(min - value, value - max));
        return distance * distance;
    }

    private static double Distance((double X, double Y, int Stroke) a, (double X, double Y, int Stroke) b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
