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
    private const int MaxCandidateGroups = 4096;
    private const int MaxPartitionSteps = 1 << 18;
    private const int MaxCoverStates = 4000;

    /// <summary>
    /// Leituras guardadas antes de esvaziar o cache: cada versão de cada traço cria chaves novas, e sem limite a memória
    /// crescia enquanto a lousa ficasse aberta. Sobra para reler as fórmulas em edição.
    /// </summary>
    internal const int MaxCachedReadings = 4000;

    private readonly ISymbolClassifier _classifier;
    private readonly RecognitionOptions _options;
    private readonly ConcurrentDictionary<string, ImmutableArray<ShapeCandidate>> _cache = new();

    public StrokeGrouper(ISymbolClassifier classifier, RecognitionOptions? options = null)
    {
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
        _options = options ?? RecognitionOptions.Default;
    }

    /// <summary>Agrupa os traços em símbolos. Traços marcados para ficar manuscritos não entram.</summary>
    public IReadOnlyList<SymbolHypothesis> Group(IReadOnlyList<Stroke> strokes, IReadOnlyList<SymbolDecision> decisions) =>
        Alternatives(strokes, decisions, 1)[0].Symbols;

    /// <summary>
    /// As melhores formas de juntar os traços, da mais barata para a mais cara (R22): a primeira é a de
    /// <see cref="Group"/>; cada uma das outras muda um trecho. O custo é só a parte que não é leitura (quantidade de
    /// símbolos, traços separados), para quem analisa a fórmula inteira somar a leitura com o contexto.
    /// </summary>
    public IReadOnlyList<(IReadOnlyList<SymbolHypothesis> Symbols, double Cost)> Alternatives(
        IReadOnlyList<Stroke> strokes, IReadOnlyList<SymbolDecision> decisions, int count)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        ArgumentNullException.ThrowIfNull(decisions);
        if (_cache.Count > MaxCachedReadings)
        {
            _cache.Clear();
        }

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

        if (_options.GroupModelWeight > 0 && GroupModel.Default is { } model)
        {
            result.AddRange(GroupWithModel(model, [.. strokes.Where(s => !fixedStrokes.Contains(s.Id)).OrderBy(s => s.StartTimeMs)]));
            return [(result, 0)];
        }

        Prepared prepared = Prepare([.. strokes.Where(s => !fixedStrokes.Contains(s.Id))]);
        foreach (Stroke dot in prepared.Dots)
        {
            result.Add(new SymbolHypothesis([dot], [new ShapeCandidate(ShapeClasses.Dot, 0, false)]));
        }

        (Stroke[] free, HashSet<int>[] neighbors, HashSet<int>[] strong, double typical) = (prepared.Free, prepared.Neighbors, prepared.Strong, prepared.Typical);
        double[,] separation = _options.PairModelWeight > 0 ? PairCosts(prepared) : SeparationCosts(free, strong);
        var parts = new List<List<(List<SymbolHypothesis> Symbols, double Cost)>>();
        foreach (int[] component in ConnectedComponents(neighbors))
        {
            List<(List<SymbolHypothesis>, double)>? partitions = component.Length <= MaxStrokesPerSearch
                ? BestPartitions(free, component, neighbors, strong, separation, typical, count)
                : null;
            // Sem uma partição confiável, a hipótese sem candidatos mantém o componente manuscrito.
            parts.Add(partitions ?? [([new SymbolHypothesis([.. component.Select(i => free[i])], [])], 0)]);
        }

        // A melhor de cada trecho, e depois uma troca por vez, das mais baratas para as mais caras.
        var choices = new List<(int Part, int Rank, double Extra)> { (-1, 0, 0) };
        choices.AddRange(parts.SelectMany((p, i) => p.Skip(1).Select((x, r) => (i, r + 1, x.Cost - p[0].Cost)))
            .Where(c => c.Item3 <= _options.AlternativeMaxCost).OrderBy(c => c.Item3).Take(count - 1));
        return
        [
            .. choices.Select(choice =>
            {
                var picked = parts.Select((p, i) => p[i == choice.Part ? choice.Rank : 0]).ToList();
                SymbolHypothesis[] symbols =
                [
                    .. result,
                    .. picked.SelectMany(p => p.Symbols).Select(h => WithoutTallDot(h, typical)).OrderBy(h => h.Strokes[0].StartTimeMs),
                ];
                return ((IReadOnlyList<SymbolHypothesis>)symbols, picked.Sum(p => p.Cost - p.Symbols.Sum(ReadingCost)));
            }),
        ];
    }

    /// <summary>
    /// Escolhe a divisão dos traços pela nota do modelo de grupo somada à leitura do classificador. Aqui um grupo não
    /// precisa encostar: o modelo vê a distância, o que há em volta e se falta um pedaço.
    /// </summary>
    private List<SymbolHypothesis> GroupWithModel(GroupModel model, Stroke[] strokes)
    {
        var result = new List<SymbolHypothesis>();
        if (strokes.Length == 0)
        {
            return result;
        }

        var region = new GroupRegion(strokes);
        double[] sizes = [.. strokes.Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height)).Order()];
        double typical = sizes[sizes.Length / 2];
        foreach (int[] component in ConnectedComponents(region.Neighbors))
        {
            ulong[] groups = component.Length <= MaxStrokesPerSearch
                ? [.. CandidateGroups(component, region.Neighbors).Take(MaxCandidateGroups + 1)] : [];
            if (groups.Length is 0 or > MaxCandidateGroups)
            {
                // Sem uma busca confiável, o trecho fica manuscrito.
                result.Add(new SymbolHypothesis([.. component.Select(i => strokes[i])], []));
                continue;
            }

            int[][] members = [.. groups.Select(g => Enumerable.Range(0, component.Length).Where(k => (g & (1UL << k)) != 0).Select(k => component[k]).ToArray())];
            double[] shape = model.Costs(region, members);
            double[] cost = [.. shape.Select((c, i) => _options.GroupModelWeight * c * members[i].Length)];
            if (_options.GroupReadingWeight > 0)
            {
                ClassifyMany(members.Select(m => ImmutableArray.CreateRange(m.Select(i => strokes[i]))));
                for (int i = 0; i < cost.Length; i++)
                {
                    ImmutableArray<Stroke> ink = [.. members[i].Select(k => strokes[k])];
                    cost[i] += _options.GroupReadingWeight * GroupCost(new SymbolHypothesis(ink, Classify(ink)));
                }
            }

            foreach (int i in CheapestCover(groups, cost, component.Length))
            {
                ImmutableArray<Stroke> ink = [.. members[i].Select(k => strokes[k])];
                bool dot = strokes.Length > 1 && ink.Length == 1 && Math.Max(ink[0].Bounds.Width, ink[0].Bounds.Height) < _options.DotSizeRatio * typical;
                result.Add(dot ? new SymbolHypothesis(ink, [new ShapeCandidate(ShapeClasses.Dot, 0, false)])
                    : WithoutTallDot(new SymbolHypothesis(ink, Classify(ink)), typical));
            }
        }

        return result;
    }

    /// <summary>
    /// Grupos que cobrem todos os traços uma vez só pelo menor custo. Cobre sempre o primeiro traço livre; guarda no
    /// máximo <see cref="MaxCoverStates"/> estados por passo, o que só corta alguma coisa em regiões enormes e coladas.
    /// </summary>
    private static List<int> CheapestCover(ulong[] groups, double[] cost, int count)
    {
        ILookup<int, int> starting = Enumerable.Range(0, groups.Length).ToLookup(i => BitOperations.TrailingZeroCount(groups[i]));
        ulong all = count == 64 ? ulong.MaxValue : (1UL << count) - 1;
        var best = new Dictionary<ulong, (double Cost, ulong From, int Group)> { [0] = (0, 0, -1) };
        var layers = new SortedDictionary<int, HashSet<ulong>> { [0] = [0] };
        while (layers.Count > 0)
        {
            (int first, HashSet<ulong> states) = layers.First();
            layers.Remove(first);
            if (first >= count)
            {
                break;
            }

            foreach (ulong state in states.OrderBy(s => best[s].Cost).Take(MaxCoverStates))
            {
                foreach (int i in starting[first])
                {
                    if ((groups[i] & state) != 0)
                    {
                        continue;
                    }

                    ulong next = state | groups[i];
                    double total = best[state].Cost + cost[i];
                    if (!best.TryGetValue(next, out var old) || total < old.Cost)
                    {
                        best[next] = (total, state, i);
                        int free = next == all ? count : BitOperations.TrailingZeroCount(~next);
                        if (!layers.TryGetValue(free, out HashSet<ulong>? layer))
                        {
                            layers[free] = layer = [];
                        }

                        layer.Add(next);
                    }
                }
            }
        }

        var chosen = new List<int>();
        for (ulong state = all; state != 0; state = best[state].From)
        {
            chosen.Add(best[state].Group);
        }

        return chosen;
    }

    private static double ReadingCost(SymbolHypothesis symbol) =>
        -Math.Log(Math.Max(symbol.Candidates.Where(c => !c.IsJunk && c.HasProbability).Select(c => c.Probability).DefaultIfEmpty(0).Max(), 1e-6));

    /// <summary>
    /// Um risco em pé do tamanho de um símbolo não é ponto: o modelo vê o desenho normalizado, sem o tamanho, e divide a
    /// certeza de um "1" feito com um risco reto entre o "1" e o "·". Tira o ponto e redistribui a certeza.
    /// </summary>
    private static SymbolHypothesis WithoutTallDot(SymbolHypothesis symbol, double typical)
    {
        static bool IsDot(ShapeCandidate c) => c.HasProbability && c.ShapeClass is "·" or ShapeClasses.Dot;
        if (symbol.Strokes is not [var stroke] || stroke.Bounds.Height < 3 * stroke.Bounds.Width || stroke.Bounds.Height < 0.5 * typical
            || !symbol.Candidates.Any(IsDot))
        {
            return symbol;
        }

        double rest = symbol.Candidates.Where(c => !IsDot(c)).Sum(c => c.Probability), dot = symbol.Candidates.Where(IsDot).Sum(c => c.Probability);
        return rest <= 0 ? symbol : new SymbolHypothesis(symbol.Strokes,
            [.. symbol.Candidates.Where(c => !IsDot(c)).Select(c =>
            {
                double p = c.Probability * (rest + dot) / rest;
                return new ShapeCandidate(c.ShapeClass, -Math.Log(Math.Max(p, 1e-12)), c.FromPersonalTemplate, p) { Variants = c.Variants };
            })]);
    }

    /// <summary>Traços prontos para agrupar: em ordem de tempo, sem os pontos soltos, com os vizinhos de cada um.</summary>
    private sealed record Prepared(Stroke[] Free, Stroke[] Dots, int[] Order, HashSet<int>[] Neighbors, HashSet<int>[] Strong, double Typical);

    private Prepared Prepare(IReadOnlyList<Stroke> strokes)
    {
        Stroke[] candidates = [.. strokes.OrderBy(s => s.StartTimeMs)];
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

        bool[] dot = [.. candidates.Select(IsDot)];
        Stroke[] free = [.. candidates.Where((_, i) => !dot[i])];
        // Posição de cada traço livre na ordem de tempo de todos (os pontos também contam como traços no meio).
        int[] order = [.. Enumerable.Range(0, candidates.Length).Where(i => !dot[i])];
        (HashSet<int>[] neighbors, HashSet<int>[] strong) = BuildProximityGraph(free);
        return new Prepared(free, [.. candidates.Where((_, i) => dot[i])], order, neighbors, strong, typical);
    }

    /// <summary>
    /// Pares de traços vizinhos que o agrupamento considera juntar, com as medidas de <see cref="StrokePairs"/>
    /// (para gerar os dados de treino do agrupamento aprendido).
    /// </summary>
    public IEnumerable<(Stroke A, Stroke B, double[] Features)> NeighborPairs(IReadOnlyList<Stroke> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        Prepared prepared = Prepare(strokes);
        for (int a = 0; a < prepared.Free.Length; a++)
        {
            foreach (int b in prepared.Neighbors[a].Where(b => b > a).Order())
            {
                yield return (prepared.Free[a], prepared.Free[b],
                    StrokePairs.Features(prepared.Free[a], prepared.Free[b], prepared.Order[b] - prepared.Order[a], prepared.Typical));
            }
        }
    }

    /// <summary>
    /// Custo de separar cada par de traços que se encostam (positivo) ou de juntá-los (negativo), pela chance
    /// aprendida de serem do mesmo símbolo: ln(p / (1 − p)) vezes <see cref="RecognitionOptions.PairModelWeight"/>,
    /// limitado a <see cref="RecognitionOptions.PairModelLimit"/> (desempata, sem passar por cima de uma leitura
    /// clara). Traços que se cruzam pelo meio custam pelo menos <see cref="RecognitionOptions.NeuralCrossingBonus"/>.
    /// Traços soltos (ligados só pela folga maior) não entram: para eles valem as regras do símbolo ensinado e das
    /// partes soltas (π, Δ, %). Um par cuja união é lida como rabisco fica sem custo.
    /// </summary>
    private double[,] PairCosts(Prepared prepared)
    {
        Stroke[] strokes = prepared.Free;
        var costs = new double[strokes.Length, strokes.Length];
        var pairs = new List<(int A, int B)>();
        for (int a = 0; a < strokes.Length; a++)
        {
            pairs.AddRange(prepared.Strong[a].Where(b => b > a).Select(b => (a, b)));
        }

        // Marcas minúsculas (um clique sem arrastar, a ponta de um retoque) ficam de fora: o modelo de pares não as viu
        // no treino, e a leitura do classificador decide se são parte do símbolo.
        double tiny = _options.DotSizeRatio * prepared.Typical;
        pairs.RemoveAll(p => Size(strokes[p.A]) < tiny || Size(strokes[p.B]) < tiny);
        ClassifyMany(pairs.Select(p => ImmutableArray.Create(strokes[p.A], strokes[p.B])));
        foreach ((int a, int b) in pairs)
        {
            double[] features = StrokePairs.Features(strokes[a], strokes[b], prepared.Order[b] - prepared.Order[a], prepared.Typical);
            double personal = _options.PersonalPairs.IsDefaultOrEmpty ? 0 : StrokePairs.PersonalEvidence(features, _options.PersonalPairs);
            ImmutableArray<ShapeCandidate> union = Classify([strokes[a], strokes[b]]);
            if (union is not [{ HasProbability: true }, ..] || (union[0].IsJunk && personal <= 0))
            {
                continue;
            }

            double p = Math.Clamp(StrokePairs.SameSymbol(features), 1e-4, 1 - 1e-4);
            double cost = Math.Clamp(_options.PairModelWeight * Math.Log(p / (1 - p)), -_options.PairModelLimit, _options.PairModelLimit);
            if (CrossThroughMiddle(strokes[a], strokes[b]))
            {
                cost = Math.Max(cost, _options.NeuralCrossingBonus);
            }

            // A correção da própria pessoa passa do limite do modelo geral.
            costs[a, b] = costs[b, a] = cost + personal;
        }

        return costs;

        static double Size(Stroke s) => Math.Max(s.Bounds.Width, s.Bounds.Height);
    }

    internal ImmutableArray<ShapeCandidate> Classify(ImmutableArray<Stroke> strokes)
    {
        string key = CacheKey(strokes);
        ImmutableArray<ShapeCandidate> reading;
        while (!_cache.TryGetValue(key, out reading))
        {
            ClassifyMany([strokes]); // outra análise pode ter acabado de esvaziar o cache
        }

        return reading;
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

    internal int CachedReadings => _cache.Count;

    private static string CacheKey(ImmutableArray<Stroke> strokes) =>
        string.Join('|', strokes.Select(s => $"{s.Id.Value:N}:{s.Version}").Order(StringComparer.Ordinal));

    private List<(List<SymbolHypothesis> Symbols, double Cost)>? BestPartitions(
        Stroke[] strokes, int[] component, HashSet<int>[] neighbors, HashSet<int>[] strong, double[,] separation, double typical, int count)
    {
        if (component.Length == 1)
        {
            Stroke stroke = strokes[component[0]];
            return [([new SymbolHypothesis([stroke], Classify([stroke]))], 0)];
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
                bool accepted = !personalOnly || !_options.RestrictLooseGroups || (
                    (taught || multiPart)
                    && Math.Max(hypothesis.Bounds.Width, hypothesis.Bounds.Height) <= _options.PersonalGroupMaxSize * typical
                    && !BarServesAFraction(ink, strokes, typical));
                // Nas alternativas, outro símbolo de partes soltas (o F com as barras afastadas da haste) pode concorrer,
                // com um custo: a fórmula inteira decide. Precisa ser lido com certeza e ter tamanho de símbolo.
                bool loose = !accepted && count > 1 && best.HasProbability && best.Probability >= _options.MultiPartProbability
                    && !hypothesis.Candidates[0].IsJunk
                    && Math.Max(hypothesis.Bounds.Width, hypothesis.Bounds.Height) <= _options.PersonalGroupMaxSize * typical
                    && !BarServesAFraction(ink, strokes, typical);
                accepted |= loose;
                double cost = accepted ? GroupCost(hypothesis) + (loose ? _options.LooseGroupCost : 0) : double.PositiveInfinity;
                if (accepted && hypothesis.Candidates is [{ HasProbability: true }, ..])
                {
                    cost += CutCost(group);
                }

                entry = (hypothesis, cost);
                hypotheses.Add(group, entry);
            }

            return entry.Cost;
        }

        // Metade do custo de cada par separado por este grupo (a outra metade fica com o grupo do outro traço).
        double CutCost(ulong group)
        {
            double cut = 0;
            for (ulong inside = group; inside != 0; inside &= inside - 1)
            {
                int a = component[BitOperations.TrailingZeroCount(inside)];
                for (int k = 0; k < component.Length; k++)
                {
                    if ((group & (1UL << k)) == 0)
                    {
                        cut += separation[a, component[k]] / 2;
                    }
                }
            }

            return cut;
        }

        // Programação dinâmica sobre o conjunto de traços já cobertos: sempre cobre o primeiro
        // traço ainda livre com um dos grupos que o contêm. Cada estado guarda as "count" melhores continuações.
        var memo = new Dictionary<ulong, List<(double Cost, ulong Group, int Next)>>();
        ulong all = (1UL << component.Length) - 1;
        int remainingSteps = MaxPartitionSteps;
        List<(double Cost, ulong Group, int Next)> finished = [(0, 0, 0)];

        List<(double Cost, ulong Group, int Next)>? Solve(ulong covered)
        {
            if (covered == all)
            {
                return finished;
            }

            if (memo.TryGetValue(covered, out List<(double Cost, ulong Group, int Next)>? cached))
            {
                return cached;
            }

            int first = BitOperations.TrailingZeroCount(~covered);
            var best = new List<(double Cost, ulong Group, int Next)>(count + 1);
            foreach (ulong group in groupsStartingAt[first])
            {
                if (--remainingSteps < 0)
                {
                    return null;
                }

                if ((group & covered) != 0)
                {
                    continue;
                }

                if (Solve(covered | group) is not { } remainder)
                {
                    return null;
                }

                double own = CostOfGroup(group);
                for (int rank = 0; rank < remainder.Count && !double.IsPositiveInfinity(own); rank++)
                {
                    double cost = own + remainder[rank].Cost;
                    int at = best.FindIndex(b => cost < b.Cost);
                    if (at < 0 && best.Count >= count)
                    {
                        break;
                    }

                    best.Insert(at < 0 ? best.Count : at, (cost, group, rank));
                    if (best.Count > count)
                    {
                        best.RemoveAt(count);
                    }
                }
            }

            memo[covered] = best;
            return best;
        }

        if (Solve(0) is not { Count: > 0 } solutions)
        {
            return null;
        }

        return
        [
            .. solutions.Select((solution, rank) =>
            {
                var symbols = new List<SymbolHypothesis>();
                ulong state = 0;
                for (int at = rank; state != all;)
                {
                    (_, ulong group, int next) = memo[state][at];
                    symbols.Add(hypotheses[group].Hypothesis);
                    state |= group;
                    at = next;
                }

                return (symbols, solution.Cost);
            }),
        ];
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
            // Modelo neural: −log da melhor leitura que não é lixo. Um grupo que junta símbolos diferentes
            // tende a ser lido como lixo e fica caro. Partes soltas de um símbolo cruzado ("+" em "−" e "1",
            // "7" cortado em "1" e "−") podem ter leituras boas sozinhas: separar traços que se cruzam pelo meio
            // ou que se encostam em T custa (CutCost), em vez de juntar dar desconto. Assim o "H" com a barra
            // cruzando uma perna não perde para "1" e "+".
            double best = hypothesis.Candidates.Where(c => !c.IsJunk).Select(c => c.Probability).DefaultIfEmpty(0).Max();
            double neural = -Math.Log(Math.Max(best, 1e-6)) + _options.NeuralSymbolPenalty;
            string? reading = hypothesis.BestShape;
            if (members.Length >= 2 && reading is not null
                && (ShapeMeanings.ShapeOf(reading) ?? reading) is ShapeClasses.HorizontalLine or ShapeClasses.HarpoonRight or ShapeClasses.HarpoonLeft)
            {
                neural += _options.NeuralSingleStrokePenalty;
            }

            return neural;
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

    /// <summary>
    /// Sem o modelo de pares: custo de pôr em símbolos diferentes dois traços que se cruzam pelo meio (+, x, t),
    /// <see cref="RecognitionOptions.NeuralCrossingBonus"/>. Pares cuja união é lida como rabisco ficam sem custo:
    /// dois símbolos que se cruzam por acaso não devem ser forçados a virar um só.
    /// </summary>
    private double[,] SeparationCosts(Stroke[] strokes, HashSet<int>[] strong)
    {
        var costs = new double[strokes.Length, strokes.Length];
        var pairs = new List<(int A, int B, double Cost)>();
        for (int a = 0; a < strokes.Length; a++)
        {
            foreach (int b in strong[a].Where(b => b > a))
            {
                double cost = CrossThroughMiddle(strokes[a], strokes[b]) ? _options.NeuralCrossingBonus : 0;
                if (cost > 0)
                {
                    pairs.Add((a, b, cost));
                }
            }
        }

        if (pairs.Count == 0)
        {
            return costs;
        }

        ClassifyMany(pairs.Select(p => ImmutableArray.Create(strokes[p.A], strokes[p.B])));
        foreach ((int a, int b, double cost) in pairs)
        {
            ImmutableArray<ShapeCandidate> union = Classify([strokes[a], strokes[b]]);
            bool neural = union is [{ HasProbability: true }, ..];
            if (neural && !union[0].IsJunk)
            {
                costs[a, b] = costs[b, a] = cost;
            }
        }

        return costs;
    }

    /// <summary>A ponta de um traço encosta no meio do outro (entre 12% e 88% do comprimento dele), como no E e no T.</summary>
    internal static bool TJunction(Stroke a, Stroke b, double tolerance)
    {
        return EndTouchesMiddle(a, b) || EndTouchesMiddle(b, a);

        bool EndTouchesMiddle(Stroke from, Stroke to)
        {
            if (to.Points.Length < 2)
            {
                return false;
            }

            double[] along = CumulativeLengths(to.Points);
            double total = along[^1];
            if (total <= 0)
            {
                return false;
            }

            foreach (InkPoint end in new[] { from.Points[0], from.Points[^1] })
            {
                double best = double.PositiveInfinity, position = 0;
                for (int i = 1; i < to.Points.Length; i++)
                {
                    InkPoint p = to.Points[i - 1], q = to.Points[i];
                    double dx = q.X - p.X, dy = q.Y - p.Y, length = (dx * dx) + (dy * dy);
                    double t = length <= double.Epsilon ? 0 : Math.Clamp((((end.X - p.X) * dx) + ((end.Y - p.Y) * dy)) / length, 0, 1);
                    double distance = Math.Sqrt(SquaredDistance(end.X, end.Y, p.X + (t * dx), p.Y + (t * dy)));
                    if (distance < best)
                    {
                        best = distance;
                        position = along[i - 1] + (t * (along[i] - along[i - 1]));
                    }
                }

                if (best <= tolerance && position >= JunctionMargin * total && position <= (1 - JunctionMargin) * total)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private const double JunctionMargin = 0.12;

    /// <summary>
    /// Gera os grupos conectados de até <see cref="RecognitionOptions.MaxStrokesPerSymbol"/> traços, em máscaras locais
    /// ao componente, cada um uma vez, a partir do traço de menor índice.
    /// </summary>
    private IEnumerable<ulong> CandidateGroups(int[] component, HashSet<int>[] neighbors)
    {
        var local = new Dictionary<int, int>(component.Length);
        for (int i = 0; i < component.Length; i++)
        {
            local[component[i]] = i;
        }

        var adjacent = new ulong[component.Length];
        for (int i = 0; i < component.Length; i++)
        {
            foreach (int other in neighbors[component[i]])
            {
                if (local.TryGetValue(other, out int j))
                {
                    adjacent[i] |= 1UL << j;
                }
            }
        }

        var seen = new HashSet<ulong>();
        int limit = Math.Max(1, _options.MaxStrokesPerSymbol);
        for (int i = 0; i < component.Length; i++)
        {
            ulong allowed = ~((1UL << i) - 1);
            var pending = new Stack<ulong>([1UL << i]);
            while (pending.Count > 0)
            {
                ulong group = pending.Pop();
                if (!seen.Add(group))
                {
                    continue;
                }

                yield return group;
                if (BitOperations.PopCount(group) >= limit)
                {
                    continue;
                }

                ulong frontier = 0;
                for (ulong rest = group; rest != 0; rest &= rest - 1)
                {
                    frontier |= adjacent[BitOperations.TrailingZeroCount(rest)];
                }

                for (ulong next = frontier & allowed & ~group; next != 0; next &= next - 1)
                {
                    pending.Push(group | (1UL << BitOperations.TrailingZeroCount(next)));
                }
            }
        }
    }
}
