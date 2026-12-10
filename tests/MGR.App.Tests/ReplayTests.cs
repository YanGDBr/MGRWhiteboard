using Avalonia;
using Avalonia.Input;

namespace MGR.App.Tests;

/// <summary>Rever a resolução: traços reescritos em ordem, pausa, velocidade e fim.</summary>
public sealed class ReplayTests(ITestOutputHelper output)
{
    [Fact]
    public Task ReplayRewritesTheStrokesInOrderAndEnds() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(150, 200), new Point(350, 200));
            board.DragOnBoard(new Point(150, 260), new Point(350, 300));

            Assert.True(board.Window.StartReplay());
            Assert.True(board.Window.Board.IsReplaying);
            Assert.True(board.Window.ReplayPanel.IsVisible);

            board.Window.Board.AdvanceReplay(500);
            double halfway = board.Window.Board.ReplayProgress;
            Assert.InRange(halfway, 0.05, 0.95);
            output.WriteLine(board.Snapshot("replay.png"));

            board.Window.Board.ToggleReplayPause();
            Assert.True(board.Window.Board.ReplayPaused);
            board.Window.Board.CycleReplaySpeed();
            Assert.Equal(2, board.Window.Board.ReplaySpeed);

            board.Window.Board.AdvanceReplay(100_000);
            Assert.False(board.Window.Board.IsReplaying);
            Assert.False(board.Window.ReplayPanel.IsVisible);
            Assert.Equal(2, board.Window.History.Document.Strokes.Count);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ChangingTheBoardOrEscEndsTheReplay() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(150, 200), new Point(350, 200));
            Assert.True(board.Window.StartReplay());
            board.Key(Key.Escape);
            Assert.False(board.Window.Board.IsReplaying);

            Assert.True(board.Window.StartReplay());
            board.DragOnBoard(new Point(150, 300), new Point(350, 300));
            board.Window.Board.AdvanceReplay(10);
            Assert.False(board.Window.Board.IsReplaying);
            return Task.CompletedTask;
        });
}
