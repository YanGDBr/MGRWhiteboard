using System.Collections.Concurrent;
using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>
/// Decide quais traços formam cada símbolo. Gera grupos candidatos de até
/// <see cref="RecognitionOptions.MaxStrokesPerSymbol"/> traços próximos (não precisam ser
/// consecutivos no tempo: o segundo risco do "=" pode vir depois) e escolhe a partição
/// de menor custo. Decisões manuais de agrupamento são respeitadas como estão.
/// </summary>
public sealed class StrokeGrouper
{
    private const int MaxStrokesPerSearch = 60;

    private readonly ShapeRecognizer _recognizer;
    private readonly RecognitionOptions _options;
    private readonly ConcurrentDictionary<string, ImmutableArray<ShapeCandidate>> _cache = new();

    public StrokeGrouper(ShapeRecognizer recognizer, RecognitionOptions? options = null)
    {
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _options = options ?? RecognitionOptions.Default;
    }

    /// <summary>Agrupa os traços em símbolos. Traços marcados para ficar manuscritos não entram.</summary>
    public IReadOnlyList<SymbolHypothesis> Group(IReadOnlyList<Stroke> strokes, IReadOnlyList<SymbolDecision> decisions)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        ArgumentNullException.ThrowIfNull(decisions);

        var byId = strokes.ToDictionary(s => s.Id);
        var result = new List<SymbolHypothesis>();
        var fixedStrokes = new HashSet<StrokeId>();

        foreach (SymbolDecision decision in decisions)
        {
            ImmutableArray<Stroke> members = [.. decision.StrokeIds.Where(byId.ContainsKey).Select(id => byId[id])];
            fixedStrokes.UnionWith(decision.StrokeIds);
            if (decision.Kind == SymbolDecisionKind.KeepInk || members.IsEmpty)
            {
                continue;
            }

            result.Add(new SymbolHypothesis(members, Classify(members), decision.Kind == SymbolDecisionKind.Label ? decision.Label : null));
        }

        Stroke[] free = [.. strokes.Where(s => !fixedStrokes.Contains(s.Id))];
        if (free.Length > MaxStrokesPerSearch)
        {
            // Região grande demais para a busca exata: cada traço vira um símbolo.
            result.AddRange(free.Select(s => new SymbolHypothesis([s], Classify([s]))));
            return result;
        }

        result.AddRange(BestPartition(free));
        return result;
    }

    internal ImmutableArray<ShapeCandidate> Classify(ImmutableArray<Stroke> strokes)
    {
        string key = string.Join('|', strokes.Select(s => $"{s.Id.Value:N}:{s.Version}").Order(StringComparer.Ordinal));
        return _cache.GetOrAdd(key, _ =>
        {
            IReadOnlyList<IReadOnlyList<InkPoint>> ink = [.. strokes.OrderBy(s => s.StartTimeMs).Select(s => (IReadOnlyList<InkPoint>)s.Points)];
            return _recognizer.Classify(PointCloud.FromStrokes(ink));
        });
    }

    private List<SymbolHypothesis> BestPartition(Stroke[] strokes)
    {
        if (strokes.Length == 0)
        {
            return [];
        }

        Array.Sort(strokes, (a, b) => a.StartTimeMs.CompareTo(b.StartTimeMs));
        List<int[]>[] groupsStartingAt = CandidateGroups(strokes);
        var hypotheses = new Dictionary<string, SymbolHypothesis>();

        SymbolHypothesis Hypothesis(int[] group)
        {
            string key = string.Join(',', group);
            if (!hypotheses.TryGetValue(key, out SymbolHypothesis? h))
            {
                ImmutableArray<Stroke> members = [.. group.Select(i => strokes[i])];
                h = new SymbolHypothesis(members, Classify(members));
                hypotheses[key] = h;
            }

            return h;
        }

        // Programação dinâmica sobre o conjunto de traços já cobertos: sempre cobre o primeiro
        // traço ainda livre com um dos grupos que o contêm.
        var memo = new Dictionary<ulong, (double Cost, int[]? Group)>();
        ulong all = strokes.Length == 64 ? ulong.MaxValue : (1UL << strokes.Length) - 1;

        double Solve(ulong covered)
        {
            if (covered == all)
            {
                return 0;
            }

            if (memo.TryGetValue(covered, out (double Cost, int[]? Group) cached))
            {
                return cached.Cost;
            }

            int first = System.Numerics.BitOperations.TrailingZeroCount(~covered);
            double bestCost = double.PositiveInfinity;
            int[]? bestGroup = null;
            foreach (int[] group in groupsStartingAt[first])
            {
                ulong mask = group.Aggregate(0UL, (m, i) => m | (1UL << i));
                if ((mask & covered) != 0)
                {
                    continue;
                }

                double cost = GroupCost(Hypothesis(group)) + Solve(covered | mask);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestGroup = group;
                }
            }

            memo[covered] = (bestCost, bestGroup);
            return bestCost;
        }

        Solve(0);

        var result = new List<SymbolHypothesis>();
        ulong state = 0;
        while (state != all)
        {
            int[] group = memo[state].Group!;
            result.Add(Hypothesis(group));
            state |= group.Aggregate(0UL, (m, i) => m | (1UL << i));
        }

        return result;
    }

    /// <summary>Menor distância entre os dois traços (pontos de um contra segmentos do outro), com saída antecipada.</summary>
    internal static double PolylineDistance(Stroke a, Stroke b, double goodEnough)
    {
        double best = double.PositiveInfinity;
        foreach ((Stroke from, Stroke to) in new[] { (a, b), (b, a) })
        {
            foreach (InkPoint p in from.Points)
            {
                if (to.Points.Length == 1)
                {
                    best = Math.Min(best, Math.Sqrt(SquaredDistance(p.X, p.Y, to.Points[0].X, to.Points[0].Y)));
                }

                for (int i = 1; i < to.Points.Length; i++)
                {
                    best = Math.Min(best, PointToSegment(p, to.Points[i - 1], to.Points[i]));
                    if (best <= goodEnough)
                    {
                        return best;
                    }
                }
            }
        }

        return best;
    }

    private static double PointToSegment(InkPoint p, InkPoint a, InkPoint b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared <= double.Epsilon ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / lengthSquared, 0, 1);
        return Math.Sqrt(SquaredDistance(p.X, p.Y, a.X + (t * dx), a.Y + (t * dy)));
    }

    private static double SquaredDistance(double x1, double y1, double x2, double y2) =>
        ((x1 - x2) * (x1 - x2)) + ((y1 - y2) * (y1 - y2));

    private double GroupCost(SymbolHypothesis hypothesis)
    {
        // Leituras muito ruins custam o mesmo que o limite, para não decidirem o agrupamento sozinhas.
        double distance = Math.Min(hypothesis.BestDistance, _options.AcceptDistance * 3);
        return distance + _options.SymbolPenalty;
    }

    /// <summary>
    /// Para cada traço i, os grupos cujo menor índice é i, formados por traços próximos entre si.
    /// O grupo de um traço só sempre existe.
    /// </summary>
    private List<int[]>[] CandidateGroups(Stroke[] strokes)
    {
        int n = strokes.Length;
        var near = new bool[n, n];
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                // Traços do mesmo símbolo se tocam ou se cruzam (x, +, 4, setas). Símbolos formados
                // por traços separados, como "=" e "⇌", são combinados depois pelo analisador espacial.
                Bounds ba = strokes[a].Bounds;
                Bounds bb = strokes[b].Bounds;
                double size = Math.Max(Math.Max(ba.Width, ba.Height), Math.Max(bb.Width, bb.Height));
                double tolerance = _options.GroupingTolerance * size;
                near[a, b] = near[b, a] = ba.DistanceTo(bb) <= tolerance
                    && PolylineDistance(strokes[a], strokes[b], tolerance) <= tolerance;
            }
        }

        var groups = new List<int[]>[n];
        for (int i = 0; i < n; i++)
        {
            groups[i] = [[i]];
            if (_options.MaxStrokesPerSymbol < 2)
            {
                continue;
            }

            for (int j = i + 1; j < n; j++)
            {
                if (!near[i, j])
                {
                    continue;
                }

                groups[i].Add([i, j]);
                if (_options.MaxStrokesPerSymbol < 3)
                {
                    continue;
                }

                for (int k = j + 1; k < n; k++)
                {
                    if (near[i, k] || near[j, k])
                    {
                        groups[i].Add([i, j, k]);
                    }
                }
            }

            // Trios em que i só é vizinho do terceiro traço (ex.: i–k–j ligados por k).
            for (int j = i + 1; j < n; j++)
            {
                for (int k = j + 1; k < n; k++)
                {
                    if (!near[i, j] && near[i, k] && near[j, k] && _options.MaxStrokesPerSymbol >= 3)
                    {
                        groups[i].Add([i, j, k]);
                    }
                }
            }
        }

        return groups;
    }
}
