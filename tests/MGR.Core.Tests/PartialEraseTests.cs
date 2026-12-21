using System.Collections.Immutable;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

/// <summary>Borracha parcial: cortar traços e trocar o traço pelos pedaços que sobraram.</summary>
public sealed class PartialEraseTests
{
    [Fact]
    public void EraserAcrossTheMiddleSplitsTheStrokeInTwo()
    {
        // Reta de 0 a 100; a borracha (raio 5) passa de cima para baixo em x = 50.
        IReadOnlyList<ImmutableArray<InkPoint>>? pieces = StrokeCutter.Cut([new(0, 0, 0), new(100, 0, 100)], (50, -20), (50, 20), 5);

        Assert.NotNull(pieces);
        Assert.Equal(2, pieces.Count);
        Assert.Equal(0, pieces[0][0].X);
        Assert.InRange(pieces[0][^1].X, 43, 45.01);
        Assert.InRange(pieces[1][0].X, 54.99, 57);
        Assert.Equal(100, pieces[1][^1].X);
        // Os horários continuam crescendo dentro de cada pedaço.
        Assert.True(pieces[1].Zip(pieces[1].Skip(1)).All(p => p.Second.TimestampMs >= p.First.TimestampMs));
    }

    [Fact]
    public void PressureIsInterpolatedAcrossBothSurvivingPieces()
    {
        var pieces = StrokeCutter.Cut([new(0, 0, 0, 0), new(100, 0, 100, 1)], (50, -20), (50, 20), 5);
        Assert.NotNull(pieces);
        Assert.Equal(2, pieces.Count);
        Assert.All(pieces.SelectMany(part => part), p => Assert.Equal(p.X / 100, p.Pressure!.Value, 5));
    }

    [Fact]
    public void EraserThatMissesLeavesTheStrokeAloneAndOneThatCoversItRemovesIt()
    {
        InkPoint[] line = [new(0, 0, 0), new(100, 0, 100)];

        Assert.Null(StrokeCutter.Cut(line, (50, 20), (60, 20), 5));
        Assert.Empty(StrokeCutter.Cut(line, (-10, 0), (110, 0), 5)!);
    }

    [Fact]
    public void TinyCrumbsAreRemovedToo()
    {
        // Sobraria 1 unidade no começo do traço: menos que meio raio, some.
        IReadOnlyList<ImmutableArray<InkPoint>>? pieces = StrokeCutter.Cut([new(0, 0, 0), new(100, 0, 100)], (11, 0), (11, 0), 10);

        Assert.Single(pieces!);
        Assert.True(pieces![0][0].X >= 20);
    }

    [Fact]
    public void PartialEraseReplacesTheStrokeByItsPiecesInOneStep()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke line = Line(0, 0, 100, 0, StrokeKind.Free).WithStyle(new StrokeStyle(0xFF2F6FDB, 4));
        history.Execute(DocumentCommands.AddStroke(line));
        IReadOnlyList<ImmutableArray<InkPoint>> pieces = StrokeCutter.Cut(line.Points, (50, -20), (50, 20), 5)!;

        (DocumentCommand command, ImmutableArray<StrokeId> created) = DocumentCommands.ErasePartially(document, new Dictionary<StrokeId, IReadOnlyList<ImmutableArray<InkPoint>>> { [line.Id] = pieces });
        history.Execute(command);

        Assert.Equal(2, document.Strokes.Count);
        Assert.Null(document.FindStroke(line.Id));
        Assert.All(document.Strokes, s => Assert.Equal((line.Style, line.Kind), (s.Style, s.Kind)));
        Assert.True(created.ToHashSet().SetEquals(document.Strokes.Select(s => s.Id)));

        history.Undo();

        Assert.Same(line, Assert.Single(document.Strokes));
    }

    [Fact]
    public void PartialEraseUndoesTheExpressionThatUsedTheStroke()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke a = Line(0, 0, 10, 10);
        Stroke b = Line(20, 0, 30, 10);
        history.Execute(DocumentCommands.AddStroke(a));
        history.Execute(DocumentCommands.AddStroke(b));
        history.Execute(DocumentCommands.ApplyRecognition(document, [Expression("ab", a, b)]));

        history.Execute(DocumentCommands.ErasePartially(document, new Dictionary<StrokeId, IReadOnlyList<ImmutableArray<InkPoint>>> { [a.Id] = [] }).Command);

        Assert.Empty(document.Expressions);
        Assert.Same(b, Assert.Single(document.Strokes));
    }
}
