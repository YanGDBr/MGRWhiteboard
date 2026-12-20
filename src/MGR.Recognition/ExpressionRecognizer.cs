using System.Collections.Immutable;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Profile;
using MGR.Recognition.SecondOpinion;
using MGR.Recognition.Shapes;

namespace MGR.Recognition;

/// <summary>Resultado do reconhecimento de uma expressão.</summary>
public enum ExpressionStatus
{
    /// <summary>Todos os símbolos são confiáveis: pode converter automaticamente.</summary>
    Confident,

    /// <summary>Há símbolos em dúvida: a interface decide se converte ou sugere a leitura.</summary>
    Uncertain,
}

/// <summary>Uma expressão encontrada na região, com a melhor leitura e o que ficou em dúvida.</summary>
public sealed record RecognizedExpression(
    ExpressionStatus Status,
    MathNode Root,
    ImmutableArray<SymbolHypothesis> Symbols,
    Bounds InkBounds)
{
    public IEnumerable<SymbolHypothesis> UncertainSymbols(RecognitionOptions options) =>
        Symbols.Where(s => !s.IsConfident(options)
            && (Root is not SystemNode system || !system.BraceStrokes.SequenceEqual(s.StrokeIds)));

    public ConvertedExpression ToConverted() => new(Root, InkBounds);

    public override string ToString() => $"{Status}: {MathText.Format(Root)}";
}

/// <summary>Resultado da análise de uma região, junto com a fotografia que o originou.</summary>
public sealed record RegionRecognition(RegionSnapshot Snapshot, ImmutableArray<RecognizedExpression> Expressions)
{
    /// <summary>Expressões que podem ser convertidas sem perguntar.</summary>
    public IEnumerable<ConvertedExpression> ConfidentExpressions() =>
        Expressions.Where(e => e.Status == ExpressionStatus.Confident).Select(e => e.ToConverted());
}

/// <summary>
/// Ponto de entrada do reconhecimento: agrupa os traços da região em símbolos, separa as
/// expressões e monta a árvore de cada uma. Pode rodar em segundo plano: só lê a fotografia,
/// que é imutável. Quem aplica o resultado deve conferir <see cref="RegionSnapshot.IsCurrent"/>.
/// </summary>
public sealed class ExpressionRecognizer
{
    private readonly StrokeGrouper _grouper;
    private readonly ISymbolClassifier _shapes;
    private readonly IReadOnlyList<IFormulaReader> _secondOpinions;
    private readonly IFormulaReader? _primary;
    private readonly IReadOnlyList<IFormulaReader> _jury;

    /// <param name="secondOpinions">Leitores externos da fórmula inteira (segunda opinião); vazio desliga.</param>
    /// <param name="primary">
    /// Motor principal externo: a leitura dele vale quando o app consegue alinhá-la aos traços; senão fica a do app.
    /// Nulo usa só o app.
    /// </param>
    /// <param name="jury">Leitores externos do modo combinado, que votam com o app em cada fórmula; vazio desliga.</param>
    public ExpressionRecognizer(ISymbolClassifier shapes, RecognitionOptions? options = null, IReadOnlyList<IFormulaReader>? secondOpinions = null,
        IFormulaReader? primary = null, IReadOnlyList<IFormulaReader>? jury = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        Options = options ?? RecognitionOptions.Default;
        _shapes = shapes;
        _secondOpinions = secondOpinions ?? [];
        _primary = primary;
        _jury = jury ?? [];
        // A trajetória só arbitra divergências depois de agrupados os traços.
        _grouper = new StrokeGrouper(ReviewProfile?.Original ?? shapes, Options);
    }

    public RecognitionOptions Options { get; }

    private TrajectoryClassifier? ReviewProfile => Options.Experimental && Options.ReviewDisagreements
        && (_jury.Count > 0 || (_primary is null && _secondOpinions.Count == 0)) ? _shapes as TrajectoryClassifier : null;

    public RegionRecognition Recognize(RegionSnapshot snapshot, RegionSnapshot? nearby = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var local = Options.Experimental && Options.UseNearbyCorrections ? NearbyExamples.From(nearby ?? snapshot) : null;
        // Várias formas de juntar os traços, cada uma lida como fórmula inteira: fica a mais provável no conjunto (R22).
        int count = Options.UseFormulaContext && FormulaContext.Default is not null ? Math.Max(1, Options.GroupingAlternatives) : 1;
        (ImmutableArray<RecognizedExpression> Expressions, double Score) best = default;
        foreach ((IReadOnlyList<SymbolHypothesis> symbols, double cost) in _grouper.Alternatives(snapshot.Strokes, snapshot.Decisions, count))
        {
            (ImmutableArray<RecognizedExpression> read, double score) = Read(
                [.. symbols.Select(s => WithPersonalCase(local?.Review(s) ?? s))], snapshot.Barriers);
            score -= Options.AlternativeSymbolCost * symbols.Count;
            if (best.Expressions.IsDefault || score - cost > best.Score + Options.AlternativeMargin)
            {
                best = (read, score - cost);
            }
        }

        // O que a pessoa juntou ou separou à mão não passa pelos leitores externos.
        ImmutableArray<RecognizedExpression> expressions = best.Expressions;
        if (snapshot.Decisions.IsEmpty && _jury.Count > 0)
        {
            expressions = [.. expressions.Select(WithJury)];
            if (Options.Experimental && Options.CompareWholeExpression && snapshot.Barriers.IsEmpty
                && CanReadTogether(best.Expressions, snapshot.Strokes.Length))
            {
                var ink = snapshot.Strokes.OrderBy(s => s.StartTimeMs).Select(s => (IReadOnlyList<InkPoint>)s.Points).ToArray();
                var votes = AskReaders(ink, null);
                if (SecondOpinionJudge.Whole(expressions, votes, ReviewProfile?.Original ?? _shapes, Options) is { } whole)
                {
                    expressions = [whole];
                }
            }
        }
        else if (snapshot.Decisions.IsEmpty && _primary is not null)
        {
            expressions = [.. expressions.Select(WithPrimary)];
        }
        else if (snapshot.Decisions.IsEmpty && _secondOpinions.Count >= 2)
        {
            expressions = [.. expressions.Select(WithSecondOpinion)];
        }
        else if (snapshot.Decisions.IsEmpty && expressions is [var isolated] && isolated.Symbols is [var symbol]
            && ReviewProfile is { } profile && isolated.Root is SymbolNode leaf)
        {
            expressions = [ReviewIsolated(isolated, symbol, leaf.Value, profile)];
        }

        return new RegionRecognition(snapshot, Options.Experimental ? [.. expressions.Select(ReviewDescenders)] : expressions);
    }

    private RecognizedExpression ReviewIsolated(RecognizedExpression expression, SymbolHypothesis symbol, string label,
        TrajectoryClassifier profile)
    {
        if (symbol.ForcedLabel is not null || symbol.Candidates is not [var first, var second, ..]
            || first.IsJunk || second.IsJunk || !first.HasProbability || !second.HasProbability
            || first.ShapeClass != label || first.Probability > 0.75 || second.Probability < 0.2)
        {
            return expression;
        }

        double vote = profile.Preference(label, second.ShapeClass, [.. symbol.Strokes.OrderBy(s => s.StartTimeMs)
            .Select(s => (IReadOnlyList<InkPoint>)s.Points)]);
        // Sem referência de altura, não inverter caixa nem 9/q por uma diferença de percurso.
        bool swap = vote >= 0.4 && !string.Equals(label, second.ShapeClass, StringComparison.OrdinalIgnoreCase)
            && !(label is "9" or "q" && second.ShapeClass is "9" or "q");
        if (!swap && (vote < 0 || first.Probability - second.Probability >= 0.3))
        {
            return expression;
        }

        var marked = new SymbolHypothesis(symbol.Strokes, swap ? [second, first, .. symbol.Candidates.Skip(2)] : symbol.Candidates)
        {
            NeedsReview = true,
            UppercaseThreshold = symbol.UppercaseThreshold,
        };
        var root = swap ? LayoutParser.Parse([marked], Options.Subject, experimental: true) : expression.Root;
        return expression with { Root = root, Status = ExpressionStatus.Uncertain, Symbols = [marked] };
    }

    // Um operador na borda ou uma barra atravessando a divisão sugere uma linha partida.
    // Nunca consultar o conjunto de duas equações completas ou regiões distantes.
    private static bool CanReadTogether(ImmutableArray<RecognizedExpression> expressions, int strokeCount)
    {
        if (expressions.Length is < 2 or > 4 || strokeCount > 40
            || expressions.Any(e => e.Root is SystemNode || e.Symbols.IsEmpty))
        {
            return false;
        }

        var symbols = expressions.SelectMany(e => e.Symbols).ToArray();
        double size = TypicalSize(symbols);
        if (size <= 0 || symbols.Sum(s => s.Strokes.Length) != strokeCount
            || expressions.Count(e => Evaluation.RecognitionEvaluator.Leaves(e.Root).Any(l => l.Value == "=")) > 1)
        {
            return false;
        }

        var parts = expressions.OrderBy(e => e.InkBounds.Left).ToArray();
        for (int i = 1; i < parts.Length; i++)
        {
            var next = parts[i];
            bool connected = parts.Take(i).Any(left =>
            {
                Bounds a = left.InkBounds, b = next.InkBounds;
                if (a.DistanceTo(b) > 2.25 * size)
                {
                    return false;
                }

                bool sameLine = Math.Min(a.Bottom, b.Bottom) > Math.Max(a.Top, b.Top);
                bool edge = IsConnector(Evaluation.RecognitionEvaluator.Leaves(left.Root).LastOrDefault()?.Value)
                    || IsConnector(Evaluation.RecognitionEvaluator.Leaves(next.Root).FirstOrDefault()?.Value);
                bool bar = left.Symbols.Concat(next.Symbols).Any(s => s.Bounds.Height < 0.25 * size
                    && s.Bounds.Width >= 0.75 * size && s.Bounds.Right > Math.Max(a.Left, b.Left)
                    && s.Bounds.Left < Math.Min(a.Right, b.Right));
                return (sameLine && edge) || bar;
            });
            if (!connected)
            {
                return false;
            }
        }

        return true;

        static bool IsConnector(string? value) => value is "=" or "+" or "−" or "·" or "×" or "÷" or "≤" or "≥" or "<" or ">";
    }

    // A probabilidade de 9 não mede a certeza do q escolhido pela posição (ou vice-versa).
    private static RecognizedExpression ReviewDescenders(RecognizedExpression expression)
    {
        var letters = Evaluation.RecognitionEvaluator.Leaves(expression.Root).Where(l => l.Value is "9" or "q").ToList();
        var symbols = expression.Symbols.ToBuilder();
        bool changed = false;
        for (int i = 0; i < symbols.Count; i++)
        {
            var s = symbols[i];
            if (s.ForcedLabel is null && s.BestShape is "9" or "q"
                && letters.Any(l => s.BestShape != l.Value && l.Strokes.SequenceEqual(s.StrokeIds)))
            {
                symbols[i] = new SymbolHypothesis(s.Strokes, s.Candidates) { NeedsReview = true };
                changed = true;
            }
        }

        return changed ? expression with { Symbols = symbols.ToImmutable(), Status = ExpressionStatus.Uncertain } : expression;
    }

    /// <summary>Com um motor principal externo, cada fórmula de até 40 traços é lida por ele.</summary>
    private RecognizedExpression WithPrimary(RecognizedExpression expression)
    {
        if (expression.Symbols.IsEmpty || expression.Symbols.Sum(s => s.Strokes.Length) > 40 || expression.Root is SystemNode)
        {
            return expression;
        }

        FormulaReading? reading;
        try
        {
            var ink = Ink(expression);
            reading = Options.Experimental
                ? _primary!.ReadGuided(ink, expression) is [var best, ..] ? best : null
                : _primary!.ReadFormula(ink);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Leitor externo com problema: fica a leitura do app.
            return expression;
        }

        return SecondOpinionJudge.Adopt(expression, reading, _shapes, Options) ?? expression;
    }

    /// <summary>No modo combinado, os leitores externos leem em paralelo e votam com o app em cada fórmula.</summary>
    private RecognizedExpression WithJury(RecognizedExpression expression)
    {
        if (expression.Symbols.IsEmpty || expression.Symbols.Sum(s => s.Strokes.Length) > 40 || expression.Root is SystemNode)
        {
            return expression;
        }

        var readings = AskReaders(Ink(expression), Options.Experimental ? expression : null);
        return SecondOpinionJudge.Combine(expression, readings, _shapes, Options) ?? expression;
    }

    private IReadOnlyList<FormulaReading>[] AskReaders(IReadOnlyList<InkPoint>[] ink, RecognizedExpression? proposal)
    {
        var readings = new IReadOnlyList<FormulaReading>[_jury.Count];
        Parallel.For(0, _jury.Count, i =>
        {
            try
            {
                readings[i] = proposal is null ? _jury[i].ReadCandidates(ink) : _jury[i].ReadGuided(ink, proposal);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Leitor externo com problema: fica sem o voto dele.
                readings[i] = [];
            }
        });
        return readings;
    }

    private static IReadOnlyList<InkPoint>[] Ink(RecognizedExpression expression) =>
        [.. expression.Symbols.SelectMany(s => s.Strokes).OrderBy(s => s.StartTimeMs).Select(s => (IReadOnlyList<InkPoint>)s.Points)];

    /// <summary>Fórmulas com pelo menos dois símbolos e até 40 traços são lidas também pelos leitores externos.</summary>
    private RecognizedExpression WithSecondOpinion(RecognizedExpression expression)
    {
        int strokes = expression.Symbols.Sum(s => s.Strokes.Length);
        if (expression.Symbols.Length < 2 || strokes > 40 || expression.Root is SystemNode)
        {
            return expression;
        }

        IReadOnlyList<InkPoint>[] ink = Ink(expression);
        string?[] readings = [.. _secondOpinions.Select(reader =>
        {
            try
            {
                return reader.ReadLatex(ink);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Leitor externo com problema: fica sem a opinião dele.
                return null;
            }
        })];
        return SecondOpinionJudge.Revise(expression, readings, _shapes, Options) ?? expression;
    }

    private (ImmutableArray<RecognizedExpression> Expressions, double Score) Read(IReadOnlyList<SymbolHypothesis> symbols, ImmutableArray<Segment> barriers)
    {
        double size = TypicalSize(symbols);
        double total = 0;
        ImmutableArray<RecognizedExpression> expressions =
        [
            .. Cluster(symbols, barriers).Select(cluster =>
            {
                // Sistema: a chave conta como certa quando a forma (alta, à esquerda das linhas) confirma.
                (MathNode root, SymbolHypothesis? brace) = TrySystem(cluster, size) is { } system
                    ? ((MathNode)system.Node, system.Brace)
                    : (LayoutParser.Parse(cluster, Options.Subject, Options.Experimental), null);

                // Contexto da expressão: revê a leitura de cada símbolo e monta a árvore de novo se alguma mudou.
                if (Options.UseFormulaContext && FormulaContext.Default is { } context)
                {
                    (IReadOnlyList<SymbolHypothesis>? reranked, double score) = context.Read(root, cluster, Options);
                    total += score;
                    if (brace is null && reranked is not null)
                    {
                        cluster = [.. reranked];
                        root = LayoutParser.Parse(cluster, Options.Subject, Options.Experimental);
                    }
                }

                bool confident = cluster.All(s => ReferenceEquals(s, brace) || s.IsConfident(Options));
                Bounds bounds = cluster.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
                return new RecognizedExpression(
                    confident ? ExpressionStatus.Confident : ExpressionStatus.Uncertain, root, [.. cluster], bounds);
            }),
        ];

        return (expressions, total);
    }

    /// <summary>Leva à análise da linha o limiar de maiúscula que a pessoa ensinou para esta letra.</summary>
    private SymbolHypothesis WithPersonalCase(SymbolHypothesis symbol) =>
        symbol.BestShape is [var c] && Options.UppercaseThresholds.TryGetValue(char.ToLowerInvariant(c), out double threshold)
            ? new SymbolHypothesis(symbol.Strokes, symbol.Candidates, symbol.ForcedLabel) { UppercaseThreshold = threshold }
            : symbol;

    private static double TypicalSize(IReadOnlyList<SymbolHypothesis> symbols)
    {
        if (symbols.Count == 0)
        {
            return 0;
        }

        double[] sizes = [.. symbols.Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height)).Order()];
        return sizes[sizes.Length / 2];
    }

    /// <summary>
    /// Sistema de equações: o símbolo mais à esquerda é uma chave (alta e estreita, lida como "{", "(", "[" ou
    /// "<": a ponta do meio da chave faz o modelo ver um "<" grande, que nunca abre duas linhas),
    /// tudo o mais está à direita dela e forma duas ou mais linhas que ela cobre na vertical. Cada linha é
    /// lida como uma expressão comum.
    /// </summary>
    private (SystemNode Node, SymbolHypothesis Brace)? TrySystem(List<SymbolHypothesis> cluster, double size)
    {
        if (Options.LineGap <= 0 || cluster.Count < 3 || size <= 0)
        {
            return null;
        }

        SymbolHypothesis brace = cluster.MinBy(s => s.Bounds.Left)!;
        Bounds b = brace.Bounds;
        bool shaped = b.Height >= 1.6 * size && b.Width <= 0.6 * b.Height;
        bool reads = brace.Candidates.Take(3).Any(c => c.ShapeClass is @"\{" or "{" or "(" or "[" or "<");
        List<SymbolHypothesis> rest = [.. cluster.Where(s => !ReferenceEquals(s, brace))];
        if (!shaped || !reads || rest.Any(s => s.Bounds.CenterX < b.Right))
        {
            return null;
        }

        List<List<SymbolHypothesis>> lines = [.. SplitLines(rest, size).OrderBy(l => l.Min(s => s.Bounds.Top))];
        if (lines.Count < 2)
        {
            return null;
        }

        double top = lines[0].Min(s => s.Bounds.Top), bottom = lines[^1].Max(s => s.Bounds.Bottom);
        double covered = Math.Max(0, Math.Min(b.Bottom, bottom) - Math.Max(b.Top, top)) / Math.Max(bottom - top, 1e-9);
        return covered < 0.6
            ? null
            : (new SystemNode([.. lines.Select(l => LayoutParser.Parse(l, Options.Subject, Options.Experimental))], brace.StrokeIds), brace);
    }

    /// <summary>Uma linha de tabela passa entre os dois símbolos (cruza o segmento entre os centros).</summary>
    private static bool Separated(Bounds a, Bounds b, ImmutableArray<Segment> barriers)
    {
        if (barriers.IsDefaultOrEmpty)
        {
            return false;
        }

        var between = new Segment(a.CenterX, a.CenterY, b.CenterX, b.CenterY);
        return barriers.Any(between.Crosses);
    }

    /// <summary>Separa os símbolos em expressões: símbolos próximos (em relação à altura típica) ficam juntos.</summary>
    private List<List<SymbolHypothesis>> Cluster(IReadOnlyList<SymbolHypothesis> symbols, ImmutableArray<Segment> barriers)
    {
        if (symbols.Count == 0)
        {
            return [];
        }

        double[] sizes = [.. symbols.Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height)).Order()];
        double gap = Options.ExpressionGap * sizes[sizes.Length / 2];

        int[] parent = [.. Enumerable.Range(0, symbols.Count)];
        int Find(int i) => parent[i] == i ? i : parent[i] = Find(parent[i]);

        for (int a = 0; a < symbols.Count; a++)
        {
            for (int b = a + 1; b < symbols.Count; b++)
            {
                if (symbols[a].Bounds.DistanceTo(symbols[b].Bounds) <= gap && !Separated(symbols[a].Bounds, symbols[b].Bounds, barriers))
                {
                    parent[Find(a)] = Find(b);
                }
            }
        }

        double size = sizes[sizes.Length / 2];
        return
        [
            .. symbols
                .Select((s, i) => (Symbol: s, Root: Find(i)))
                .GroupBy(x => x.Root)
                .SelectMany(g => SplitLines([.. g.Select(x => x.Symbol)], size)),
        ];
    }

    /// <summary>
    /// Separa um grupo em linhas: equações escritas uma embaixo da outra, perto o bastante para se juntarem,
    /// voltam a ser expressões separadas. Procura uma faixa horizontal vazia com escrita em cima e embaixo, uma
    /// sobre a outra; não separa numa fração (barra na beira da faixa cobrindo o outro lado) nem num expoente
    /// alto ao lado da base (quase não se sobrepõem na horizontal).
    /// </summary>
    private List<List<SymbolHypothesis>> SplitLines(List<SymbolHypothesis> cluster, double size)
    {
        if (Options.LineGap <= 0 || cluster.Count < 2)
        {
            return [cluster];
        }

        // Faixas vazias entre as caixas, de cima para baixo.
        List<SymbolHypothesis> byTop = [.. cluster.OrderBy(s => s.Bounds.Top)];
        double reach = byTop[0].Bounds.Bottom;
        for (int i = 1; i < byTop.Count; i++)
        {
            double top = byTop[i].Bounds.Top;
            if (top - reach >= Options.LineGap * size)
            {
                double bandTop = reach, bandBottom = top;
                List<SymbolHypothesis> upper = [.. cluster.Where(s => s.Bounds.Bottom <= bandTop)];
                List<SymbolHypothesis> lower = [.. cluster.Where(s => s.Bounds.Top >= bandBottom)];
                if (AreLines(upper, lower, bandTop, bandBottom, size))
                {
                    return [.. SplitLines(upper, size), .. SplitLines(lower, size)];
                }
            }

            reach = Math.Max(reach, byTop[i].Bounds.Bottom);
        }

        return [cluster];
    }

    private bool AreLines(List<SymbolHypothesis> upper, List<SymbolHypothesis> lower, double bandTop, double bandBottom, double size)
    {
        Bounds up = upper.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        Bounds down = lower.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        double overlap = Math.Min(up.Right, down.Right) - Math.Max(up.Left, down.Left);
        if (overlap < Options.LineOverlap * size || overlap < 0.5 * Math.Min(up.Width, down.Width))
        {
            return false;
        }

        // Barras de fração na beira da faixa, com boa parte do que está do outro lado em cima delas (ou embaixo):
        // numeradores e denominadores, não outra linha. Vale para várias frações lado a lado (3/4 − 1/5).
        bool Bar(SymbolHypothesis s) => s.Bounds.Width >= 2.5 * Math.Max(s.Bounds.Height, 1e-9) && s.Bounds.Width >= 0.4 * size;
        double near = 0.2 * size;
        static bool OverBars(List<SymbolHypothesis> side, List<Bounds> bars) =>
            bars.Count > 0 && side.Count(s => bars.Any(b => s.Bounds.CenterX >= b.Left && s.Bounds.CenterX <= b.Right)) >= 0.6 * side.Count;
        List<Bounds> barsAbove = [.. upper.Where(s => Bar(s) && bandTop - s.Bounds.Bottom <= near).Select(s => s.Bounds)];
        List<Bounds> barsBelow = [.. lower.Where(s => Bar(s) && s.Bounds.Top - bandBottom <= near).Select(s => s.Bounds)];
        bool barAbove = OverBars(lower, barsAbove);
        bool barBelow = OverBars(upper, barsBelow);

        // Só marcas achatadas em cima (setas de vetor, barras de média, a ponta ">" de uma seta em dois traços),
        // baixas e perto: são acentos da linha de baixo (F⃗, x̄ + ȳ), não outra linha.
        bool accents = up.Height <= 0.6 * size && bandBottom - bandTop <= 0.5 * size
            && upper.All(s => s.BestShape is "→" or "⇀" or "−" or ">" or ShapeClasses.ArrowRight or ShapeClasses.HarpoonRight or ShapeClasses.HorizontalLine
                && s.Bounds.Width >= 1.5 * s.Bounds.Height);
        return !barAbove && !barBelow && !accents;
    }
}
