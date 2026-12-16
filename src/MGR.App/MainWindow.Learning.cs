using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Recognition;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Layout;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

using GeoBounds = MGR.Core.Geometry.Bounds;
using InkPoint = MGR.Core.Geometry.InkPoint;

namespace MGR.App;

/// <summary>O que as correções na lousa ensinam ao perfil, e corrigir de uma vez os símbolos parecidos.</summary>
public partial class MainWindow
{
    /// <summary>Chance mínima, nos outros símbolos, da leitura escolhida para eles contarem como parecidos.</summary>
    private const double SimilarProbability = 0.15;

    private bool LearnsFromCorrections => _settings.LearnFromCorrections && _settings.UsePersonalProfile;

    /// <summary>Guarda o perfil e passa a reconhecer com ele; sem conseguir gravar, vale só nesta sessão.</summary>
    private void Remember(HandwritingProfile profile)
    {
        try
        {
            HandwritingProfileStore.Save(profile, _profilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A correção na lousa já foi feita; só o aprendizado não fica para a próxima vez.
        }

        UseProfile(profile);
        _profileWindow?.UseProfile(profile);
    }

    /// <summary>Escolhe a leitura de um ou mais símbolos (um desfazer só) e aprende com cada um.</summary>
    internal void ChooseReading(IReadOnlyList<BoardCanvas.SymbolTarget> targets, string reading)
    {
        BoardDocument document = _history.Document;
        HandwritingProfile profile = _profile;
        foreach (BoardCanvas.SymbolTarget target in targets)
        {
            profile = Learn(profile, document, target, reading);
        }

        GeoBounds area = targets.Aggregate(GeoBounds.Empty, (b, t) => b.Union(t.Expression.InkBounds));
        DocumentCommand command = targets.Count == 1
            ? DocumentCommands.ChooseReading(document, targets[0].Strokes, reading)
            : DocumentCommands.Decide(document, [.. targets.Select(t => new SymbolDecision(t.Strokes, SymbolDecisionKind.Label, reading))], "Escolher leitura dos parecidos");
        _history.Execute(command);
        Board.PruneLayouts();
        if (!ReferenceEquals(profile, _profile))
        {
            Remember(profile);
        }

        _recognition.Reanalyze(area);
    }

    /// <summary>
    /// A correção de leitura vira um exemplo pessoal do símbolo escolhido. Entre maiúscula e minúscula de mesmo
    /// desenho ("v" e "V"), o que se aprende é o tamanho: guardar o desenho faria todo "v" virar "V". Só para símbolos
    /// de "Minha caligrafia" cuja leitura é a do próprio exemplo (o "×" é desenhado como "x" e não entra).
    /// </summary>
    private HandwritingProfile Learn(HandwritingProfile profile, BoardDocument document, BoardCanvas.SymbolTarget target, string reading)
    {
        if (!LearnsFromCorrections)
        {
            return profile;
        }

        if (CaseSizes.IsCaseOnly(target.Text, reading))
        {
            return CaseSizes.Measure(document, target.Expression.Root, target.Strokes) is { } ratio
                ? profile.AddCase(reading[0], char.IsAsciiLetterUpper(reading[0]), ratio)
                : profile;
        }

        IReadOnlyList<IReadOnlyList<InkPoint>> ink = InkOf(document, target.Strokes);
        return ink.Count == 0 || HandwritingWindow.RepertoireEntryFor(reading) is not { } entry
            || MGR.Recognition.Neural.NeuralShapeClassifier.LabelOf(entry) != reading
            ? profile
            : profile.AddCorrection(entry, ink);
    }

    /// <summary>
    /// Outros símbolos convertidos da lousa com o mesmo texto, sem decisão manual, em que esta leitura também é
    /// provável: candidatos a receber a mesma correção.
    /// </summary>
    private List<BoardCanvas.SymbolTarget> SimilarTo(BoardCanvas.SymbolTarget symbol, string reading)
    {
        BoardDocument document = _history.Document;
        HashSet<StrokeId> decided = [.. document.Decisions.SelectMany(d => d.StrokeIds), .. symbol.Strokes];
        List<BoardCanvas.SymbolTarget> others =
        [
            .. document.Expressions.SelectMany(e => RecognitionEvaluator.Leaves(e.Root)
                .Where(l => l.Value == symbol.Text && l.Strokes.Length > 0 && !l.Strokes.Any(decided.Contains))
                .Select(l => new BoardCanvas.SymbolTarget(e, l.Value, l.Strokes, null, 0))),
        ];
        if (others.Count == 0 || CaseSizes.IsCaseOnly(symbol.Text, reading))
        {
            return [];
        }

        IReadOnlyList<System.Collections.Immutable.ImmutableArray<ShapeCandidate>> read = _shapes.ClassifyBatch([.. others.Select(o => InkOf(document, o.Strokes))]);
        return [.. others.Where((_, i) => read[i].Any(c => c.HasProbability && c.ShapeClass == reading && c.Probability >= SimilarProbability))];
    }

    /// <summary>
    /// Corrige o agrupamento e aprende com ele (P9): para cada par de traços que se encosta entre os envolvidos,
    /// guarda se são ou não do mesmo símbolo, e pares com as mesmas medidas passam a seguir a correção.
    /// </summary>
    private void CorrectGrouping(DocumentCommand command, ConvertedExpression expression, IReadOnlyCollection<StrokeId> involved)
    {
        BoardDocument document = _history.Document;
        Stroke[] ink = [.. expression.Strokes.Select(document.FindStroke).OfType<Stroke>()];
        _history.Execute(command);
        Board.PruneLayouts();
        if (LearnsFromCorrections)
        {
            LearnGrouping(document, ink, involved);
        }

        // Só depois de aprender: trocar o reconhecedor descarta a análise que já estiver em andamento.
        _recognition.Reanalyze(expression.InkBounds);
    }

    private void LearnGrouping(BoardDocument document, Stroke[] ink, IReadOnlyCollection<StrokeId> involved)
    {
        SymbolDecision? GroupOf(Stroke s) => document.Decisions.FirstOrDefault(d => d.StrokeIds.Contains(s.Id));
        HandwritingProfile profile = _profile;
        foreach ((Stroke a, Stroke b, double[] features) in new StrokeGrouper(_shapes).NeighborPairs(ink))
        {
            if (involved.Contains(a.Id) && involved.Contains(b.Id) && StrokePairs.Touching(features)
                && GroupOf(a) is { } first && GroupOf(b) is { } second)
            {
                profile = profile.AddPair(features, ReferenceEquals(first, second));
            }
        }

        if (!ReferenceEquals(profile, _profile))
        {
            Remember(profile);
        }
    }

    private static IReadOnlyList<IReadOnlyList<InkPoint>> InkOf(BoardDocument document, IEnumerable<StrokeId> strokes) =>
        [.. strokes.Select(document.FindStroke).OfType<Stroke>().Select(s => (IReadOnlyList<InkPoint>)s.Points)];
}
