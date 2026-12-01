using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

public sealed class CommandTests
{
    private readonly BoardDocument _document = new();
    private readonly CommandHistory _history;

    public CommandTests() => _history = new CommandHistory(_document);

    [Fact]
    public void StrokeVersionGrowsOnEveryChange()
    {
        Stroke stroke = Line(0, 0, 10, 10);

        Stroke moved = stroke.Translate(5, 0);

        Assert.Equal(stroke.Id, moved.Id);
        Assert.Equal(stroke.Version + 1, moved.Version);
        Assert.Equal(5, moved.Bounds.Left);
    }

    [Fact]
    public void UndoAndRedoAddStroke()
    {
        Stroke stroke = Line(0, 0, 10, 10);

        _history.Execute(DocumentCommands.AddStroke(stroke));
        Assert.Single(_document.Strokes);

        _history.Undo();
        Assert.Empty(_document.Strokes);

        _history.Redo();
        Assert.Same(stroke, Assert.Single(_document.Strokes));
    }

    [Fact]
    public void ErasingAStrokeUndoesTheConversionAndUndoRestoresBoth()
    {
        Stroke a = Line(0, 0, 10, 10);
        Stroke b = Line(0, 10, 10, 0);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.AddStroke(b));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", a, b)]));

        _history.Execute(DocumentCommands.EraseStrokes(_document, [a.Id]));

        Assert.Empty(_document.Expressions);
        Assert.Equal([b.Id], _document.Strokes.Select(s => s.Id));

        _history.Undo();

        Assert.Equal([a.Id, b.Id], _document.Strokes.Select(s => s.Id));
        Assert.Equal("x", Assert.Single(_document.Expressions).ToString());
    }

    [Fact]
    public void NewRecognitionReplacesExpressionsThatShareStrokes()
    {
        Stroke x1 = Line(0, 0, 10, 10);
        Stroke x2 = Line(0, 10, 10, 0);
        Stroke two = Line(12, -8, 16, -4);
        _history.Execute(DocumentCommands.AddStroke(x1));
        _history.Execute(DocumentCommands.AddStroke(x2));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", x1, x2)]));
        _history.Execute(DocumentCommands.AddStroke(two));

        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x2", x1, x2, two)]));

        Assert.Equal("x2", Assert.Single(_document.Expressions).ToString());

        _history.Undo();

        Assert.Equal("x", Assert.Single(_document.Expressions).ToString());
    }

    [Fact]
    public void RestoreInkRemovesTheExpressionAndKeepsTheStrokesAsInk()
    {
        Stroke a = Line(0, 0, 10, 10);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", a)]));
        Guid expressionId = _document.Expressions.Single().Id;

        _history.Execute(DocumentCommands.RestoreInk(_document, expressionId));

        Assert.Empty(_document.Expressions);
        Assert.Equal(SymbolDecisionKind.KeepInk, _document.DecisionFor(a.Id)?.Kind);
    }

    [Fact]
    public void RegroupReplacesOverlappingDecisionsAndUndoBringsThemBack()
    {
        Stroke a = Line(0, 0, 10, 0);
        Stroke b = Line(0, 5, 10, 5);
        Stroke c = Line(20, 0, 30, 0);
        foreach (Stroke s in new[] { a, b, c })
        {
            _history.Execute(DocumentCommands.AddStroke(s));
        }

        _history.Execute(DocumentCommands.MergeStrokes(_document, [a.Id, b.Id]));
        SymbolDecision merged = _document.DecisionFor(a.Id)!;

        _history.Execute(DocumentCommands.Regroup(_document, [[a.Id], [b.Id, c.Id]]));

        Assert.NotSame(_document.DecisionFor(a.Id), _document.DecisionFor(b.Id));
        Assert.Same(_document.DecisionFor(b.Id), _document.DecisionFor(c.Id));

        _history.Undo();

        Assert.Same(merged, _document.DecisionFor(a.Id));
        Assert.Same(merged, _document.DecisionFor(b.Id));
        Assert.Null(_document.DecisionFor(c.Id));
    }

    [Fact]
    public void MovingAStrokeToTheNeighborTakesTheClosestOneAndUndoes()
    {
        Stroke bar = Line(0, 5, 10, 5);
        Stroke stem = Line(5, 0, 5, 10);
        Stroke two = Line(20, 0, 30, 10);
        foreach (Stroke s in new[] { bar, stem, two })
        {
            _history.Execute(DocumentCommands.AddStroke(s));
        }

        // Agrupamento errado: o traço vertical do "+" foi junto com o "2".
        _history.Execute(DocumentCommands.Regroup(_document, [[bar.Id], [stem.Id, two.Id]]));

        _history.Execute(DocumentCommands.MoveStrokeToNeighbor(_document, [stem.Id, two.Id], [bar.Id]));

        Assert.Same(_document.DecisionFor(bar.Id), _document.DecisionFor(stem.Id));
        Assert.NotSame(_document.DecisionFor(stem.Id), _document.DecisionFor(two.Id));
        Assert.Equal(SymbolDecisionKind.Group, _document.DecisionFor(two.Id)?.Kind);

        _history.Undo();

        Assert.Same(_document.DecisionFor(stem.Id), _document.DecisionFor(two.Id));
        Assert.NotSame(_document.DecisionFor(bar.Id), _document.DecisionFor(stem.Id));
    }

    [Fact]
    public void MovingAStrokeComparesInkNotBoxes()
    {
        // O contorno envolve o vizinho (caixa a distância zero), mas a tinta mais próxima é a do traço curto.
        Stroke contour = Polyline((0, 0), (100, 0), (100, 100), (0, 100), (0, 0));
        Stroke close = Polyline((53, 50), (60, 50));
        Stroke neighbor = Polyline((50, 49), (51, 51));
        foreach (Stroke s in new[] { contour, close, neighbor })
        {
            _history.Execute(DocumentCommands.AddStroke(s));
        }

        _history.Execute(DocumentCommands.MoveStrokeToNeighbor(_document, [contour.Id, close.Id], [neighbor.Id]));

        Assert.Same(_document.DecisionFor(neighbor.Id), _document.DecisionFor(close.Id));
        Assert.NotSame(_document.DecisionFor(neighbor.Id), _document.DecisionFor(contour.Id));
    }

    private static Stroke Polyline(params (double X, double Y)[] corners)
    {
        // Pontos a cada unidade, como a captura do mouse.
        var points = new List<InkPoint>();
        long t = 0;
        for (int i = 1; i < corners.Length; i++)
        {
            (double x1, double y1) = corners[i - 1];
            (double x2, double y2) = corners[i];
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1))));
            for (int k = 0; k < steps; k++)
            {
                points.Add(new InkPoint(x1 + ((x2 - x1) * k / steps), y1 + ((y2 - y1) * k / steps), t++));
            }
        }

        points.Add(new InkPoint(corners[^1].X, corners[^1].Y, t));
        return Stroke.Create(points, StrokeKind.Formula);
    }

    [Fact]
    public void ExecutingAfterUndoClearsRedo()
    {
        _history.Execute(DocumentCommands.AddStroke(Line(0, 0, 1, 1)));
        _history.Undo();

        _history.Execute(DocumentCommands.AddStroke(Line(5, 5, 6, 6)));

        Assert.False(_history.CanRedo);
    }

    [Fact]
    public void RecognitionBatchWithSharedStrokeIsRejectedBeforeChangingAnything()
    {
        Stroke a = Line(0, 0, 10, 10);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", a)]));
        long revision = _document.Revision;

        Assert.Throws<ArgumentException>(() =>
            _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("1", a), Expression("−", a)])));

        Assert.Equal(revision, _document.Revision);
        Assert.Equal("x", Assert.Single(_document.Expressions).ToString());
        Assert.Equal("Converter", _history.UndoDescription);
    }

    [Fact]
    public void CommandThatFailsMidwayRollsBackWhatItApplied()
    {
        Stroke a = Line(0, 0, 10, 10);
        _history.Execute(DocumentCommands.AddStroke(a));
        var command = new DocumentCommand(
            "Teste",
            [new AddExpressionOperation(Expression("x", a)), new AddExpressionOperation(Expression("y", a))]);

        Assert.Throws<InvalidOperationException>(() => _history.Execute(command));

        Assert.Empty(_document.Expressions);
        Assert.Equal("Desenhar", _history.UndoDescription);
        Assert.True(_history.Undo());
        Assert.Empty(_document.Strokes);
    }

    [Fact]
    public void MovingAWholeExpressionKeepsItConvertedAndUndoPutsItBack()
    {
        Stroke a = Line(0, 0, 10, 10);
        Stroke b = Line(0, 10, 10, 0);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.AddStroke(b));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", a, b)]));

        _history.Execute(DocumentCommands.TranslateStrokes(_document, [a.Id, b.Id], 100, 50));

        ConvertedExpression moved = Assert.Single(_document.Expressions);
        Assert.Equal(100, moved.InkBounds.Left);
        Assert.Equal(2, _document.FindStroke(a.Id)!.Version);

        _history.Undo();

        Assert.Equal(0, Assert.Single(_document.Expressions).InkBounds.Left);
        Assert.Same(a, _document.FindStroke(a.Id));
    }

    [Fact]
    public void MovingPartOfAnExpressionReleasesItAsInk()
    {
        Stroke a = Line(0, 0, 10, 10);
        Stroke b = Line(0, 10, 10, 0);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.AddStroke(b));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", a, b)]));

        _history.Execute(DocumentCommands.TranslateStrokes(_document, [a.Id], 100, 0));

        Assert.Empty(_document.Expressions);
    }

    [Fact]
    public void EmptyCommandsAreNotRecorded()
    {
        _history.Execute(DocumentCommands.EraseStrokes(_document, []));

        Assert.False(_history.CanUndo);
    }
}
