using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>Compara a trajetória pessoal na ordem da escrita, sem alterar os exemplos ou a rede.</summary>
public sealed class TrajectoryClassifier : ISymbolClassifier
{
    private readonly ISymbolClassifier _original;
    private readonly Dictionary<(string Label, int Count), Example[]> _examples;

    private sealed record Example(CloudPoint[] Points, bool Recent);

    internal ISymbolClassifier Original => _original;

    // O sinal favorece a segunda leitura. Comparar apenas desenhos rivais sobre os mesmos traços.
    internal double Preference(string first, string second, IReadOnlyList<IReadOnlyList<InkPoint>> ink)
    {
        if (first == second || !ink.Any(s => s.Count > 0))
        {
            return 0;
        }

        var a = _examples.GetValueOrDefault((first, ink.Count));
        var b = _examples.GetValueOrDefault((second, ink.Count));
        bool differentCounts = a is null || b is null;
        if (differentCounts)
        {
            // Se uma classe foi sempre escrita com outro número de traços, só aceitar
            // contraste forte e repetido. Nunca tratar ausência de exemplos como evidência.
            a ??= [.. _examples.Where(kv => kv.Key.Label == first).SelectMany(kv => kv.Value)];
            b ??= [.. _examples.Where(kv => kv.Key.Label == second).SelectMany(kv => kv.Value)];
            if (a.Length < 3 || b.Length < 3 || !_examples.ContainsKey((first, ink.Count)) && !_examples.ContainsKey((second, ink.Count)))
            {
                return 0;
            }
        }

        var points = PointCloud.OrderedPoints(ink);
        double left = Cost(points, a!), right = Cost(points, b!);
        if (differentCounts && (Math.Min(left, right) > 0.11 || Math.Max(left, right) < 0.25))
        {
            return 0;
        }
        // Um exemplo distante ou duas trajetórias indistinguíveis não dão um voto pessoal.
        return Math.Min(left, right) > 0.14 || Math.Abs(left - right) < 0.025
            ? 0 : Math.Clamp((left - right) / 0.10, -1, 1);
    }

    private static double Cost(CloudPoint[] points, Example[] examples)
    {
        double[] distances = [.. examples.Select(e => Distance(points, e.Points) * (e.Recent ? 0.8 : 1)).Order().Take(3)];
        return (distances[0] + distances.Average()) / 2;
    }

    public TrajectoryClassifier(ISymbolClassifier original, HandwritingProfile profile, DateTimeOffset? sessionStart = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _original = original ?? throw new ArgumentNullException(nameof(original));
        _examples = profile.Samples.Where(s => s.Strokes.Any(t => !t.IsEmpty))
            .GroupBy(s => (NeuralShapeClassifier.LabelOf(s.ShapeClass), s.Strokes.Length))
            .ToDictionary(g => g.Key, g => g.Select(s => new Example(
                PointCloud.OrderedPoints([.. s.Strokes.Select(t => (IReadOnlyList<InkPoint>)t)]),
                s.Source == SampleSource.Correction && s.CreatedAt >= sessionStart)).ToArray());
    }

    public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings)
    {
        ArgumentNullException.ThrowIfNull(drawings);
        var original = _original.ClassifyBatch(drawings);
        return [.. original.Select((read, i) => Refine(read, drawings[i]))];
    }

    private ImmutableArray<ShapeCandidate> Refine(ImmutableArray<ShapeCandidate> read, IReadOnlyList<IReadOnlyList<InkPoint>> ink)
    {
        // Só desempata leituras plausíveis com exemplos para os dois lados da confusão.
        if (read.Length < 2 || read[0].IsJunk || !read[0].HasProbability || read[0].Probability > 0.94
            || !_examples.ContainsKey((read[0].ShapeClass, ink.Count)))
        {
            return read;
        }

        ShapeCandidate[] choices = [.. read.Take(4).Where(c => !c.IsJunk && c.Probability >= 0.035
            && _examples.ContainsKey((c.ShapeClass, ink.Count)))];
        if (choices.Length < 2 || !ink.Any(s => s.Count > 0))
        {
            return read;
        }

        CloudPoint[] points = PointCloud.OrderedPoints(ink);
        var costs = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (ShapeCandidate c in choices)
        {
            // O exemplo mais próximo e a vizinhança precisam concordar. Corrigir agora pesa um pouco mais.
            costs[c.ShapeClass] = Cost(points, _examples[(c.ShapeClass, ink.Count)]);
        }

        double best = costs.Values.Min();
        if (best > 0.18)
        {
            return read;
        }

        double Weight(ShapeCandidate c) => c.Probability * Math.Exp(-Math.Min(1.6, 10 * (costs[c.ShapeClass] - best)));
        double scale = choices.Sum(c => c.Probability) / choices.Sum(Weight);
        return [.. read.Select(c => costs.ContainsKey(c.ShapeClass) ? Adjust(c, Weight(c) * scale) : c)
            .OrderByDescending(c => c.Probability)];
    }

    internal static ShapeCandidate Adjust(ShapeCandidate c, double probability) =>
        c with { Probability = probability, Distance = -Math.Log(Math.Max(probability, 1e-12)) };

    // DTW com janela curta. O início, o fim e a direção do movimento importam mesmo em desenhos de contorno igual.
    internal static double Distance(CloudPoint[] a, CloudPoint[] b)
    {
        Span<double> previous = stackalloc double[PointCloud.SampleCount + 1];
        Span<double> current = stackalloc double[PointCloud.SampleCount + 1];
        previous.Fill(double.PositiveInfinity);
        previous[0] = 0;
        for (int i = 1; i <= a.Length; i++)
        {
            current.Fill(double.PositiveInfinity);
            for (int j = Math.Max(1, i - 4); j <= Math.Min(b.Length, i + 4); j++)
            {
                double dx = a[i - 1].X - b[j - 1].X, dy = a[i - 1].Y - b[j - 1].Y;
                current[j] = (dx * dx) + (dy * dy) + Math.Min(previous[j - 1], Math.Min(previous[j], current[j - 1]));
            }

            current.CopyTo(previous);
        }

        return Math.Sqrt(previous[b.Length] / a.Length);
    }
}
