using System.Collections.Immutable;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.Recognition;

/// <summary>Resultado do reconhecimento de uma expressão.</summary>
public enum ExpressionStatus
{
    /// <summary>Todos os símbolos são confiáveis: pode converter automaticamente.</summary>
    Confident,

    /// <summary>Há símbolos em dúvida: o manuscrito permanece e a leitura fica como sugestão.</summary>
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
        Symbols.Where(s => !s.IsConfident(options));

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

    public ExpressionRecognizer(ISymbolClassifier shapes, RecognitionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        Options = options ?? RecognitionOptions.Default;
        _grouper = new StrokeGrouper(shapes, Options);
    }

    public RecognitionOptions Options { get; }

    public RegionRecognition Recognize(RegionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        IReadOnlyList<SymbolHypothesis> symbols = _grouper.Group(snapshot.Strokes, snapshot.Decisions);
        ImmutableArray<RecognizedExpression> expressions =
        [
            .. Cluster(symbols, snapshot.Barriers).Select(cluster =>
            {
                MathNode root = LayoutParser.Parse(cluster);
                bool confident = cluster.All(s => s.IsConfident(Options));
                Bounds bounds = cluster.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
                return new RecognizedExpression(
                    confident ? ExpressionStatus.Confident : ExpressionStatus.Uncertain, root, [.. cluster], bounds);
            }),
        ];

        return new RegionRecognition(snapshot, expressions);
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

        return
        [
            .. symbols
                .Select((s, i) => (Symbol: s, Root: Find(i)))
                .GroupBy(x => x.Root)
                .Select(g => g.Select(x => x.Symbol).ToList()),
        ];
    }
}
