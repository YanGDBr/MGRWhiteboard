using MGR.Core.Geometry;

namespace MGR.Recognition.Shapes;

/// <summary>Ponto da nuvem normalizada do $Q, com coordenadas reais e inteiras.</summary>
internal readonly record struct CloudPoint(double X, double Y, int IntX, int IntY);

/// <summary>
/// Desenho normalizado para o reconhecedor $Q (Vatavu, Anthony e Wobbrock, 2018):
/// reamostrado em <see cref="SampleCount"/> pontos, escalado de forma uniforme, centrado na
/// origem e acompanhado da tabela de vizinhos mais próximos usada nos limites inferiores.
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

    private const int MaxIntCoordinate = 1024;
    private const int LookupSize = 64;
    private const int LookupScale = MaxIntCoordinate / LookupSize;

    private PointCloud(CloudPoint[] points, int[,] lookup, int strokeCount)
    {
        Points = points;
        Lookup = lookup;
        StrokeCount = strokeCount;
    }

    public int StrokeCount { get; }

    internal CloudPoint[] Points { get; }

    internal int[,] Lookup { get; }

    /// <summary>Normaliza um desenho de um ou mais traços.</summary>
    public static PointCloud FromStrokes(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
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

        CloudPoint[] points = [.. sampled.Select(p => new CloudPoint(p.X, p.Y, ToInt(p.X), ToInt(p.Y)))];
        return new PointCloud(points, BuildLookup(points), strokes.Count);
    }

    internal int NearestIndex(CloudPoint p) =>
        Lookup[Math.Clamp(p.IntX / LookupScale, 0, LookupSize - 1), Math.Clamp(p.IntY / LookupScale, 0, LookupSize - 1)];

    internal static double SquaredDistance(CloudPoint a, CloudPoint b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return (dx * dx) + (dy * dy);
    }

    private static List<(double X, double Y)> Resample(List<(double X, double Y, int Stroke)> points, int n)
    {
        double pathLength = 0;
        for (int i = 1; i < points.Count; i++)
        {
            if (points[i].Stroke == points[i - 1].Stroke)
            {
                pathLength += Distance(points[i - 1], points[i]);
            }
        }

        // Desenho sem comprimento (um ponto ou pontos repetidos): todos os pontos no mesmo lugar.
        if (pathLength <= double.Epsilon)
        {
            return [.. Enumerable.Repeat((points[0].X, points[0].Y), n)];
        }

        double interval = pathLength / (n - 1);
        double accumulated = 0;
        var source = new List<(double X, double Y, int Stroke)>(points);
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

        // Erros de arredondamento podem deixar faltando o último ponto.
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

    private static int ToInt(double value) =>
        Math.Clamp((int)Math.Round((value + 1.0) / 2.0 * (MaxIntCoordinate - 1)), 0, MaxIntCoordinate - 1);

    private static int[,] BuildLookup(CloudPoint[] points)
    {
        int[,] lookup = new int[LookupSize, LookupSize];
        for (int i = 0; i < LookupSize; i++)
        {
            for (int j = 0; j < LookupSize; j++)
            {
                int best = 0;
                double bestDistance = double.PositiveInfinity;
                for (int k = 0; k < points.Length; k++)
                {
                    double dx = points[k].IntX - (i * LookupScale);
                    double dy = points[k].IntY - (j * LookupScale);
                    double d = (dx * dx) + (dy * dy);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = k;
                    }
                }

                lookup[i, j] = best;
            }
        }

        return lookup;
    }

    private static double Distance((double X, double Y, int Stroke) a, (double X, double Y, int Stroke) b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
