using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Layout;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.SecondOpinion;

public static partial class SecondOpinionJudge
{
    private static bool IsolatedConflict(RecognizedExpression app) =>
        app.Symbols is [var symbol] && symbol.Candidates is [var first, var second, ..]
        && first.HasProbability && second.HasProbability && !first.IsJunk && !second.IsJunk
        && first.Probability - second.Probability < 0.3;

    // A média de uma fórmula comprida pode esconder uma troca incompatível com a escrita.
    // Conferir somente a parte divergente, sem multiplicar o peso pelo tamanho da expressão.
    private static double Evidence(RecognizedExpression app, Proposal proposal, string original, TrajectoryClassifier? profile)
    {
        if (proposal.Text == original)
        {
            if (app.Status == ExpressionStatus.Confident && IsolatedConflict(app))
            {
                return 0.65;
            }

            return 1;
        }

        double factor = 1;
        var leaves = RecognitionEvaluator.Leaves(app.Root).ToArray();
        foreach (var slot in proposal.Alignment.Symbols)
        {
            var prior = leaves.FirstOrDefault(l => SameStrokes(l.Strokes, slot.Strokes));
            if (prior is null || prior.Value == slot.Expected.Value)
            {
                continue;
            }

            if (slot.Confidence < 0.03)
            {
                return 0;
            }

            // Em formas distintas como n/N, uma mudança de caixa precisa de apoio local,
            // mesmo se as demais letras tiverem notas altas.
            if (app.Symbols.Length > 1 && string.Equals(prior.Value, slot.Expected.Value, StringComparison.OrdinalIgnoreCase)
                && app.Symbols.FirstOrDefault(s => SameStrokes(prior.Strokes, s.Strokes)) is { } local
                && local.BestShape == prior.Value && local.Candidates is [var top, ..] && top.Probability > 0.85
                && slot.Confidence < 0.6)
            {
                factor *= 0.5;
            }

            if (profile is not null)
            {
                double preference = profile.Preference(prior.Value, slot.Expected.Value, [.. slot.Strokes.OrderBy(s => s.StartTimeMs)
                    .Select(s => (IReadOnlyList<InkPoint>)s.Points)]);
                factor *= Math.Exp(0.75 * preference);
            }
        }

        return Math.Clamp(factor, 0.5, 2);
    }

    private static bool SameStrokes(ImmutableArray<StrokeId> ids, ImmutableArray<Stroke> strokes) =>
        ids.Length == strokes.Length && strokes.All(s => ids.Contains(s.Id));

    // Marcar o ponto a conferir também na interface, sem perder o limiar pessoal de caixa.
    private static RecognizedExpression FlagDifferences(RecognizedExpression expression, FormulaAlignmentResult? rival)
    {
        var leaves = RecognitionEvaluator.Leaves(expression.Root).ToArray();
        var symbols = expression.Symbols.ToBuilder();
        bool marked = false;
        for (int i = 0; i < symbols.Count; i++)
        {
            var symbol = symbols[i];
            var local = leaves.FirstOrDefault(l => SameStrokes(l.Strokes, symbol.Strokes));
            if (local is not null && rival is not null && rival.Symbols.Any(s =>
                s.Expected.Value == local.Value && SameStrokes(local.Strokes, s.Strokes)))
            {
                continue;
            }

            symbols[i] = Mark(symbol);
            marked = true;
        }

        if (!marked && symbols.Count > 0)
        {
            symbols[0] = Mark(symbols[0]);
        }

        return expression with { Status = ExpressionStatus.Uncertain, Symbols = symbols.ToImmutable() };

        static SymbolHypothesis Mark(SymbolHypothesis s) => new(s.Strokes, s.Candidates, s.ForcedLabel)
        {
            NeedsReview = true,
            UppercaseThreshold = s.UppercaseThreshold,
        };
    }

    // Uma letra menor logo após a abertura pode virar índice do parêntese. Só desfazer
    // essa ligação quando os dois leitores confirmarem a linha e cada traço coincidir.
    private static RecognizedExpression? RecoverOpeningScript(RecognizedExpression app, Proposal proposal)
    {
        if (app.Root is not RowNode row || proposal.Root is not RowNode)
        {
            return null;
        }

        var children = row.Children.ToBuilder();
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] is not ScriptNode { Base: SymbolNode { Value: "(" or "[" } open,
                Subscript: SymbolNode sub, Superscript: null })
            {
                continue;
            }

            children[i] = open;
            children.Insert(++i, sub);
        }

        var root = new RowNode(children.ToImmutable());
        var leaves = RecognitionEvaluator.Leaves(root).ToArray();
        if (MathText.Format(root) != proposal.Text || leaves.Length != proposal.Alignment.Symbols.Length
            || !leaves.Zip(proposal.Alignment.Symbols).All(pair => pair.First.Value == pair.Second.Expected.Value
                && SameStrokes(pair.First.Strokes, pair.Second.Strokes)))
        {
            return null;
        }

        return FlagDifferences(app with { Root = root }, null);
    }

    // A leitura inteira precisa do apoio de dois leitores e de uma montagem sobre todos os
    // traços. Se as partes já produzem o mesmo texto, conservar a divisão e a confiança delas.
    internal static RecognizedExpression? Whole(ImmutableArray<RecognizedExpression> parts,
        IReadOnlyList<IReadOnlyList<FormulaReading>> readers, ISymbolClassifier classifier, RecognitionOptions options)
    {
        if (readers.Count < 2 || parts.Length < 2 || parts.Any(e => e.Symbols.Any(s => s.ForcedLabel is not null)))
        {
            return null;
        }

        var symbols = parts.SelectMany(e => e.Symbols).ToImmutableArray();
        var strokes = symbols.SelectMany(s => s.Strokes).OrderBy(s => s.StartTimeMs).ToArray();
        var cache = new CachedClassifier(classifier);
        var proposals = Proposals(null, readers, strokes, cache);
        var basis = new RecognizedExpression(ExpressionStatus.Uncertain,
            new RowNode([.. parts.OrderBy(e => e.InkBounds.Left).Select(e => e.Root)]), symbols,
            parts.Aggregate(Bounds.Empty, (b, e) => b.Union(e.InkBounds)));
        string separate = MathText.Format(basis.Root);
        foreach (var p in proposals.Where(p => p.Readers >= 2 && p.Weight >= 0.8
            || CorroboratedFraction(p, proposals, readers))
            .OrderByDescending(p => p.Weight * Fit(p.Alignment)))
        {
            if (p.Text == separate)
            {
                return null;
            }

            if (p.Alignment.Symbols.Any(s => s.Confidence < 0.05))
            {
                continue;
            }

            var rebuilt = Rebuild(basis, p.Root, p.Text, cache, options, 0.45);
            if (rebuilt is not null && rebuilt.Root.SourceStrokes().OrderBy(id => id.Value)
                .SequenceEqual(strokes.Select(s => s.Id).OrderBy(id => id.Value)))
            {
                return FlagDifferences(rebuilt, null);
            }
        }

        return null;
    }

    // Os dois leitores podem concordar na fração inteira exceto por uma letra sem
    // apoio nos traços. Exigir uma alternativa completa, sem inventar o denominador.
    private static bool CorroboratedFraction(Proposal candidate, List<Proposal> proposals,
        IReadOnlyList<IReadOnlyList<FormulaReading>> readers)
    {
        if (candidate.Readers != 1 || candidate.Weight < 0.2 || !candidate.Text.Contains(@"\frac", StringComparison.Ordinal)
            || candidate.Alignment.Symbols.Any(s => s.Confidence < MinAlignment))
        {
            return false;
        }

        foreach (var other in proposals.Where(p => p.Weight >= 0.75 && p.Text.Length == candidate.Text.Length
            && p.Alignment.Symbols.Length == candidate.Alignment.Symbols.Length))
        {
            var differences = candidate.Text.Zip(other.Text).Where(pair => pair.First != pair.Second).ToArray();
            if (differences is not [var change] || !char.IsLetter(change.First) || !char.IsLetter(change.Second))
            {
                continue;
            }

            int changed = 0;
            bool compatible = candidate.Alignment.Symbols.Zip(other.Alignment.Symbols).All(pair =>
            {
                var (a, b) = pair;
                if (a.Strokes.Length != b.Strokes.Length || !a.Strokes.All(s => b.Strokes.Any(t => t.Id == s.Id)))
                {
                    return false;
                }

                if (a.Expected.Value == b.Expected.Value)
                {
                    return true;
                }

                changed++;
                return b.Confidence < 0.03 && a.Expected.Value == change.First.ToString() && b.Expected.Value == change.Second.ToString();
            });
            if (compatible && changed == 1 && readers.Any(r => r.Any(x => x.Confidence >= 0.75 && LatexReading.Canonical(x.Latex) == other.Text)
                && !r.Any(x => x.Confidence > 0 && LatexReading.Canonical(x.Latex) == candidate.Text)))
            {
                return true;
            }
        }

        return false;
    }
}
