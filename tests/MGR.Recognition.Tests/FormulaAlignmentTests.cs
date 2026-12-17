using System.Collections.Immutable;
using System.Diagnostics;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class FormulaAlignmentTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AlignsARowInSpatialOrder(bool neural)
    {
        Stroke one = Line(0, 0, 0, 30, 800);
        Stroke across = Line(14, 15, 36, 15, 500);
        Stroke down = Line(25, 3, 25, 27, 200);
        Stroke zero = Oval(55, 15, 9, 15, 0);
        Stroke[] ink = [zero, down, across, one];
        MathNode expected = Row(Symbol("1"), Symbol("+"), Symbol("0"));

        FormulaAlignmentResult result = Align(expected, ink, Classifier(neural));

        AssertGroups(result, ("1", [one]), ("+", [across, down]), ("0", [zero]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlacesTheExponentAboveAndTheSubscriptBelow(bool neural)
    {
        Stroke body = Oval(10, 18, 10, 18, 800);
        Stroke upper = Line(29, -12, 29, 2, 600);
        Stroke lower = Line(29, 28, 29, 42, 0);
        MathNode expected = new ScriptNode(Symbol("0"), Symbol("1"), Symbol("1"));

        FormulaAlignmentResult result = Align(expected, [lower, upper, body], Classifier(neural));

        AssertGroups(result, ("0", [body]), ("1", [upper]), ("1", [lower]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlacesNumeratorAndDenominatorAroundTheirBar(bool neural)
    {
        Stroke numerator = Line(21, 0, 21, 18, 300);
        Stroke bar = Line(2, 24, 40, 26, 800);
        Stroke denominator = Line(21, 32, 21, 50, 0);
        MathNode expected = new FractionNode(Symbol("1"), Symbol("1"), []);

        FormulaAlignmentResult result = Align(expected, [denominator, numerator, bar], Classifier(neural));

        AssertGroups(result, ("1", [numerator]), ("−", [bar]), ("1", [denominator]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void JoinsTheTwoSeparateStrokesOfEquals(bool neural)
    {
        Stroke one = Line(0, 0, 0, 30, 0);
        Stroke upper = Line(13, 10, 37, 10, 200);
        Stroke lower = Line(13, 19, 37, 19, 800);
        Stroke zero = Oval(55, 15, 9, 15, 500);
        MathNode expected = Row(Symbol("1"), Symbol("="), Symbol("0"));

        FormulaAlignmentResult result = Align(expected, [one, upper, zero, lower], Classifier(neural));

        AssertGroups(result, ("1", [one]), ("=", [upper, lower]), ("0", [zero]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AlignsEvenWhenTheClassifierReadsAnotherSymbol(bool neural)
    {
        Stroke body = Oval(8, 16, 8, 16, 600);
        Stroke across = Line(25, 16, 45, 16, 0);
        Stroke down = Line(35, 6, 35, 26, 200);
        Stroke one = Line(56, 0, 56, 32, 400);
        // O primeiro desenho parece um zero, mesmo quando a fórmula pede um sete.
        MathNode expected = Row(Symbol("7"), Symbol("+"), Symbol("1"));
        ISymbolClassifier classifier = Classifier(neural);
        Assert.NotEqual("7", classifier.ClassifyBatch([[body.Points]])[0][0].ShapeClass);

        FormulaAlignmentResult result = Align(expected, [body, across, down, one], classifier);

        AssertGroups(result, ("7", [body]), ("+", [across, down]), ("1", [one]));
        Assert.True(result.Symbols[0].Confidence < result.Symbols[1].Confidence);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SeparatesTheMultiplicationDotFromTheLateDotOfI(bool neural)
    {
        Stroke stem = Line(0, 11, 1, 30, 0);
        Stroke times = Mark(15, 19, 200);
        Stroke one = Line(29, 1, 29, 30, 400);
        Stroke dotOfI = Mark(0, 3, 900);
        MathNode expected = Row(Symbol("i"), Symbol("·"), Symbol("1"));

        FormulaAlignmentResult result = Align(expected, [stem, times, one, dotOfI], Classifier(neural));

        AssertGroups(result, ("i", [stem, dotOfI]), ("·", [times]), ("1", [one]));
    }

    [Fact]
    public void KeepsALateTCrossingWithItsStemEvenWithPoorReadings()
    {
        Stroke stem = Line(10, 0, 10, 26, 0);
        Stroke one = Line(25, 0, 25, 26, 200);
        Stroke cross = Line(1, 7, 19, 7, 500);
        var classifier = new FakeClassifier(_ => []);

        FormulaAlignmentResult result = Align(Row(Symbol("t"), Symbol("1")), [stem, one, cross], classifier);

        AssertGroups(result, ("t", [stem, cross]), ("1", [one]));
    }

    [Fact]
    public void AllowsFourStrokesForOneSymbol()
    {
        Stroke left = Line(0, 0, 0, 24, 0);
        Stroke middle = Line(7, 0, 7, 24, 200);
        Stroke right = Line(14, 0, 14, 24, 800);
        Stroke connector = Line(0, 1, 14, 1, 600);
        Stroke one = Line(32, 0, 32, 24, 400);
        var classifier = new FakeClassifier(drawing => drawing.Count == 4 ? [Candidate("m", 0.95)] : ReadShape(drawing));

        FormulaAlignmentResult result = Align(Row(Symbol("m"), Symbol("1")), [left, middle, one, connector, right], classifier);

        AssertGroups(result, ("m", [left, middle, right, connector]), ("1", [one]));
    }

    [Fact]
    public void BreaksAnExactTieByTimeAndReportsLowerConfidence()
    {
        Stroke earlier = Line(0, 0, 0, 20, 0);
        Stroke later = Line(0, 0, 0, 20, 200);
        var classifier = new FakeClassifier(_ => [Candidate("1", 1)]);

        FormulaAlignmentResult result = Align(Row(Symbol("1"), Symbol("1")), [later, earlier], classifier);

        AssertGroups(result, ("1", [earlier]), ("1", [later]));
        Assert.InRange(result.Confidence, 0.1, 0.5);
    }

    [Theory]
    [InlineData("C", "c")]
    [InlineData("v", "V")]
    [InlineData("o", "0")]
    [InlineData("1", "I")]
    [InlineData("×", "X")]
    public void TreatsMergedShapesAsEquivalentWithoutChangingTheExpectedSymbol(string expected, string reading)
    {
        SymbolNode symbol = Symbol(expected);
        Stroke sample = Line(0, 0, 10, 15, 0);
        var classifier = new FakeClassifier(_ => [Candidate(reading, 0.64)]);

        AlignedFormulaSymbol match = Assert.Single(Align(symbol, [sample], classifier).Symbols);

        Assert.Same(symbol, match.Expected);
        Assert.Equal(0.8, match.Confidence, 8);
    }

    [Fact]
    public void RejectsImpossibleStrokeCountsWithoutClassifying()
    {
        Stroke one = Line(0, 0, 0, 30, 0);
        var classifier = new FakeClassifier(ReadShape);

        Assert.Null(FormulaAlignment.Align(Row(Symbol("1"), Symbol("0")), [one], classifier));
        Assert.Null(FormulaAlignment.Align(Symbol("="), [one], classifier));
        Assert.Null(FormulaAlignment.Align(Symbol("1"), [one, one, one, one, one], classifier));
        Assert.Equal(0, classifier.BatchCount);
    }

    [Fact]
    public void RequiresAFlatStrokeForTheFractionBar()
    {
        Stroke one = Line(0, 0, 0, 14, 0);
        Stroke slope = Line(0, 20, 18, 37, 200);
        Stroke two = Line(0, 42, 0, 56, 400);
        MathNode expected = new FractionNode(Symbol("1"), Symbol("1"), []);

        Assert.Null(FormulaAlignment.Align(expected, [one, slope, two], Classifier(false)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AlignsFortyStrokesQuickly(bool neural)
    {
        var expected = new RowNode([.. Enumerable.Range(0, 20).Select(i => (MathNode)Symbol(i % 2 == 0 ? "x" : "+"))]);
        var ink = new List<Stroke>();
        for (int i = 0; i < 20; i++)
        {
            double x = 38 * i;
            long start = 450 * i;
            if (i % 2 == 0)
            {
                ink.Add(Line(x, 4, x + 25, 28, start));
                ink.Add(Line(x + 25, 4, x, 28, start + 200));
            }
            else
            {
                ink.Add(Line(x, 16, x + 25, 16, start));
                ink.Add(Line(x + 12, 4, x + 12, 28, start + 200));
            }
        }

        ISymbolClassifier classifier = Classifier(neural);
        classifier.ClassifyBatch([[ink[0].Points, ink[1].Points]]);
        var stopwatch = Stopwatch.StartNew();
        FormulaAlignmentResult result = Align(expected, ink, classifier);
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Alinhamento levou {stopwatch.Elapsed}.");
        AssertGroups(result, expected.Children.Cast<SymbolNode>().Select((symbol, i) => (symbol.Value, new[] { ink[2 * i], ink[(2 * i) + 1] })).ToArray());
        if (classifier is FakeClassifier fake)
        {
            Assert.Equal(2, fake.BatchCount);
        }
    }

    private static FormulaAlignmentResult Align(MathNode expected, IReadOnlyList<Stroke> ink, ISymbolClassifier classifier)
    {
        FormulaAlignmentResult? result = FormulaAlignment.Align(expected, ink, classifier);
        Assert.NotNull(result);
        Assert.InRange(result.Confidence, 0, 1);
        return result;
    }

    private static void AssertGroups(FormulaAlignmentResult result, params (string Symbol, Stroke[] Strokes)[] expected)
    {
        Assert.Equal<string>(expected.Select(group => group.Symbol), result.Symbols.Select(match => match.Expected.Value));
        for (int i = 0; i < expected.Length; i++)
        {
            AlignedFormulaSymbol match = result.Symbols[i];
            Assert.Equal<Guid>(expected[i].Strokes.Select(s => s.Id.Value).Order(), match.Strokes.Select(s => s.Id.Value).Order());
            Assert.InRange(match.Confidence, 0, 1);
        }
    }

    private static SymbolNode Symbol(string value) => new(value, SymbolRole.Other, []);

    private static RowNode Row(params MathNode[] children) => new([.. children]);

    private static Stroke Line(double x1, double y1, double x2, double y2, long start) => Stroke.Create(
        Enumerable.Range(0, 15).Select(i => new InkPoint(x1 + ((x2 - x1) * i / 14), y1 + ((y2 - y1) * i / 14), start + (10 * i))),
        StrokeKind.Formula);

    private static Stroke Mark(double x, double y, long start) => Stroke.Create([new InkPoint(x, y, start)], StrokeKind.Formula);

    private static Stroke Oval(double x, double y, double rx, double ry, long start) => Stroke.Create(
        Enumerable.Range(0, 36).Select(i =>
        {
            double angle = (-Math.PI / 2) - (2 * Math.PI * i / 35);
            return new InkPoint(x + (rx * Math.Cos(angle)), y + (ry * Math.Sin(angle)), start + (5 * i));
        }), StrokeKind.Formula);

    private static ISymbolClassifier Classifier(bool neural) => neural
        ? NeuralShapeClassifier.CreateDefault() ?? throw new InvalidOperationException("O modelo embutido não carregou.")
        : new FakeClassifier(ReadShape);

    private static ShapeCandidate Candidate(string label, double probability) => new(label, -Math.Log(probability), false, probability);

    private static ImmutableArray<ShapeCandidate> ReadShape(IReadOnlyList<IReadOnlyList<InkPoint>> drawing)
    {
        Bounds[] bounds = [.. drawing.Select(Bounds.FromPoints)];
        string label = bounds switch
        {
            [var a] when a.Width == 0 && a.Height == 0 => ShapeClasses.Dot,
            [var a] when a.Width > 2 * a.Height => ShapeClasses.HorizontalLine,
            [var a] when a.Height > 3 * a.Width => "1",
            [var a] when a.Height > 0 && a.Width > 0 => "0",
            [var a, var b] when a.Width == 0 && a.Height == 0 || b.Width == 0 && b.Height == 0 => "i",
            [var a, var b] when a.Height == 0 && b.Height == 0 => ShapeClasses.EqualsSign,
            [var a, var b] when a.Height == 0 || b.Height == 0 => ShapeClasses.Plus,
            [_, _] => "x",
            _ => ShapeCandidate.Junk,
        };
        return [Candidate(label, 0.96)];
    }

    private sealed class FakeClassifier(Func<IReadOnlyList<IReadOnlyList<InkPoint>>, ImmutableArray<ShapeCandidate>> classify) : ISymbolClassifier
    {
        public int BatchCount { get; private set; }

        public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings)
        {
            BatchCount++;
            return [.. drawings.Select(classify)];
        }
    }
}