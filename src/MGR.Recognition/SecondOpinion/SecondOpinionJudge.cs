using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.SecondOpinion;

/// <summary>
/// Segunda opinião: quando os leitores externos concordam entre si e discordam do app, a leitura deles é alinhada aos
/// traços e montada de novo pelo analisador do app. Ela só é usada se a árvore montada for exatamente a que eles leram;
/// senão fica a leitura do app. Cada símbolo continua ligado aos seus traços (correção num clique e dúvida continuam).
/// </summary>
public static class SecondOpinionJudge
{
    /// <summary>
    /// Certeza do classificador abaixo da qual um símbolo alinhado conta como trocado pela leitura externa. No máximo
    /// metade dos símbolos pode ser trocada: a segunda opinião corrige, não reescreve a fórmula.
    /// </summary>
    public const double MinAlignment = 0.2;

    /// <summary>
    /// Probabilidade dada ao símbolo que os leitores externos leem diferente do classificador. Fica abaixo da exigida
    /// para converter sem perguntar, então a troca aparece marcada como dúvida.
    /// </summary>
    public const double ExternalProbability = 0.6;

    /// <summary>A leitura revista, ou nulo para manter a do app.</summary>
    public static RecognizedExpression? Revise(RecognizedExpression expression, IReadOnlyList<string?> readings,
        ISymbolClassifier classifier, RecognitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(options);

        // O que a pessoa corrigiu à mão não é revisto.
        if (readings.Count < 2 || expression.Symbols.Any(s => s.ForcedLabel is not null))
        {
            return null;
        }

        MathNode?[] parsed = [.. readings.Select(LatexReading.TryParse)];
        if (parsed.Any(p => p is null))
        {
            return null;
        }

        string agreed = MathText.Format(parsed[0]!);
        if (parsed.Skip(1).Any(p => MathText.Format(p!) != agreed) || agreed == MathText.Format(expression.Root))
        {
            return null;
        }

        Stroke[] strokes = [.. expression.Symbols.SelectMany(s => s.Strokes)];
        if (FormulaAlignment.Align(parsed[0]!, strokes, classifier) is not { } alignment
            || alignment.Symbols.Sum(s => s.Strokes.Length) != strokes.Length
            || 2 * alignment.Symbols.Count(s => s.Confidence < MinAlignment) > alignment.Symbols.Length)
        {
            return null;
        }

        List<SymbolHypothesis> symbols = [.. alignment.Symbols.Select(s => Hypothesis(s, expression.Symbols))];
        MathNode root = LayoutParser.Parse(symbols, options.Subject);
        if (MathText.Format(root) != agreed)
        {
            return null;
        }

        bool confident = symbols.All(s => s.IsConfident(options));
        Bounds bounds = symbols.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        return new RecognizedExpression(confident ? ExpressionStatus.Confident : ExpressionStatus.Uncertain, root, [.. symbols], bounds);
    }

    /// <summary>
    /// O símbolo lido de fora, com os candidatos do classificador para os mesmos traços (se o app os juntou igual). A
    /// leitura externa vai para o topo; a probabilidade dela é a do classificador, ou <see cref="ExternalProbability"/>
    /// se ele achava menos.
    /// </summary>
    private static SymbolHypothesis Hypothesis(AlignedFormulaSymbol aligned, ImmutableArray<SymbolHypothesis> original)
    {
        string value = aligned.Expected.Value;
        string shape = ShapeMeanings.ShapeOf(value) ?? NeuralShapeClassifier.Canonical(value);
        SymbolHypothesis? same = original.FirstOrDefault(s => s.Strokes.Length == aligned.Strokes.Length
            && s.Strokes.All(stroke => aligned.Strokes.Any(a => a.Id == stroke.Id)));
        ImmutableArray<ShapeCandidate> others = same?.Candidates ?? [];
        double probability = Math.Max(ExternalProbability,
            others.Where(c => c.ShapeClass == shape && c.HasProbability).Select(c => c.Probability).DefaultIfEmpty(0).Max());
        ShapeCandidate top = new(shape, -Math.Log(probability), false, probability);
        return new SymbolHypothesis(aligned.Strokes, [top, .. others.Where(c => c.ShapeClass != shape)])
        {
            UppercaseThreshold = same?.UppercaseThreshold,
        };
    }
}
