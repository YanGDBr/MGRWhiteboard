using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>Memória do exercício, refeita a partir das decisões que ainda existem na vizinhança.</summary>
internal sealed class NearbyExamples
{
    private readonly List<(string Label, Bounds Box, int Count, CloudPoint[] Path)> _examples = [];

    public static NearbyExamples? From(RegionSnapshot snapshot)
    {
        if (snapshot.Decisions.IsEmpty)
        {
            return null;
        }

        var examples = new NearbyExamples();
        foreach (SymbolDecision decision in snapshot.Decisions.Where(d => d.Label is [char c] && char.IsLetterOrDigit(c)))
        {
            Stroke[] strokes = [.. snapshot.Strokes.Where(t => decision.StrokeIds.Contains(t.Id)).OrderBy(t => t.StartTimeMs)];
            if (strokes.Length == decision.StrokeIds.Count)
            {
                Bounds box = strokes.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
                examples._examples.Add((decision.Label!, box, strokes.Length, PathOf(strokes)));
            }
        }

        return examples;
    }

    private static CloudPoint[] PathOf(IEnumerable<Stroke> strokes) =>
        PointCloud.OrderedPoints([.. strokes.Select(s => (IReadOnlyList<InkPoint>)s.Points)]);

    public SymbolHypothesis Review(SymbolHypothesis symbol)
    {
        if (symbol.ForcedLabel is not null || symbol.Candidates.IsEmpty || symbol.Candidates[0].IsJunk
            || !symbol.Candidates[0].HasProbability || symbol.Bounds.Height <= 0 || _examples.Count == 0)
        {
            return symbol;
        }

        var points = PathOf(symbol.Strokes.OrderBy(s => s.StartTimeMs));
        string? match = null;
        foreach (var example in _examples)
        {
            if (symbol.Strokes.Length != example.Count || example.Box.Height / symbol.Bounds.Height is < 0.80 or > 1.25
                || example.Box.DistanceTo(symbol.Bounds) > 6 * symbol.Bounds.Height
                || TrajectoryClassifier.Distance(points, example.Path) > 0.09)
            {
                continue;
            }

            if (match is not null && match != example.Label)
            {
                return symbol;
            }

            match = example.Label;
        }

        if (match is null || symbol.BestShape == match)
        {
            return symbol;
        }

        ShapeCandidate top = symbol.Candidates[0];
        if (CaseSizes.IsCaseOnly(top.ShapeClass, match))
        {
            return new SymbolHypothesis(symbol.Strokes, [top with { ShapeClass = match }, .. symbol.Candidates.Skip(1).Where(c => c.ShapeClass != match)]);
        }

        if (top.Probability > 0.75 || !symbol.Candidates.Any(c => c.ShapeClass == match && c.Probability >= 0.12))
        {
            return symbol;
        }

        double sum = symbol.Candidates.Sum(c => c.Probability);
        double weight = sum / symbol.Candidates.Sum(c => c.Probability * (c.ShapeClass == match ? 2.5 : 1));
        return new SymbolHypothesis(symbol.Strokes, [.. symbol.Candidates.Select(c =>
            TrajectoryClassifier.Adjust(c, weight * c.Probability * (c.ShapeClass == match ? 2.5 : 1)))
            .OrderByDescending(c => c.Probability)]);
    }
}
