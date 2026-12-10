using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;

using MGR.App.Board;

namespace MGR.App.Tests;

/// <summary>Ponteiro laser e modo apresentação.</summary>
public sealed class PresentationTests
{
    [Fact]
    public Task LaserLeavesATrailThatFadesAndNeverTouchesTheBoard() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Key(Key.K);
            Assert.Equal(BoardTool.Laser, board.Window.Board.Tool);

            board.DragOnBoard(new Point(200, 200), new Point(400, 260), new Point(500, 200));

            Assert.True(board.Window.Board.LaserPointCount > 10);
            Assert.Empty(board.Window.History.Document.Strokes);
            Assert.False(board.Window.History.CanUndo);

            for (int i = 0; i < 40 && board.Window.Board.LaserPointCount > 0; i++)
            {
                await Task.Delay(50);
                Dispatcher.UIThread.RunJobs();
            }

            Assert.Equal(0, board.Window.Board.LaserPointCount);
        });

    [Fact]
    public Task F11TogglesFullScreenAndRestoresTheWindow() =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.WindowState = Avalonia.Controls.WindowState.Maximized;

            board.Key(Key.F11);
            Assert.True(board.Window.IsFullScreen);
            Assert.True(board.Window.FullScreenMenuItem.IsChecked);

            board.Key(Key.F11);
            Assert.Equal(Avalonia.Controls.WindowState.Maximized, board.Window.WindowState);

            // Esc também sai, mas antes fecha a apresentação.
            board.Key(Key.F11);
            board.Key(Key.F5);
            board.Key(Key.Escape);
            Assert.True(board.Window.IsFullScreen);
            Assert.False(board.Window.Presenting);
            board.Key(Key.Escape);
            Assert.False(board.Window.IsFullScreen);
            Assert.Contains(board.Window.BuildCommands(), c => c.Shortcut == "F11");
            return Task.CompletedTask;
        });

    [Fact]
    public Task F5HidesThePanelsAndEscBringsThemBack() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.F5);
            Assert.True(board.Window.Presenting);
            Assert.False(board.Window.TopLeftPanel.IsVisible);
            Assert.False(board.Window.BottomPanel.IsVisible);
            Assert.False(board.Window.ZoomPanel.IsVisible);

            // As teclas continuam valendo: o laser na tecla dele.
            board.Key(Key.K);
            Assert.Equal(BoardTool.Laser, board.Window.Board.Tool);

            board.Key(Key.Escape);
            Assert.False(board.Window.Presenting);
            Assert.True(board.Window.TopRightPanel.IsVisible);
            Assert.True(board.Window.BottomPanel.IsVisible);
            return Task.CompletedTask;
        });
}
