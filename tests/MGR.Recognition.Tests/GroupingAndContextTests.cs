using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Agrupamento aprendido (R10) e contexto da expressão (R20): as duas peças novas do reconhecimento.</summary>
public sealed class GroupingAndContextTests
{
    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);

    [Fact]
    public void CrossingStrokesAreOneSymbolAndAnExponentTouchingTheBaseIsNot()
    {
        // "+": os dois traços se cruzam pelo meio, feitos em seguida.
        Stroke bar = Line(0, 20, 40, 20, 0);
        Stroke stem = Line(20, 0, 20, 40, 300);
        double plus = StrokePairs.SameSymbol(StrokePairs.Features(bar, stem, 1, 40));
        Assert.True(plus > 0.8, $"+: {plus:F3}");

        // Expoente pequeno encostado no alto de um ")": a forma é ambígua (lembra a ponta de um 5 ou de um β), então o
        // modelo fica em dúvida e só desempata; mas fica bem abaixo do "+". Só pares que se encostam passam pelo modelo.
        Stroke paren = Polyline(0, (0, 0), (6, 10), (8, 20), (6, 30), (0, 40));
        Stroke two = Polyline(300, (5, -6), (10, -9), (13, -5), (3, 4), (13, 4));
        double exponent = StrokePairs.SameSymbol(StrokePairs.Features(paren, two, 1, 40));
        Assert.True(exponent < plus - 0.2, $"expoente {exponent:F3}, + {plus:F3}");
    }

    [Fact]
    public void FeaturesHaveTheNamesTheTrainingUses()
    {
        double[] features = StrokePairs.Features(Line(0, 0, 10, 10, 0), Line(10, 0, 0, 10, 100), 1, 10);
        Assert.Equal(StrokePairs.FeatureNames.Length, features.Length);
        Assert.All(features, f => Assert.True(double.IsFinite(f)));
    }

    [Fact]
    public void HWithTheBarCrossingOneLegIsOneSymbol()
    {
        if (NeuralShapeClassifier.CreateDefault() is not { } neural)
        {
            return;
        }

        // A barra passa da perna da direita: antes, o par "barra + perna" lido como "+" ou "t" ganhava do H inteiro.
        Stroke left = Line(0, 0, 0, 60, 0);
        Stroke right = Line(36, 0, 36, 60, 300);
        Stroke bar = Line(0, 30, 44, 30, 600);
        IReadOnlyList<SymbolHypothesis> symbols = new StrokeGrouper(neural).Group([left, right, bar], []);

        SymbolHypothesis h = Assert.Single(symbols);
        Assert.Equal("H", h.BestShape);
    }

    [Fact]
    public void TokensFollowTheStructureOfTheTree()
    {
        MathNode node = MathTextParser.Parse(@"x^{2}+\frac{1}{2}");

        Assert.Equal(["x", "^{", "2", "}", "+", @"\frac{", "1", "}{", "2", "}"], FormulaContext.Tokens(node).Select(t => t.Token));
        string[] symbols = ["7", "x", "H", "λ", "−", "≤", "→", "(", ")"];
        Assert.Equal(["D", "v", "V", "g", "+", "=", ">", "(", ")"], symbols.Select(FormulaContext.ClassOf));
    }

    [Fact]
    public void ParenthesisThatClosesWinsOverTheLetterC()
    {
        Assert.NotNull(FormulaContext.Default);

        // "2(x−1)=4" com o "(" lido como "c" (55%) e o parêntese em segundo (40%).
        List<SymbolHypothesis> symbols =
        [
            Read(0, 0, 10, 20, ("2", 0.99)),
            Read(14, -2, 18, 22, ("c", 0.55), ("(", 0.40)),
            Read(22, 8, 32, 20, ("x", 0.99)),
            Read(36, 13, 44, 14, ("−", 0.99)),
            Read(48, 0, 50, 20, ("1", 0.99)),
            Read(54, -2, 58, 22, (")", 0.95)),
            Read(62, 9, 70, 15, ("=", 0.99)),
            Read(74, 0, 84, 20, ("4", 0.99)),
        ];

        IReadOnlyList<SymbolHypothesis> reranked = FormulaContext.Default.Rerank(LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default)
            ?? throw new InvalidOperationException("o contexto deveria mudar a leitura");

        Assert.Equal("2(x−1)=4", MathText.Format(LayoutParser.Parse(reranked)));
        Assert.True(reranked[1].IsConfident(RecognitionOptions.Default));
    }

    [Fact]
    public void AParenthesisThatNothingClosesIsTheLetterC()
    {
        Assert.NotNull(FormulaContext.Default);

        // "NaCl": o "C" lido como "(" e nada fecha depois dele.
        List<SymbolHypothesis> symbols =
        [
            Read(0, 0, 20, 40, ("N", 0.99)),
            Read(24, 18, 40, 40, ("a", 0.99)),
            Read(46, 0, 64, 40, ("(", 0.60), ("C", 0.35)),
            Read(70, 0, 74, 40, ("l", 0.90)),
        ];
        IReadOnlyList<SymbolHypothesis> reranked = FormulaContext.Default.Rerank(LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default)
            ?? symbols;
        Assert.Equal("NaCl", MathText.Format(LayoutParser.Parse(reranked)));

        // Sozinho, um "(" também não é fórmula.
        List<SymbolHypothesis> lone = [Read(0, 0, 18, 40, ("(", 0.60), ("C", 0.35))];
        IReadOnlyList<SymbolHypothesis> read = FormulaContext.Default.Rerank(LayoutParser.Parse(lone), lone, RecognitionOptions.Default) ?? lone;
        Assert.Equal("C", read[0].BestShape);
    }

    [Fact]
    public void ASymbolAloneKeepsTheReadingOfTheClassifier()
    {
        List<SymbolHypothesis> symbols = [Read(0, 0, 10, 20, ("q", 0.55), ("9", 0.44))];

        Assert.Null(FormulaContext.Default?.Rerank(LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default));
    }

    [Fact]
    public void ContextAloneDoesNotConvertAWeakReading()
    {
        Assert.NotNull(FormulaContext.Default);

        // O parêntese só tem 6% no classificador: o contexto pode preferi-lo, mas ele não vira certeza.
        List<SymbolHypothesis> symbols =
        [
            Read(0, 0, 10, 20, ("2", 0.99)),
            Read(14, -2, 18, 22, ("c", 0.50), ("f", 0.30), ("(", 0.06)),
            Read(22, 8, 32, 20, ("x", 0.99)),
            Read(36, 13, 44, 14, ("−", 0.99)),
            Read(48, 0, 50, 20, ("1", 0.99)),
            Read(54, -2, 58, 22, (")", 0.95)),
        ];

        IReadOnlyList<SymbolHypothesis> reranked = FormulaContext.Default.Rerank(LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default)
            ?? symbols;

        SymbolHypothesis paren = reranked[1];
        Assert.True(paren.BestShape != "(" || !paren.IsConfident(RecognitionOptions.Default));
    }

    [Fact]
    public void TheRecognizerUsesTheContextOnTheBoard()
    {
        if (NeuralShapeClassifier.CreateDefault() is not { } neural)
        {
            return;
        }

        // Com o contexto desligado e ligado, uma expressão comum continua lida igual (o contexto não atrapalha).
        Stroke[] strokes =
        [
            Line(0, 0, 0, 40, 0),                       // 1
            Line(20, 20, 50, 20, 300), Line(35, 5, 35, 35, 600), // +
            Line(60, 0, 60, 40, 900),                   // 1
        ];
        string Read(RecognitionOptions options)
        {
            var document = new BoardDocument();
            var history = new CommandHistory(document);
            foreach (Stroke stroke in strokes)
            {
                history.Execute(DocumentCommands.AddStroke(stroke));
            }

            return string.Join(" ", new ExpressionRecognizer(neural, options).Recognize(RegionSnapshot.Capture(document, Everything))
                .Expressions.Select(e => MathText.Format(e.Root)));
        }

        Assert.Equal(Read(RecognitionOptions.Default with { UseFormulaContext = false }), Read(RecognitionOptions.Default));
    }

    [Fact]
    public void AlternativesStartWithTheBestAndCoverTheSameStrokes()
    {
        if (NeuralShapeClassifier.CreateDefault() is not { } neural)
        {
            return;
        }

        Stroke[] strokes = [Line(0, 0, 0, 60, 0), Line(36, 0, 36, 60, 300), Line(0, 30, 44, 30, 600)];
        var grouper = new StrokeGrouper(neural);
        var alternatives = grouper.Alternatives(strokes, [], 4);

        Assert.Equal(grouper.Group(strokes, []).Select(h => h.BestShape), alternatives[0].Symbols.Select(h => h.BestShape));
        Assert.InRange(alternatives.Count, 2, 4);
        Assert.All(alternatives, a => Assert.Equal(strokes.Select(s => s.Id).ToHashSet(), a.Symbols.SelectMany(h => h.StrokeIds).ToHashSet()));
    }

    [Fact]
    public void ContextCanPreferTheLetterThatTheAppMergesIntoADigit()
    {
        // "I=F·Δt": o "I" chega como "1", com a letra guardada como variante.
        SymbolHypothesis one = Read(0, 0, 4, 40, ("1", 0.95));
        one = new SymbolHypothesis(one.Strokes, [one.Candidates[0] with { Variants = [("I", 0.6)] }]);
        List<SymbolHypothesis> symbols = [one, Read(14, 16, 34, 26, ("=", 0.99)), Read(44, 0, 64, 40, ("F", 0.99)), Read(70, 18, 72, 20, ("·", 0.99)),
            Read(80, 0, 100, 40, ("Δ", 0.99)), Read(104, 0, 116, 40, ("t", 0.99))];

        var reranked = FormulaContext.Default!.Rerank(LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default with { ContextLetters = true }) ?? symbols;
        Assert.Contains(reranked[0].Candidates, c => c.ShapeClass == "I");
    }

    private static SymbolHypothesis Read(double left, double top, double right, double bottom, params (string Label, double P)[] readings) =>
        new([Stroke.Create([new InkPoint(left, top, (long)(left * 10)), new InkPoint(right, bottom, (long)(left * 10) + 5)], StrokeKind.Formula)],
            [.. readings.Select(r => new ShapeCandidate(r.Label, -Math.Log(r.P), false, r.P))]);

    private static Stroke Polyline(long start, params (double X, double Y)[] corners) =>
        Stroke.Create([.. corners.Zip(corners.Skip(1)).SelectMany((segment, k) => Enumerable.Range(0, 8).Select(i => new InkPoint(
            segment.First.X + ((segment.Second.X - segment.First.X) * i / 8), segment.First.Y + ((segment.Second.Y - segment.First.Y) * i / 8),
            start + (k * 64) + (i * 8)))), new InkPoint(corners[^1].X, corners[^1].Y, start + (corners.Length * 64))], StrokeKind.Formula);

    private static Stroke Line(double x1, double y1, double x2, double y2, long time) =>
        Stroke.Create([.. Enumerable.Range(0, 21).Select(i => new InkPoint(x1 + ((x2 - x1) * i / 20), y1 + ((y2 - y1) * i / 20), time + (i * 8)))], StrokeKind.Formula);
}
