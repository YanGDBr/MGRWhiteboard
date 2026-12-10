using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;

using MGR.App.Board;

namespace MGR.App.Tests;

/// <summary>Andar pela lousa infinita: Mão, roda do mouse, Ctrl + roda e setas, na janela real.</summary>
public sealed class NavigationTests
{
    [Fact]
    public Task HandToolMovesTheBoardWithoutDrawing() =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.HandButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal(BoardTool.Hand, board.Window.Board.Tool);
            Assert.False(board.Window.StyleRow.IsVisible);
            Assert.True(board.Window.NavVariants.IsVisible);
            Point before = board.Window.Board.ViewOrigin;

            // Arrastar para a esquerda e para cima leva a vista para a direita e para baixo da lousa.
            board.DragOnBoard(new Point(400, 300), new Point(250, 220));

            Point after = board.Window.Board.ViewOrigin;
            Assert.Equal(before.X + 150, after.X, 3);
            Assert.Equal(before.Y + 80, after.Y, 3);
            Assert.Empty(board.Window.History.Document.Strokes);
            Assert.Empty(board.Window.History.Document.Items);
            return Task.CompletedTask;
        });

    [Fact]
    public Task WheelScrollsShiftWheelGoesSidewaysAndCtrlWheelZooms() =>
        BoardDriver.RunAsync(board =>
        {
            Point start = board.Window.Board.ViewOrigin;
            double scale = board.Window.Board.ViewScale;

            board.Wheel(new Point(300, 200), new Vector(0, -1));
            Assert.Equal(start.Y + 60, board.Window.Board.ViewOrigin.Y, 3);
            Assert.Equal(start.X, board.Window.Board.ViewOrigin.X, 3);

            board.Wheel(new Point(300, 200), new Vector(0, -1), RawInputModifiers.Shift);
            Assert.Equal(start.X + 60, board.Window.Board.ViewOrigin.X, 3);

            // Touchpad: as duas direções de uma vez.
            board.Wheel(new Point(300, 200), new Vector(1, 1));
            Assert.Equal(start.X, board.Window.Board.ViewOrigin.X, 3);
            Assert.Equal(start.Y, board.Window.Board.ViewOrigin.Y, 3);
            Assert.Equal(scale, board.Window.Board.ViewScale);

            board.Wheel(new Point(300, 200), new Vector(0, 1), RawInputModifiers.Control);
            Assert.True(board.Window.Board.ViewScale > scale);
            return Task.CompletedTask;
        });

    [Fact]
    public Task WheelCanStillZoomWhenChosenInPreferences() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesWindow preferences = board.Window.OpenPreferences();
            preferences.WheelBox.SelectedIndex = 1;
            Assert.Equal(WheelAction.Zoom, board.Window.Settings.WheelAction);
            preferences.Close();

            double scale = board.Window.Board.ViewScale;
            board.Wheel(new Point(300, 200), new Vector(0, 1));
            Assert.True(board.Window.Board.ViewScale > scale);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ArrowKeysMoveTheBoard() =>
        BoardDriver.RunAsync(board =>
        {
            Point start = board.Window.Board.ViewOrigin;

            board.Key(Key.Right);
            board.Key(Key.Down, RawInputModifiers.Shift);

            Assert.Equal(start.X + 100, board.Window.Board.ViewOrigin.X, 3);
            Assert.Equal(start.Y + 400, board.Window.Board.ViewOrigin.Y, 3);
            return Task.CompletedTask;
        });
}
