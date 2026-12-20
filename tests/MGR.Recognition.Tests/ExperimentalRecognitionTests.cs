using System.Collections.Immutable;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.SecondOpinion;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class ExperimentalRecognitionTests
{
    private static readonly RecognitionOptions Experimental = new() { Experimental = true, UseFormulaContext = false };

    private static InkPoint[] Path(double x) => [new(x, 0, 0), new(x + 9, 20, 1), new(x + 17, 2, 2)];

    private sealed class Ambiguous : ISymbolClassifier
    {
        public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings) =>
            [.. drawings.Select(d => Candidates(d[0][0].X))];

        public static ImmutableArray<ShapeCandidate> Candidates(double x) =>
            [new(x < 20 ? "8" : x < 40 ? "2" : "3", 0.51, false, 0.6),
                new(x < 20 ? "1" : x < 40 ? "4" : "5", 0.92, false, 0.4)];
    }

    [Fact]
    public void OrderedPathSeparatesOppositeMovementsAndRequiresBothLabels()
    {
        var sample = PersonalSample.Create("1", [Path(0)]);
        var profile = new HandwritingProfile([sample]);
        var partial = new TrajectoryClassifier(new Ambiguous(), profile);
        Assert.Equal("8", partial.ClassifyBatch([[Path(0)]])[0][0].ShapeClass);
        var full = new TrajectoryClassifier(new Ambiguous(), profile.Add(PersonalSample.Create("8", [Path(0).Reverse()])));
        var corrected = full.ClassifyBatch([[Path(5)]])[0];
        Assert.Equal("1", corrected[0].ShapeClass);
        Assert.Equal(1, corrected.Sum(c => c.Probability), 8);
        Assert.Equal("8", full.ClassifyBatch([[Path(0).Reverse().ToArray()]])[0][0].ShapeClass);
    }

    [Fact]
    public void LocalCorrectionRequiresANearbyExampleAndCanBeDisabled()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var example = Stroke.Create(Path(0), StrokeKind.Formula);
        var query = Stroke.Create(Path(1).Select(p => p with { Y = p.Y + 50 }), StrokeKind.Formula);
        history.Execute(DocumentCommands.AddStroke(example));
        history.Execute(DocumentCommands.AddStroke(query));
        history.Execute(DocumentCommands.ChooseReading(document, [example.Id], "1"));
        var area = RegionSnapshot.Capture(document, query.Bounds);
        var context = RegionSnapshot.Capture(document, example.Bounds.Union(query.Bounds));
        var current = new ExpressionRecognizer(new Ambiguous(), Experimental);
        var off = new ExpressionRecognizer(new Ambiguous(), Experimental with { UseNearbyCorrections = false });
        Assert.Equal("8", MathText.Format(Assert.Single(off.Recognize(area, context).Expressions).Root));
        Assert.Equal("8", MathText.Format(Assert.Single(current.Recognize(area).Expressions).Root));
        Assert.Equal("1", MathText.Format(Assert.Single(current.Recognize(area, context).Expressions).Root));
        history.Undo();
        Assert.False(context.IsCurrent(document));
    }

    [Fact]
    public void SameContourAtTwoHeightsReadsNineThenQWithTheBundledModel()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach ((int x, int top) in new[] { (0, 0), (60, 42) })
        {
            var stroke = Stroke.Create([new(x + 38, top + 1, 0), new(x + 15, top, 10), new(x + 3, top + 6, 20),
                new(x, top + 19, 30), new(x + 4, top + 30, 40), new(x + 13, top + 32, 50), new(x + 27, top + 24, 60),
                new(x + 38, top + 1, 70), new(x + 37, top + 43, 80), new(x + 37, top + 88, 90)], StrokeKind.Formula);
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var recognizer = new ExpressionRecognizer(NeuralShapeClassifier.CreateDefault()!, Experimental with { UseFormulaContext = true });
        var result = recognizer.Recognize(RegionSnapshot.Capture(document, new Bounds(-10, -10, 200, 200)));
        Assert.Equal("9q", MathText.Format(Assert.Single(result.Expressions).Root));
    }

    [Fact]
    public void ReadersCanRecoverAFractionWhoseNumeratorTouchesTheBar()
    {
        var symbols = new[]
        {
            FractionInk.Symbol(12, 0, 18, 31),
            FractionInk.Symbol(0, 30, 30, 30),
            FractionInk.Symbol(7, 34, 25, 61),
        };
        var basis = new RecognizedExpression(ExpressionStatus.Confident, LayoutParser.Parse(symbols), [.. symbols], new Bounds(0, 0, 30, 61));
        Assert.IsNotType<FractionNode>(basis.Root);
        FormulaReading agreed = new(@"\frac{1}{2}", 1);
        var aligned = FormulaAlignment.Align(LatexReading.TryParse(agreed.Latex)!, [.. symbols.SelectMany(s => s.Strokes)], new FractionInk());
        Assert.NotNull(aligned);
        Assert.All(aligned.Symbols, s => Assert.True(s.Confidence >= SecondOpinionJudge.MinAlignment));
        var recovered = SecondOpinionJudge.Combine(basis, [[agreed], [agreed]], new FractionInk(), Experimental);
        Assert.True(recovered is not null, basis.ToString());
        var fraction = Assert.IsType<FractionNode>(recovered.Root);
        Assert.Equal(symbols[0].StrokeIds.AsEnumerable(), fraction.Numerator.SourceStrokes());
        Assert.Equal(symbols[2].StrokeIds.AsEnumerable(), fraction.Denominator.SourceStrokes());
        Assert.Equal(symbols[1].StrokeIds.AsEnumerable(), fraction.BarStrokes.AsEnumerable());
        Assert.Contains(recovered.UncertainSymbols(Experimental), s => s.StrokeIds.Contains(fraction.BarStrokes[0]));
    }

    private sealed class FractionInk : ISymbolClassifier
    {
        public static SymbolHypothesis Symbol(int x, int y, int endX, int endY) =>
            new([Stroke.Create([new(x, y, 0), new(endX, endY, 1)], StrokeKind.Formula)], Read(y));

        private static ImmutableArray<ShapeCandidate> Read(double y) =>
            [new(y == 0 ? "1" : y == 30 ? "−" : "2", 0.01, false, 0.99)];

        public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings) =>
            [.. drawings.Select(d => Read(d[0][0].Y))];
    }

    [Fact]
    public void ThreeDifferentErrorsCanProduceANewCorrectReading()
    {
        SymbolHypothesis[] symbols = [.. Enumerable.Range(0, 3).Select(n => n * 23).Select(x =>
            new SymbolHypothesis([Stroke.Create(Path(x), StrokeKind.Formula)], Ambiguous.Candidates(x)))];
        var basis = new RecognizedExpression(ExpressionStatus.Confident, LayoutParser.Parse(symbols), [.. symbols], new Bounds(0, 0, 63, 20));
        Assert.Equal("823", MathText.Format(basis.Root));
        var mixed = SecondOpinionJudge.Combine(basis, [[new("143", 1)], [new("125", 1)]], new Ambiguous(), Experimental);
        Assert.NotNull(mixed);
        Assert.Equal("123", MathText.Format(mixed.Root));
        Assert.Equal(ExpressionStatus.Uncertain, mixed.Status);
        Assert.Equal(basis.Root.SourceStrokes(), mixed.Root.SourceStrokes());
        Assert.Null(SecondOpinionJudge.Combine(basis, [[], []], new Ambiguous(), Experimental));
        var locked = basis with { Symbols = [new(symbols[0].Strokes, symbols[0].Candidates, "8"), .. symbols.Skip(1)] };
        Assert.Null(SecondOpinionJudge.Combine(locked, [[new("123", 1)], [new("123", 1)]], new Ambiguous(), Experimental));
    }

    [Fact]
    public void PersonalTrajectoryBreaksALocalTieOnlyWithEvidenceForBothClasses()
    {
        var profile = new HandwritingProfile([PersonalSample.Create("1", [Path(0)])]);
        var document = new BoardDocument();
        var stroke = Stroke.Create(Path(0), StrokeKind.Formula);
        new CommandHistory(document).Execute(DocumentCommands.AddStroke(stroke));
        var snapshot = RegionSnapshot.Capture(document, stroke.Bounds);
        RecognizedExpression Read(HandwritingProfile examples, bool combined)
        {
            var classifier = new TrajectoryClassifier(new Ambiguous(), examples);
            return Assert.Single(new ExpressionRecognizer(classifier, Experimental,
                jury: combined ? [new FixedReader("1", 1), new FixedReader(null, 1)] : []).Recognize(snapshot).Expressions);
        }

        Assert.Equal("8", MathText.Format(Read(profile, false).Root));
        var full = profile.Add(PersonalSample.Create("8", [Path(0).Reverse()]));
        var own = Read(full, false);
        Assert.Equal("1", MathText.Format(own.Root));
        Assert.Equal(ExpressionStatus.Uncertain, own.Status);
        Assert.Equal(stroke.Id, Assert.Single(own.Root.SourceStrokes()));
        Assert.Equal("1", MathText.Format(Read(full, true).Root));
    }

    [Theory]
    [InlineData(true, true, 78, 1)]
    [InlineData(false, true, 78, 2)]
    [InlineData(true, false, 78, 2)]
    [InlineData(true, true, 200, 2)]
    public void WholeReadingRequiresTwoReadersAndNearbyParts(bool enabled, bool both, int lastX, int expectedParts)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke[] strokes = [.. new[] { 0, 22, lastX }.Select(x => Stroke.Create(Path(x), StrokeKind.Formula))];
        foreach (var stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var config = Experimental with { CompareWholeExpression = enabled };
        var recognizer = new ExpressionRecognizer(new LineInk(), config,
            jury: [new FixedReader("1+3", 3), new FixedReader(both ? "1+3" : null, 3)]);
        var snapshot = RegionSnapshot.Capture(document, new Bounds(-10, -10, 250, 50));
        var expressions = recognizer.Recognize(snapshot).Expressions;
        Assert.Equal(expectedParts, expressions.Length);
        Assert.Equal(strokes.Select(s => s.Id).OrderBy(s => s.Value),
            expressions.SelectMany(e => e.Root.SourceStrokes()).OrderBy(s => s.Value));
        if (expectedParts == 1)
        {
            Assert.Equal("1+3", MathText.Format(expressions[0].Root));
            Assert.Equal(ExpressionStatus.Uncertain, expressions[0].Status);
            Assert.NotEmpty(expressions[0].UncertainSymbols(config));
        }

        history.Execute(DocumentCommands.ChooseReading(document, [strokes[2].Id], "2"));
        Assert.Equal(2, recognizer.Recognize(RegionSnapshot.Capture(document, snapshot.Area)).Expressions.Length);
    }

    [Fact]
    public void RejectsUnsupportedReplacementEvenWithTwoIdenticalVotes()
    {
        var classifier = new LineInk();
        var sym = Enumerable.Range(0, 3).Select(i => Path(22 * i)).Select(points =>
            new SymbolHypothesis([Stroke.Create(points, StrokeKind.Formula)], classifier.ClassifyBatch([[points]])[0])).ToImmutableArray();
        var app = new RecognizedExpression(ExpressionStatus.Confident, LayoutParser.Parse(sym), sym, new Bounds(0, 0, 61, 20));
        FormulaReading unsupported = new("1+7", 1);
        var result = SecondOpinionJudge.Combine(app, [[unsupported], [unsupported]], classifier, Experimental) ?? app;
        Assert.Equal("1+2", MathText.Format(result.Root));
    }

    private sealed class FixedReader(string? text, int count) : IFormulaReader
    {
        public string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) => strokes.Count == count ? text : null;
    }

    [Fact]
    public void DifferentStrokeCountsRequireRepeatedStrongEvidence()
    {
        var other = Path(0).Reverse().ToArray();
        var examples = new HandwritingProfile([]);
        for (int i = 0; i < 3; i++)
        {
            examples = examples.Add(PersonalSample.Create("1", [Path(i)]))
                .Add(PersonalSample.Create("8", [other.Take(2), other.Skip(1)]));
            var profile = new TrajectoryClassifier(new Ambiguous(), examples);
            Assert.Equal(0, profile.Preference("4", "1", [Path(0)]));
            if (i < 2)
            {
                Assert.Equal(0, profile.Preference("8", "1", [Path(0)]));
            }
            else
            {
                Assert.True(profile.Preference("8", "1", [Path(0)]) > 0);
            }
        }
    }

    private sealed class LineInk : ISymbolClassifier
    {
        public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings) =>
            [.. drawings.Select(d => Read(d[0][0].X))];

        private static ImmutableArray<ShapeCandidate> Read(double x) => x < 40
            ? [new(x < 20 ? "1" : "+", 0.01, false, 0.99)]
            : [new("2", 0.51, false, 0.6), new("3", 0.92, false, 0.4)];
    }
}
