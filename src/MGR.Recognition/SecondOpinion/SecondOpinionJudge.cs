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
public static partial class SecondOpinionJudge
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

        return Rebuild(expression, parsed[0]!, agreed, classifier, options, ExternalProbability);
    }

    /// <summary>
    /// Motor principal externo: a leitura dele vale sempre que pode ser alinhada aos traços e o analisador do app monta
    /// a mesma árvore. Nulo mantém a leitura do app: o leitor não leu, leu algo que o app não monta (ou o que ele não
    /// conhece) ou a pessoa corrigiu algum símbolo à mão. Os símbolos trocados ficam com a certeza do leitor, então uma
    /// leitura insegura aparece como dúvida.
    /// </summary>
    public static RecognizedExpression? Adopt(RecognizedExpression expression, FormulaReading? reading,
        ISymbolClassifier classifier, RecognitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(options);
        if (reading is null || expression.Symbols.Any(s => s.ForcedLabel is not null) || LatexReading.TryParse(reading.Latex) is not { } parsed)
        {
            return null;
        }

        string read = MathText.Format(parsed);
        if (read == MathText.Format(expression.Root))
        {
            return null;
        }

        return Rebuild(expression, parsed, read, classifier, options, reading.Confidence);
    }

    /// <summary>
    /// Modo combinado: cada leitura diferente (a do app e as dos leitores externos) recebe os votos dos leitores, com a
    /// certeza de cada um, e a semelhança dos traços com os símbolos dela segundo o classificador, que já conhece Minha
    /// caligrafia. Vence a de maior nota; nulo mantém a do app. Uma vitória apertada aparece como dúvida.
    /// </summary>
    public static RecognizedExpression? Combine(RecognizedExpression expression, IReadOnlyList<IReadOnlyList<FormulaReading>> readers,
        ISymbolClassifier classifier, RecognitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(readers);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(options);
        if (expression.Symbols.Any(s => s.ForcedLabel is not null))
        {
            return null;
        }

        if (options.Experimental)
        {
            return ExperimentalChoice(expression, readers, classifier, options);
        }

        // O app vota com peso de um leitor seguro.
        string app = MathText.Format(expression.Root);
        var votes = new Dictionary<string, (MathNode Root, double Votes)>(StringComparer.Ordinal) { [app] = (expression.Root, 1) };
        foreach (IReadOnlyList<FormulaReading> reader in readers)
        {
            foreach (FormulaReading reading in reader)
            {
                if (LatexReading.TryParse(reading.Latex) is { } parsed)
                {
                    string text = MathText.Format(parsed);
                    (MathNode root, double v) = votes.GetValueOrDefault(text, (parsed, 0));
                    votes[text] = (root, v + Math.Clamp(reading.Confidence, 0, 1));
                }
            }
        }

        if (votes.Count == 1)
        {
            return null;
        }

        Stroke[] strokes = [.. expression.Symbols.SelectMany(s => s.Strokes)];
        int voters = readers.Count + 1;
        // As leituras se parecem: o alinhamento de cada uma lê quase os mesmos grupos de traços.
        classifier = new CachedClassifier(classifier);
        var scores = new List<(string Text, MathNode Root, double Score)>();
        // Da mais votada para a menos. A semelhança vale no máximo 1, então uma leitura cujos votos sozinhos já
        // perdem para a melhor nota até aqui não precisa ser ligada aos traços (é a parte demorada).
        foreach ((string text, (MathNode root, double v)) in votes.OrderByDescending(x => x.Key == app ? double.MaxValue : x.Value.Votes))
        {
            if (scores.Count > 0 && Math.Log(v / voters) < scores.Max(x => x.Score) - Pruned)
            {
                continue;
            }

            double fit = text == app ? Fit(expression) : FormulaAlignment.Align(root, strokes, classifier) is { } aligned
                && aligned.Symbols.Sum(s => s.Strokes.Length) == strokes.Length ? Fit(aligned) : 0;
            if (fit > 0)
            {
                scores.Add((text, root, Math.Log(v / voters) + (options.CombinedFitWeight * Math.Log(fit))));
            }
        }

        (string best, MathNode bestRoot, double top) = scores.MaxBy(s => s.Score);
        if (best == app)
        {
            return null;
        }

        // Parte da vencedora entre as notas: perto de 1 quando ganha com folga.
        double share = 1 / scores.Sum(s => Math.Exp(s.Score - top));
        return Rebuild(expression, bestRoot, best, classifier, options, share);
    }

    /// <summary>
    /// Folga do corte: leituras com nota máxima possível um pouco abaixo da melhor ainda entram, porque contam na parte
    /// da vencedora (a dúvida). Abaixo disso, a parte delas é desprezível.
    /// </summary>
    private const double Pruned = 3;

    /// <summary>Guarda a leitura de cada grupo de traços enquanto as leituras de uma fórmula são comparadas.</summary>
    private sealed class CachedClassifier(ISymbolClassifier inner) : ISymbolClassifier
    {
        private readonly Dictionary<string, ImmutableArray<ShapeCandidate>> _seen = new(StringComparer.Ordinal);

        public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings)
        {
            string[] keys = [.. drawings.Select(Key)];
            List<int> missing = [.. Enumerable.Range(0, drawings.Count).Where(i => !_seen.ContainsKey(keys[i])).DistinctBy(i => keys[i])];
            if (missing.Count > 0)
            {
                IReadOnlyList<ImmutableArray<ShapeCandidate>> read = inner.ClassifyBatch([.. missing.Select(i => drawings[i])]);
                for (int j = 0; j < missing.Count; j++)
                {
                    _seen[keys[missing[j]]] = read[j];
                }
            }

            return [.. keys.Select(k => _seen[k])];
        }

        // Os traços são os mesmos objetos em todas as leituras: a identidade de cada lista de pontos basta.
        private static string Key(IReadOnlyList<IReadOnlyList<InkPoint>> drawing) =>
            string.Join(',', drawing.Select(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode));
    }

    /// <summary>Menor semelhança de um símbolo: um símbolo que não combina pesa muito, mas não zera a leitura toda.</summary>
    private const double MinFit = 1e-3;

    /// <summary>A semelhança da leitura do app, na mesma medida do alinhamento: a média geométrica de √p de cada símbolo.</summary>
    private static double Fit(RecognizedExpression expression) =>
        Math.Exp(expression.Symbols.Average(s => Math.Log(Math.Max(MinFit,
            Math.Sqrt(s.Candidates.FirstOrDefault(c => c.HasProbability && !c.IsJunk).Probability)))));

    /// <summary>A semelhança de uma leitura externa alinhada: a média geométrica da confiança de cada símbolo.</summary>
    private static double Fit(FormulaAlignmentResult aligned) =>
        Math.Exp(aligned.Symbols.Average(s => Math.Log(Math.Max(MinFit, s.Confidence))));

    /// <summary>
    /// A leitura externa alinhada aos traços e montada pelo analisador do app, ou nulo se não cobrir todos os traços,
    /// se mais da metade dos símbolos não se parecer com o que o classificador vê ou se a árvore montada for outra.
    /// </summary>
    private static RecognizedExpression? Rebuild(RecognizedExpression expression, MathNode parsed, string expected,
        ISymbolClassifier classifier, RecognitionOptions options, double probability)
    {
        Stroke[] strokes = [.. expression.Symbols.SelectMany(s => s.Strokes)];
        if (FormulaAlignment.Align(parsed, strokes, classifier) is not { } alignment
            || alignment.Symbols.Sum(s => s.Strokes.Length) != strokes.Length
            || 2 * alignment.Symbols.Count(s => s.Confidence < MinAlignment) > alignment.Symbols.Length)
        {
            return null;
        }

        List<SymbolHypothesis> symbols = [.. alignment.Symbols.Select(s => Hypothesis(s, expression.Symbols, probability, options.Experimental))];
        MathNode root = LayoutParser.Parse(symbols, options.Subject, options.Experimental);
        if (MathText.Format(root) != expected)
        {
            return null;
        }

        bool confident = symbols.All(s => s.IsConfident(options));
        Bounds bounds = symbols.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        return new RecognizedExpression(confident ? ExpressionStatus.Confident : ExpressionStatus.Uncertain, root, [.. symbols], bounds);
    }

    /// <summary>
    /// O símbolo lido de fora, com os candidatos do classificador para os mesmos traços (se o app os juntou igual). A
    /// leitura externa vai para o topo; a probabilidade dela é a do classificador, ou a do leitor externo se o
    /// classificador achava menos.
    /// </summary>
    private static SymbolHypothesis Hypothesis(AlignedFormulaSymbol aligned, ImmutableArray<SymbolHypothesis> original, double external, bool experimental = false)
    {
        string value = aligned.Expected.Value;
        string shape = experimental ? value : ShapeMeanings.ShapeOf(value) ?? NeuralShapeClassifier.Canonical(value);
        SymbolHypothesis? same = original.FirstOrDefault(s => s.Strokes.Length == aligned.Strokes.Length
            && s.Strokes.All(stroke => aligned.Strokes.Any(a => a.Id == stroke.Id)));
        ImmutableArray<ShapeCandidate> others = same?.Candidates ?? [];
        double probability = Math.Max(external,
            others.Where(c => c.ShapeClass == shape && c.HasProbability).Select(c => c.Probability).DefaultIfEmpty(0).Max());
        ShapeCandidate top = new(shape, -Math.Log(probability), false, probability);
        // Quando o classificador lia outra coisa com mais certeza, a troca aparece como dúvida: em 18/12/2026, deixar a
        // leitura do motor principal mandar sozinha convertia mais certo nas gravações da pessoa (37 → 43), mas também
        // mais errado sem perguntar (9 → 15).
        return new SymbolHypothesis(aligned.Strokes, [top, .. others.Where(c => c.ShapeClass != shape)])
        {
            UppercaseThreshold = same?.UppercaseThreshold,
        };
    }
}
