using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class StrokeGrouperTests
{
    [Fact]
    public void GroupsCrossingSegmentsSampledOnlyAtTheirEndpoints()
    {
        Stroke first = Line(0, 0, 20, 20, 0);
        Stroke second = Line(20, 0, 0, 20, 10);
        var grouper = new StrokeGrouper(RecognizerForCross(first, second));

        Assert.Equal(0, StrokeGrouper.PolylineDistance(first, second, goodEnough: 2));
        SymbolHypothesis cross = Assert.Single(grouper.Group([first, second], []));
        Assert.Equal(ShapeClasses.X, cross.BestShape);
        Assert.Equal<StrokeId>([first.Id, second.Id], cross.StrokeIds);
    }

    [Theory]
    [InlineData(10, 20, 0)]
    [InlineData(20, 30, 0)]
    [InlineData(25, 35, 5)]
    public void MeasuresCollinearSegments(double start, double end, double distance)
    {
        Stroke first = Line(0, 0, 20, 0, 0);
        Stroke second = Line(start, 0, end, 0, 10);

        Assert.Equal(distance, StrokeGrouper.PolylineDistance(first, second, goodEnough: 0));
    }

    [Fact]
    public void DistantSixtyFirstStrokeDoesNotSplitACross()
    {
        Stroke first = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(10, 10, 1), new InkPoint(20, 20, 2)], StrokeKind.Formula);
        Stroke second = Line(20, 0, 0, 20, 10);
        var grouper = new StrokeGrouper(RecognizerForCross(first, second));
        Stroke[] distant = [.. Enumerable.Range(1, 59).Select(i => Line(i * 100, 0, (i * 100) + 20, 20, (i + 1) * 10))];
        Stroke[] sixty = [first, .. distant.Take(58), second];

        IReadOnlyList<SymbolHypothesis> initial = grouper.Group(sixty, []);
        IReadOnlyList<SymbolHypothesis> expanded = grouper.Group([.. sixty, distant[^1]], []);

        Assert.Equal(59, initial.Count);
        Assert.Equal(60, expanded.Count);
        Assert.Equal<StrokeId>([first.Id, second.Id], Assert.Single(initial, h => h.BestShape == ShapeClasses.X).StrokeIds);
        Assert.Equal<StrokeId>([first.Id, second.Id], Assert.Single(expanded, h => h.BestShape == ShapeClasses.X).StrokeIds);
    }

    [Theory]
    [InlineData(30, 3)] // Excede o orçamento de grupos candidatos (4096).
    [InlineData(30, 2)] // Excede o orçamento de transições da busca.
    [InlineData(61, 3)] // Excede o limite de traços por componente.
    public void LeavesOnlyTheOverBudgetComponentUncertain(int strokeCount, int maxStrokesPerSymbol)
    {
        Stroke first = Line(0, 0, 20, 20, 0);
        Stroke second = Line(20, 0, 0, 20, 10);
        RecognitionOptions options = RecognitionOptions.Default with { MaxStrokesPerSymbol = maxStrokesPerSymbol };
        var grouper = new StrokeGrouper(RecognizerForCross(first, second), options);
        Stroke[] dense = [.. Enumerable.Range(0, strokeCount).Select(i => Line(100, 0, 120, 20, (i + 2) * 10))];

        IReadOnlyList<SymbolHypothesis> result = grouper.Group([first, .. dense, second], []);

        Assert.Equal(2, result.Count);
        SymbolHypothesis cross = Assert.Single(result, h => h.IsConfident(options));
        Assert.Equal(ShapeClasses.X, cross.BestShape);
        Assert.Equal<StrokeId>([first.Id, second.Id], cross.StrokeIds);
        SymbolHypothesis uncertain = Assert.Single(result, h => !h.IsConfident(options));
        Assert.Empty(uncertain.Candidates);
        Assert.Equal(dense.Select(s => s.Id), uncertain.StrokeIds);
    }

    [Fact]
    public void CrossingStrokesReadAsJunkTogetherStaySeparate()
    {
        // Cada traço sozinho é uma leitura forte; juntos, o modelo vê um rabisco (lixo 77%).
        Stroke stem = Dense(20, 0, 20, 40, 0);
        Stroke bar = Dense(0, 20, 40, 20, 500);
        var classifier = new ByStrokeCount(
            single: [new ShapeCandidate("1", 0.05, false, 0.95), new ShapeCandidate("7", 3, false, 0.05)],
            pair: [new ShapeCandidate(ShapeCandidate.Junk, 0.26, false, 0.77), new ShapeCandidate("+", 1.47, false, 0.23)]);

        IReadOnlyList<SymbolHypothesis> result = new StrokeGrouper(classifier).Group([stem, bar], []);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void StrokeTouchingABarIsNotJoinedIntoAHarpoon()
    {
        // Um "1" encostado na ponta da barra: juntos, o modelo vê uma meia-seta (92%).
        Stroke stem = Dense(20, 0, 20, 40, 0);
        Stroke bar = Dense(20, 40, 60, 40, 500);
        var classifier = new ByStrokeCount(
            single: [new ShapeCandidate("1", 0.03, false, 0.97), new ShapeCandidate("7", 3, false, 0.03)],
            pair: [new ShapeCandidate("⇀", 0.08, false, 0.92), new ShapeCandidate("+", 2.5, false, 0.08)]);

        IReadOnlyList<SymbolHypothesis> result = new StrokeGrouper(classifier).Group([stem, bar], []);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void TwoDashesTouchingEndToEndStaySeparate()
    {
        // O traço do "=" encostado na ponta da barra de fração: juntos parecem um "−" mais comprido.
        Stroke dash = Dense(0, 20, 20, 20, 0);
        Stroke bar = Dense(20, 21, 70, 21, 500);
        var classifier = new ByStrokeCount(
            single: [new ShapeCandidate("−", 0.01, false, 0.99)],
            pair: [new ShapeCandidate("−", 0.03, false, 0.97)]);

        IReadOnlyList<SymbolHypothesis> result = new StrokeGrouper(classifier).Group([dash, bar], []);

        Assert.Equal(2, result.Count);
    }

    private static Stroke Dense(double x1, double y1, double x2, double y2, long time) =>
        Stroke.Create([.. Enumerable.Range(0, 21).Select(i => new InkPoint(x1 + ((x2 - x1) * i / 20), y1 + ((y2 - y1) * i / 20), time + i))], StrokeKind.Formula);

    [Fact]
    public void ReadingsKeptInMemoryHaveALimit()
    {
        // Cada traço novo cria chaves novas; numa lousa aberta por horas, o cache não pode só crescer.
        ShapeCandidate[] any = [new ShapeCandidate("1", 0.1, false)];
        var grouper = new StrokeGrouper(new ByStrokeCount(any, any));
        for (int i = 0; i < StrokeGrouper.MaxCachedReadings + 500; i++)
        {
            var stroke = new Stroke(StrokeId.New(), [new InkPoint(0, 0, 0), new InkPoint(0, 10, 10)], StrokeStyle.Default, StrokeKind.Formula);
            Assert.Single(grouper.Group([stroke], []));
        }

        Assert.InRange(grouper.CachedReadings, 1, StrokeGrouper.MaxCachedReadings + 1);
    }

    private sealed class ByStrokeCount(ShapeCandidate[] single, ShapeCandidate[] pair) : ISymbolClassifier
    {
        public IReadOnlyList<System.Collections.Immutable.ImmutableArray<ShapeCandidate>> ClassifyBatch(
            IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings) =>
            [.. drawings.Select(d => d.Count == 1 ? [.. single] : System.Collections.Immutable.ImmutableArray.Create(pair))];
    }

    [Fact]
    public void StrokesCrossingInTheMiddleCountButStrokesTouchingAtATipDoNot()
    {
        Stroke slash = Line(0, 0, 40, 40, 0);
        Stroke backslash = Line(40, 0, 0, 40, 100);
        Stroke stem = Line(20, 0, 20, 40, 0);
        Stroke barAtTheTip = Line(20, 40, 50, 40, 100);

        Assert.True(StrokeGrouper.CrossThroughMiddle(slash, backslash));
        Assert.False(StrokeGrouper.CrossThroughMiddle(stem, barAtTheTip));
    }

    private static Stroke Line(double x1, double y1, double x2, double y2, long time) =>
        Stroke.Create([new InkPoint(x1, y1, time), new InkPoint(x2, y2, time + 1)], StrokeKind.Formula);

    private static ShapeRecognizer RecognizerForCross(Stroke first, Stroke second) =>
        new([
            new ShapeTemplate(ShapeClasses.X, [first.Points, second.Points], TemplateSource.Default),
            new ShapeTemplate(ShapeClasses.Digit(1), [first.Points], TemplateSource.Default),
        ]);
}
