using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Layout;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.SecondOpinion;

public static partial class SecondOpinionJudge
{
    private sealed record Proposal(string Text, MathNode Root, FormulaAlignmentResult Alignment, double Weight, int Readers);

    private static List<Proposal> Proposals(RecognizedExpression? app, IReadOnlyList<IReadOnlyList<FormulaReading>> readers,
        Stroke[] strokes, ISymbolClassifier cache)
    {
        var votes = new Dictionary<string, (MathNode Root, double Weight, int Readers)>(StringComparer.Ordinal);
        if (app is not null)
        {
            votes[MathText.Format(app.Root)] = (app.Root, app.Status == ExpressionStatus.Confident ? 1 : 0.65, 0);
        }

        foreach (var reader in readers)
        {
            // Os feixes de um leitor dividem um voto, mesmo quando o LaTeX de dois feixes é equivalente.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            double total = Math.Max(1, reader.Where(r => double.IsFinite(r.Confidence)).Sum(r => Math.Clamp(r.Confidence, 0, 1)));
            foreach (var reading in reader.Where(r => r.Confidence > 0 && double.IsFinite(r.Confidence)))
            {
                if (LatexReading.TryParse(reading.Latex) is not { } root)
                {
                    continue;
                }

                string text = MathText.Format(root);
                var (node, weight, count) = votes.GetValueOrDefault(text, (root, 0.0, 0));
                votes[text] = (node, weight + (Math.Min(1, reading.Confidence) / total), count + (seen.Add(text) ? 1 : 0));
            }
        }

        if (app is not null && votes.Count < 2)
        {
            return [];
        }

        var proposals = new List<Proposal>();
        foreach ((string text, var vote) in votes)
        {
            if (vote.Weight < 0.03 || FormulaAlignment.Align(vote.Root, strokes, cache) is not { } aligned
                || aligned.Symbols.Sum(s => s.Strokes.Length) != strokes.Length)
            {
                continue;
            }

            proposals.Add(new Proposal(text, vote.Root, aligned, vote.Weight, vote.Readers));
        }

        return proposals;
    }

    private static RecognizedExpression? ExperimentalChoice(RecognizedExpression app, IReadOnlyList<IReadOnlyList<FormulaReading>> readers,
        ISymbolClassifier classifier, RecognitionOptions options)
    {
        string original = MathText.Format(app.Root);
        Stroke[] strokes = [.. app.Symbols.SelectMany(s => s.Strokes)];
        var profile = options.ReviewDisagreements ? classifier as TrajectoryClassifier : null;
        var cache = new CachedClassifier(profile?.Original ?? classifier);
        var proposals = Proposals(app, readers, strokes, cache);
        static bool Agreed(Proposal p) => p.Readers >= 2 && p.Weight >= 1.2 && p.Alignment.Symbols.All(s => s.Confidence >= MinAlignment);
        // Uma barra lida como acento gera uma árvore que o alinhador não aceita. Nesse caso só a
        // fração confirmada por ambos, com todos os símbolos conferidos nos próprios traços, pode entrar.
        if (proposals.All(p => p.Text != original))
        {
            return proposals.Where(Agreed).OrderByDescending(p => p.Weight)
                .Select(p => BoundFraction(app, p, options)).FirstOrDefault(r => r is not null);
        }

        var scores = proposals.Select(p => (Candidate: p, Score: p.Weight * Math.Pow(Fit(p.Alignment), options.CombinedFitWeight)
            * (options.ReviewDisagreements ? Evidence(app, p, original, profile) : 1))).OrderByDescending(x => x.Score).ToArray();
        if (options.ReviewDisagreements)
        {
            // Uma hipótese vetada também não deve votar por símbolo.
            proposals = [.. scores.Where(x => x.Score > 0).Select(x => x.Candidate)];
        }

        double total = scores.Sum(x => x.Score);
        foreach ((Proposal candidate, double score) in scores)
        {
            if (candidate.Text == original)
            {
                var merged = MergeSymbols(app, proposals, options);
                if (merged is null && options.ReviewDisagreements && scores.Length > 1
                    && (scores[1].Score >= 0.75 * score || IsolatedConflict(app)))
                {
                    return FlagDifferences(app, scores[1].Candidate.Alignment);
                }

                return merged;
            }

            double share = score / total;
            var rebuilt = Rebuild(app, candidate.Root, candidate.Text, cache, options, share);
            if (rebuilt is not null)
            {
                var chosen = MergeSymbols(rebuilt, proposals, options) ?? rebuilt;
                return options.ReviewDisagreements && (share < 0.6 || candidate.Alignment.Symbols.Any(s => s.Confidence < MinAlignment))
                    ? FlagDifferences(chosen, proposals.First(p => p.Text == original).Alignment) : chosen;
            }

            // Uma fração confirmada pelos dois leitores pode ter falhado apenas na montagem espacial.
            if (Agreed(candidate) && BoundFraction(app, candidate, options) is { } fraction)
            {
                return fraction;
            }

            if (options.ReviewDisagreements && Agreed(candidate) && RecoverOpeningScript(app, candidate) is { } corrected)
            {
                return corrected;
            }
        }

        return null;
    }

    private static RecognizedExpression? MergeSymbols(RecognizedExpression basis, List<Proposal> proposals, RecognitionOptions options)
    {
        var updated = basis.Symbols.ToBuilder();
        bool changed = false;
        for (int i = 0; i < updated.Count; i++)
        {
            SymbolHypothesis symbol = updated[i];
            if (symbol.ForcedLabel is not null || symbol.Candidates.IsEmpty || symbol.Candidates[0].IsJunk)
            {
                continue;
            }

            // A posição na string pode variar. O voto só conta quando cobre exatamente o mesmo conjunto de traços.
            var support = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (Proposal p in proposals)
            {
                var aligned = p.Alignment.Symbols.FirstOrDefault(s => s.Strokes.Length == symbol.Strokes.Length
                    && s.Strokes.All(t => symbol.Strokes.Any(a => a.Id == t.Id)));
                if (aligned is not null)
                {
                    string value = aligned.Expected.Value;
                    support[value] = support.GetValueOrDefault(value) + p.Weight;
                }
            }

            if (support.Count < 2)
            {
                continue;
            }

            var winner = support.MaxBy(kv => kv.Value);
            string label = winner.Key;
            if (winner.Value < 1.2 || winner.Value <= 0.58 * support.Values.Sum() || label is not [char c] || !char.IsLetterOrDigit(c)
                || symbol.BestShape is not [char prior] || !char.IsLetterOrDigit(prior)
                || char.ToLowerInvariant(prior) == char.ToLowerInvariant(c)
                || (prior is '9' or 'q' && c is '9' or 'q'))
            {
                continue;
            }

            // Não inventar um símbolo ausente das leituras locais. Uma troca por consenso ainda fica marcada.
            ShapeCandidate alternative = symbol.Candidates.FirstOrDefault(a => a.ShapeClass == label);
            if (alternative.Probability < 0.01 || !alternative.HasProbability)
            {
                continue;
            }

            updated[i] = new SymbolHypothesis(symbol.Strokes, [TrajectoryClassifier.Adjust(alternative, 0.45),
                .. symbol.Candidates.Where(a => a.ShapeClass != label)])
            {
                NeedsReview = true,
                UppercaseThreshold = options.UppercaseThresholds.TryGetValue(char.ToLowerInvariant(c), out double threshold) ? threshold : null,
            };
            changed = true;
        }

        if (!changed)
        {
            return null;
        }

        var symbols = updated.ToImmutable();
        MathNode root = LayoutParser.Parse(symbols, options.Subject, experimental: true);
        if (MathText.Format(root) == MathText.Format(basis.Root)
            || !root.SourceStrokes().OrderBy(s => s.Value).SequenceEqual(basis.Root.SourceStrokes().OrderBy(s => s.Value)))
        {
            return null;
        }

        return new RecognizedExpression(ExpressionStatus.Uncertain, root, symbols, basis.InkBounds);
    }

    private static RecognizedExpression? BoundFraction(RecognizedExpression app, Proposal proposal, RecognitionOptions options)
    {
        int position = 0;
        var bars = new HashSet<StrokeId>();
        ImmutableArray<StrokeId> Next() => [.. proposal.Alignment.Symbols[position++].Strokes.Select(s => s.Id)];
        MathNode Bind(MathNode node) => node switch
        {
            SymbolNode symbol => symbol with { Strokes = Next() },
            RowNode row => new RowNode([.. row.Children.Select(Bind)]),
            ScriptNode script => new ScriptNode(Bind(script.Base), script.Superscript is null ? null : Bind(script.Superscript),
                script.Subscript is null ? null : Bind(script.Subscript)),
            FractionNode fraction => BindFraction(fraction),
            _ => throw new InvalidOperationException("Estrutura sem alinhamento."),
        };

        FractionNode BindFraction(FractionNode fraction)
        {
            var numerator = Bind(fraction.Numerator);
            var bar = Next();
            bars.UnionWith(bar);
            return new FractionNode(numerator, Bind(fraction.Denominator), bar);
        }

        MathNode root = Bind(proposal.Root);
        if (bars.Count == 0 || position != proposal.Alignment.Symbols.Length
            || !root.SourceStrokes().OrderBy(s => s.Value).SequenceEqual(app.Root.SourceStrokes().OrderBy(s => s.Value)))
        {
            return null;
        }

        // Só admite divergência de estrutura, nunca de letras. Mantém a barra em dúvida para confirmação.
        var symbols = proposal.Alignment.Symbols.Select(s => Hypothesis(s, app.Symbols, 0.45, experimental: true)).ToArray();
        var rebuilt = LayoutParser.Parse(symbols, options.Subject, experimental: true);
        var leaves = RecognitionEvaluator.Leaves(rebuilt).ToList();
        if (!RecognitionEvaluator.Leaves(root).All(s => leaves.Any(l => s.Value == l.Value && s.Strokes.SequenceEqual(l.Strokes))))
        {
            return null;
        }

        for (int i = 0; i < symbols.Length; i++)
        {
            if (symbols[i].Strokes.Any(s => bars.Contains(s.Id)))
            {
                symbols[i] = new SymbolHypothesis(symbols[i].Strokes, symbols[i].Candidates) { NeedsReview = true };
            }
        }

        return new RecognizedExpression(ExpressionStatus.Uncertain, root, [.. symbols], app.InkBounds);
    }
}
