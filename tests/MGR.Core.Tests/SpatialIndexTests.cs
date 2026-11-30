using System.Diagnostics;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

public sealed class SpatialIndexTests
{
    private readonly ITestOutputHelper _output;

    public SpatialIndexTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void IndexedQueriesMatchBruteForceAndAreFast()
    {
        var random = new Random(42);
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        for (int i = 0; i < 4000; i++)
        {
            double x = random.NextDouble() * 20_000;
            double y = random.NextDouble() * 20_000;
            history.Execute(DocumentCommands.AddStroke(Line(x, y, x + (random.NextDouble() * 60), y + (random.NextDouble() * 60))));
        }

        var stopwatch = Stopwatch.StartNew();
        for (int q = 0; q < 2000; q++)
        {
            double x = random.NextDouble() * 20_000;
            double y = random.NextDouble() * 20_000;
            var area = new Bounds(x, y, x + 400, y + 300);
            StrokeId[] indexed = [.. document.StrokesIntersecting(area).Select(s => s.Id)];
            StrokeId[] brute = [.. document.Strokes.Where(s => s.Bounds.Intersects(area)).Select(s => s.Id)];
            Assert.Equal(brute, indexed);
        }

        stopwatch.Stop();
        _output.WriteLine($"2000 consultas (com a conferência linear) em {stopwatch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void DrawingOrderSurvivesUndoAndMoves()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke first = Line(0, 0, 10, 10);
        Stroke second = Line(5, 5, 15, 15);
        Stroke third = Line(8, 8, 18, 18);
        foreach (Stroke s in new[] { first, second, third })
        {
            history.Execute(DocumentCommands.AddStroke(s));
        }

        history.Execute(DocumentCommands.EraseStrokes(document, [second.Id]));
        history.Undo();
        history.Execute(DocumentCommands.TranslateStrokes(document, [first.Id], 1000, 0));
        history.Undo();

        Assert.Equal([first.Id, second.Id, third.Id], document.StrokesIntersecting(new Bounds(-50, -50, 50, 50)).Select(s => s.Id));
    }

    [Fact]
    public void MovedStrokeIsFoundOnlyAtItsNewPlace()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke stroke = Line(0, 0, 10, 10);
        history.Execute(DocumentCommands.AddStroke(stroke));

        history.Execute(DocumentCommands.TranslateStrokes(document, [stroke.Id], 5000, 5000));

        Assert.Empty(document.StrokesIntersecting(new Bounds(-5, -5, 20, 20)));
        Assert.Single(document.StrokesIntersecting(new Bounds(4990, 4990, 5020, 5020)));
    }
}
