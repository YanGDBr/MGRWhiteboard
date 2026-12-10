using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Numerics;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>
/// Decide quais traços formam cada símbolo. Gera grupos candidatos de até
/// <see cref="RecognitionOptions.MaxStrokesPerSymbol"/> traços próximos (não precisam ser
/// consecutivos no tempo: o segundo risco do "=" pode vir depois) e escolhe a partição
/// de menor custo em cada componente de proximidade. Decisões manuais de agrupamento são
/// respeitadas como estão.
/// </summary>
public sealed class StrokeGrouper
{
    private const int MaxStrokesPerSearch = 60;
    private const int MaxCandidateGroups = 128;
    private const int MaxPartitionSteps = 8192;

    private readonly ISymbolClassifier _classifier;
    private readonly RecognitionOptions _options;
    private readonly ConcurrentDictionary<string, ImmutableArray<ShapeCandidate>> _cache = new();

    public StrokeGrouper(ISymbolClassifier classifier, RecognitionOptions? options = null)
    {
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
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

        Stroke[] candidates = [.. strokes.Where(s => !fixedStrokes.Contains(s.Id)).OrderBy(s => s.StartTimeMs)];
        double[] sizes = [.. candidates.Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height)).Order()];
        double typical = sizes.Length == 0 ? 0 : sizes[sizes.Length / 2];
        // Ponto de multiplicação: pequeno e isolado. Pequeno mas encostado em outro traço é parte de
        // um símbolo (a farpa curta de uma meia-seta, o pingo de um "i").
        bool IsDot(Stroke s)
        {
            double size = Math.Max(s.Bounds.Width, s.Bounds.Height);
            if (sizes.Length < 2 || size >= _options.DotSizeRatio * typical)
            {
                return false;
            }

            double clearance = Math.Max(size, 0.1 * typical);
            return candidates.All(o => ReferenceEquals(o, s) || PolylineDistance(s, o, clearance) > clearance);
        }
        foreach (Stroke dot in candidates.Where(IsDot))
        {
            result.Add(new SymbolHypothesis([dot], [new ShapeCandidate(ShapeClasses.Dot, 0, false)]));
        }

        Stroke[] free = [.. candidates.Where(s => !IsDot(s))];
        (HashSet<int>[] neighbors, HashSet<int>[] strong) = BuildProximityGraph(free);
        var automatic = new List<SymbolHypothesis>();
        foreach (int[] component in ConnectedComponents(neighbors))
        {
            List<SymbolHypothesis>? partition = component.Length <= MaxStrokesPerSearch
                ? BestPartition(free, component, neighbors, strong, typical)
                : null;
            if (partition is null)
            {
                // Sem uma partição confiável, a hipótese sem candidatos mantém o componente manuscrito.
                automatic.Add(new SymbolHypothesis([.. component.Select(i => free[i])], []));
            }
            else
            {
                automatic.AddRange(partition);
            }
        }

        result.AddRange(automatic.OrderBy(h => h.Strokes[0].StartTimeMs));
        return result;
    }

    internal ImmutableArray<ShapeCandidate> Classify(ImmutableArray<Stroke> strokes)
    {
        ClassifyMany([strokes]);
        return _cache[CacheKey(strokes)];
    }

    /// <summary>Classifica num único lote os grupos ainda fora do cache (o modelo neural é muito mais rápido em lote).</summary>
    internal void ClassifyMany(IEnumerable<ImmutableArray<Stroke>> groups)
    {
        var pending = new List<(string Key, IReadOnlyList<IReadOnlyList<InkPoint>> Ink)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ImmutableArray<Stroke> strokes in groups)
        {
            string key = CacheKey(strokes);
            if (!_cache.ContainsKey(key) && seen.Add(key))
            {
                pending.Add((key, [.. strokes.OrderBy(s => s.StartTimeMs).Select(s => (IReadOnlyList<InkPoint>)s.Points)]));
            }
        }

        if (pending.Count == 0)
        {
            return;
        }

        IReadOnlyList<ImmutableArray<ShapeCandidate>> results = _classifier.ClassifyBatch([.. pending.Select(p => p.Ink)]);
        for (int i = 0; i < pending.Count; i++)
        {
            _cache[pending[i].Key] = results[i];
        }
    }

    private static string CacheKey(ImmutableArray<Stroke> strokes) =>
        string.Join('|', strokes.Select(s => $"{s.Id.Value:N}:{s.Version}").Order(StringComparer.Ordinal));

    private List<SymbolHypothesis>? BestPartition(Stroke[] strokes, int[] component, HashSet<int>[] neighbors, HashSet<int>[] strong, double typical)
    {
        if (component.Length == 1)
        {
            Stroke stroke = strokes[component[0]];
            return [new SymbolHypothesis([stroke], Classify([stroke]))];
        }

        // Limita tanto os grupos a classificar quanto as transições da busca combinatória.
        ulong[] groups = [.. CandidateGroups(component, neighbors).Take(MaxCandidateGroups + 1)];
        if (groups.Length > MaxCandidateGroups)
        {
            return null;
        }

        ILookup<int, ulong> groupsStartingAt = groups.ToLookup(mask => BitOperations.TrailingZeroCount(mask));
        ClassifyMany(groups.Select(Members));

        ImmutableArray<Stroke> Members(ulong group)
        {
            var members = ImmutableArray.CreateBuilder<Stroke>(BitOperations.PopCount(group));
            for (ulong rest = group; rest != 0; rest &= rest - 1)
            {
                members.Add(strokes[component[BitOperations.TrailingZeroCount(rest)]]);
            }

            return members.MoveToImmutable();
        }

        var hypotheses = new Dictionary<ulong, (SymbolHypothesis Hypothesis, double Cost)>();

        double CostOfGroup(ulong group)
        {
            if (!hypotheses.TryGetValue(group, out var entry))
            {
                var members = ImmutableArray.CreateBuilder<Stroke>(BitOperations.PopCount(group));
                for (ulong rest = group; rest != 0; rest &= rest - 1)
                {
                    members.Add(strokes[component[BitOperations.TrailingZeroCount(rest)]]);
                }

                ImmutableArray<Stroke> ink = members.MoveToImmutable();
                var hypothesis = new SymbolHypothesis(ink, Classify(ink));

                // Grupo que só se forma pela folga maior: vale só se for lido como um símbolo ensinado pela pessoa
                // e tiver o tamanho de um símbolo (não o de uma barra de fração com o que está embaixo).
                // Também vale um π ou Δ que o modelo lê com bastante certeza (as partes deles ficam soltas).
                bool personalOnly = ink.Length >= 2 && !Connected(group, component, strong);
                ShapeCandidate best = hypothesis.Candidates.FirstOrDefault(c => !c.IsJunk);
                bool taught = best.FromPersonalTemplate;
                bool multiPart = best.ShapeClass is { } label && _options.MultiPartSymbols.Contains(label)
                    && best.HasProbability && best.Probability >= _options.MultiPartProbability;
                bool accepted = !personalOnly || (
                    (taught || multiPart)
                    && Math.Max(hypothesis.Bounds.Width, hypothesis.Bounds.Height) <= _options.PersonalGroupMaxSize * typical
                    && !BarServesAFraction(ink, strokes, typical));
                entry = (hypothesis, accepted ? GroupCost(hypothesis) : double.PositiveInfinity);
                hypotheses.Add(group, entry);
            }

            return entry.Cost;
        }

        // Programação dinâmica sobre o conjunto de traços já cobertos: sempre cobre o primeiro
        // traço ainda livre com um dos grupos que o contêm.
        var memo = new Dictionary<ulong, (double Cost, ulong Group)>();
        ulong all = (1UL << component.Length) - 1;
        int remainingSteps = MaxPartitionSteps;

        double Solve(ulong covered)
        {
            if (covered == all)
            {
                return 0;
            }

            if (memo.TryGetValue(covered, out var cached))
            {
                return cached.Cost;
            }

            int first = BitOperations.TrailingZeroCount(~covered);
            double bestCost = double.PositiveInfinity;
            ulong bestGroup = 0;
            foreach (ulong group in groupsStartingAt[first])
            {
                if (--remainingSteps < 0)
                {
                    return double.PositiveInfinity;
                }

                if ((group & covered) != 0)
                {
                    continue;
                }

                double remainder = Solve(covered | group);
                if (remainingSteps < 0)
                {
                    return double.PositiveInfinity;
                }

                double cost = CostOfGroup(group) + remainder;
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestGroup = group;
                }
            }

            memo[covered] = (bestCost, bestGroup);
            return bestCost;
        }

        if (double.IsPositiveInfinity(Solve(0)))
        {
            return null;
        }

        var result = new List<SymbolHypothesis>();
        ulong state = 0;
        while (state != all)
        {
            ulong group = memo[state].Group;
            result.Add(hypotheses[group].Hypothesis);
            state |= group;
        }

        return result;
    }

    /// <summary>Verdadeiro se algum segmento de um traço cruza algum segmento do outro.</summary>
    internal static bool Cross(Stroke a, Stroke b)
    {
        if (!a.Bounds.Intersects(b.Bounds))
        {
            return false;
        }

        for (int i = 1; i < a.Points.Length; i++)
        {
            for (int j = 1; j < b.Points.Length; j++)
            {
                if (SegmentsIntersect(a.Points[i - 1], a.Points[i], b.Points[j - 1], b.Points[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Distância entre polilinhas, com saída antecipada ao atingir a tolerância.</summary>
    internal static double PolylineDistance(Stroke a, Stroke b, double goodEnough)
    {
        if (a.Bounds.Intersects(b.Bounds))
        {
            for (int i = 1; i < a.Points.Length; i++)
            {
                for (int j = 1; j < b.Points.Length; j++)
                {
                    if (SegmentsIntersect(a.Points[i - 1], a.Points[i], b.Points[j - 1], b.Points[j]))
                    {
                        return 0;
                    }
                }
            }
        }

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

    /// <summary>
    /// Os traços se cruzam num ponto longe das pontas dos dois (entre 8% e 92% do comprimento de cada um).
    /// </summary>
    internal static bool CrossThroughMiddle(Stroke a, Stroke b)
    {
        if (!a.Bounds.Intersects(b.Bounds))
        {
            return false;
        }

        double[] alongA = CumulativeLengths(a.Points);
        double[] alongB = CumulativeLengths(b.Points);
        for (int i = 1; i < a.Points.Length; i++)
        {
            for (int j = 1; j < b.Points.Length; j++)
            {
                if (IntersectionParameters(a.Points[i - 1], a.Points[i], b.Points[j - 1], b.Points[j]) is { } t
                    && Inside(alongA, i, t.OnFirst) && Inside(alongB, j, t.OnSecond))
                {
                    return true;
                }
            }
        }

        return false;

        static bool Inside(double[] along, int segment, double t)
        {
            double total = along[^1];
            double position = along[segment - 1] + (t * (along[segment] - along[segment - 1]));
            return total > 0 && position >= MiddleMargin * total && position <= (1 - MiddleMargin) * total;
        }
    }

    private const double MiddleMargin = 0.08;

    private static double[] CumulativeLengths(ImmutableArray<InkPoint> points)
    {
        var along = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
        {
            along[i] = along[i - 1] + Math.Sqrt(SquaredDistance(points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y));
        }

        return along;
    }

    /// <summary>Posição do cruzamento em cada segmento (0 a 1), ou nulo se não se cruzam (paralelos não contam).</summary>
    private static (double OnFirst, double OnSecond)? IntersectionParameters(InkPoint a, InkPoint b, InkPoint c, InkPoint d)
    {
        double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
        double denominator = (rx * sy) - (ry * sx);
        if (Math.Abs(denominator) < 1e-12)
        {
            return null;
        }

        double t = (((c.X - a.X) * sy) - ((c.Y - a.Y) * sx)) / denominator;
        double u = (((c.X - a.X) * ry) - ((c.Y - a.Y) * rx)) / denominator;
        return t is >= 0 and <= 1 && u is >= 0 and <= 1 ? (t, u) : null;
    }

    private static bool SegmentsIntersect(InkPoint a, InkPoint b, InkPoint c, InkPoint d)
    {
        // A sobreposição das projeções também distingue segmentos colineares separados.
        return Math.Max(a.X, b.X) >= Math.Min(c.X, d.X) && Math.Max(c.X, d.X) >= Math.Min(a.X, b.X)
            && Math.Max(a.Y, b.Y) >= Math.Min(c.Y, d.Y) && Math.Max(c.Y, d.Y) >= Math.Min(a.Y, b.Y)
            && OppositeOrZero(Cross(a, b, c), Cross(a, b, d))
            && OppositeOrZero(Cross(c, d, a), Cross(c, d, b));
    }

    private static bool OppositeOrZero(double a, double b) => (a <= 0 && b >= 0) || (a >= 0 && b <= 0);

    private static double Cross(InkPoint a, InkPoint b, InkPoint c) =>
        ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));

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
        ImmutableArray<Stroke> members = hypothesis.Strokes;
        bool allCross = members.Length >= 2 && members.All(a => members.Any(b => !ReferenceEquals(a, b) && Cross(a, b)));
        if (!hypothesis.Candidates.IsEmpty && hypothesis.Candidates[0].HasProbability)
        {
            // Com o modelo neural, só vale o cruzamento pelo meio dos traços (x, +, 7 cortado, t): dois
            // traços que só se encostam pela ponta ("1" e "−") não ganham o desconto.
            allCross = members.Length >= 2 && members.All(a => members.Any(b => !ReferenceEquals(a, b) && CrossThroughMiddle(a, b)));
            // Modelo neural: −log da melhor leitura que não é lixo. Um grupo que junta símbolos diferentes
            // tende a ser lido como lixo e fica caro. Partes soltas de um símbolo cruzado ("+" em "−" e "1",
            // "7" cortado em "1" e "−") podem ter leituras boas sozinhas; o desconto por cruzamento evita isso.
            double best = hypothesis.Candidates.Where(c => !c.IsJunk).Select(c => c.Probability).DefaultIfEmpty(0).Max();
            double neural = -Math.Log(Math.Max(best, 1e-6)) + _options.NeuralSymbolPenalty;
            string? reading = hypothesis.BestShape;
            if (members.Length >= 2 && reading is not null
                && (ShapeMeanings.ShapeOf(reading) ?? reading) is ShapeClasses.HorizontalLine or ShapeClasses.HarpoonRight or ShapeClasses.HarpoonLeft)
            {
                neural += _options.NeuralSingleStrokePenalty;
            }

            // Sem desconto quando o grupo é lido como rabisco: duas leituras fortes não viram um grupo de lixo.
            return allCross && !hypothesis.Candidates[0].IsJunk ? neural - _options.NeuralCrossingBonus : neural;
        }

        // Leituras muito ruins custam o mesmo que o limite, para não decidirem o agrupamento sozinhas.
        double distance = Math.Min(hypothesis.BestDistance, _options.AcceptDistance * 3);
        double cost = distance + _options.SymbolPenalty;
        return allCross ? cost - _options.CrossingBonus : cost;
    }

    /// <summary>
    /// Um traço horizontal do grupo tem, do outro lado, um traço que não é do grupo, logo acima ou logo abaixo
    /// dele: é a barra de uma fração ("1/2", "3/4"), não a barra de um π com as pernas embaixo.
    /// </summary>
    private static bool BarServesAFraction(ImmutableArray<Stroke> group, Stroke[] all, double typical)
    {
        foreach (Stroke bar in group.Where(s => s.Bounds.Width >= 2.5 * Math.Max(s.Bounds.Height, 1e-9)))
        {
            Bounds b = bar.Bounds;
            Stroke[] rest = [.. group.Where(s => !ReferenceEquals(s, bar))];
            bool restBelow = rest.Average(s => s.Bounds.CenterY) > b.CenterY;
            foreach (Stroke other in all)
            {
                if (group.Contains(other))
                {
                    continue;
                }

                // Outra barra do outro lado (a de uma fração, embaixo do Δ de "Δs/Δt") não é numerador.
                Bounds o = other.Bounds;
                if (o.Width >= 2.5 * Math.Max(o.Height, 1e-9))
                {
                    continue;
                }

                double overlap = Math.Min(o.Right, b.Right) - Math.Max(o.Left, b.Left);
                double gap = restBelow ? b.Top - o.Bottom : o.Top - b.Bottom;
                if (overlap >= 0.3 * Math.Max(o.Width, 1e-9) && gap >= -0.1 * typical && gap <= typical)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Os traços do grupo se ligam só pelas ligações fortes (encostam ou estão bem perto e seguidos).</summary>
    private static bool Connected(ulong group, int[] component, HashSet<int>[] strong)
    {
        int first = BitOperations.TrailingZeroCount(group);
        ulong reached = 1UL << first;
        var pending = new Stack<int>([first]);
        while (pending.Count > 0)
        {
            int local = pending.Pop();
            for (ulong rest = group & ~reached; rest != 0; rest &= rest - 1)
            {
                int other = BitOperations.TrailingZeroCount(rest);
                if (strong[component[local]].Contains(component[other]))
                {
                    reached |= 1UL << other;
                    pending.Push(other);
                }
            }
        }

        return reached == group;
    }

    /// <summary>
    /// Vizinhos de cada traço para formar símbolos: todos (inclusive a folga maior, que depende do perfil) e
    /// só os fortes (traços que se encostam ou que vêm um logo depois do outro bem perto).
    /// </summary>
    private (HashSet<int>[] All, HashSet<int>[] Strong) BuildProximityGraph(Stroke[] strokes)
    {
        HashSet<int>[] neighbors = [.. strokes.Select(_ => new HashSet<int>())];
        HashSet<int>[] strong = [.. strokes.Select(_ => new HashSet<int>())];
        if (_options.MaxStrokesPerSymbol < 2)
        {
            return (neighbors, strong);
        }

        void Link(int a, int b, bool isStrong)
        {
            neighbors[a].Add(b);
            neighbors[b].Add(a);
            if (isStrong)
            {
                strong[a].Add(b);
                strong[b].Add(a);
            }
        }

        for (int a = 0; a < strokes.Length; a++)
        {
            for (int b = a + 1; b < strokes.Length; b++)
            {
                // Traços do mesmo símbolo se tocam ou se cruzam (x, +, 4, setas). Símbolos formados
                // por traços separados, como "=" e "⇌", são combinados depois pelo analisador espacial.
                Bounds ba = strokes[a].Bounds;
                Bounds bb = strokes[b].Bounds;
                double size = Math.Max(Math.Max(ba.Width, ba.Height), Math.Max(bb.Width, bb.Height));
                double tolerance = _options.GroupingTolerance * size;
                if (ba.DistanceTo(bb) <= tolerance && PolylineDistance(strokes[a], strokes[b], tolerance) <= tolerance)
                {
                    Link(a, b, isStrong: true);
                }
            }
        }

        // Traços seguidos no tempo e perto um do outro: as partes soltas de um símbolo (π de três traços)
        // passam a ser tentadas juntas. Bem perto vale para todos; com a folga maior, só se o grupo for lido
        // como um símbolo ensinado em Minha caligrafia (decidido na escolha da partição).
        // A folga maior também liga um traço ao de dois antes: no "%" feito barra, círculo, círculo, os dois
        // círculos pequenos ficam longe um do outro para o tamanho deles, mas perto da barra.
        int[] order = [.. Enumerable.Range(0, strokes.Length).OrderBy(i => strokes[i].StartTimeMs)];
        for (int n = 1; n < order.Length; n++)
        {
            for (int back = 1; back <= 2 && n - back >= 0; back++)
            {
                int a = order[n - back], b = order[n];
                Bounds ba = strokes[a].Bounds;
                Bounds bb = strokes[b].Bounds;
                double size = Math.Max(Math.Max(ba.Width, ba.Height), Math.Max(bb.Width, bb.Height));
                double gap = ba.DistanceTo(bb);
                if (back == 1 && _options.SequentialGroupingGap > 0 && gap <= _options.SequentialGroupingGap * size)
                {
                    Link(a, b, isStrong: true);
                }
                else if (_options.PersonalGroupingGap > 0 && gap <= _options.PersonalGroupingGap * size)
                {
                    Link(a, b, isStrong: false);
                }
            }
        }

        return (neighbors, strong);
    }

    private static IEnumerable<int[]> ConnectedComponents(HashSet<int>[] neighbors)
    {
        var visited = new bool[neighbors.Length];
        for (int i = 0; i < neighbors.Length; i++)
        {
            if (visited[i])
            {
                continue;
            }

            var component = new List<int> { i };
            visited[i] = true;
            for (int head = 0; head < component.Count; head++)
            {
                foreach (int neighbor in neighbors[component[head]])
                {
                    if (!visited[neighbor])
                    {
                        visited[neighbor] = true;
                        component.Add(neighbor);
                    }
                }
            }

            component.Sort();
            yield return [.. component];
        }
    }

    /// <summary>Gera grupos conectados de até três traços, em máscaras locais ao componente.</summary>
    private IEnumerable<ulong> CandidateGroups(int[] component, HashSet<int>[] neighbors)
    {
        for (int i = 0; i < component.Length; i++)
        {
            ulong first = 1UL << i;
            yield return first;
            HashSet<int> nearFirst = neighbors[component[i]];
            for (int j = i + 1; j < component.Length; j++)
            {
                if (!nearFirst.Contains(component[j]))
                {
                    continue;
                }

                ulong pair = first | (1UL << j);
                yield return pair;
                if (_options.MaxStrokesPerSymbol < 3)
                {
                    continue;
                }

                HashSet<int> nearSecond = neighbors[component[j]];
                for (int k = j + 1; k < component.Length; k++)
                {
                    if (nearFirst.Contains(component[k]) || nearSecond.Contains(component[k]))
                    {
                        yield return pair | (1UL << k);
                    }
                }
            }

            if (_options.MaxStrokesPerSymbol < 3)
            {
                continue;
            }

            // Trios em que i só é vizinho do terceiro traço (ex.: i–k–j ligados por k).
            for (int j = i + 1; j < component.Length; j++)
            {
                if (nearFirst.Contains(component[j]))
                {
                    continue;
                }

                HashSet<int> nearSecond = neighbors[component[j]];
                for (int k = j + 1; k < component.Length; k++)
                {
                    if (nearFirst.Contains(component[k]) && nearSecond.Contains(component[k]))
                    {
                        yield return first | (1UL << j) | (1UL << k);
                    }
                }
            }
        }
    }
}
