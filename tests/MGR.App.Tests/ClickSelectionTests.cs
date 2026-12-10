using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Clicar para selecionar com o laço, somar com Shift e arrastar no mesmo gesto.</summary>
public sealed class ClickSelectionTests
{
    [Fact]
    public Task ClickSelectsWhatIsUnderThePointer() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(100, 100), new Point(220, 100));
            var shape = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(400, 80), (520, 80), (520, 180), (400, 180)], StrokeStyle.Default);
            board.Window.History.Execute(DocumentCommands.AddItem(shape));
            Stroke stroke = Assert.Single(board.Window.History.Document.Strokes);
            board.Key(Key.L);

            // Um clique em cima do traço seleciona só ele.
            board.ClickOnBoard(ToScreen(board, 160, 101));
            Assert.Equal([stroke.Id], board.Window.Board.Selection);
            Assert.Empty(board.Window.Board.SelectedItems);

            // Clique na forma troca a seleção; Shift + clique no traço soma; de novo, tira.
            board.ClickOnBoard(ToScreen(board, 460, 130));
            Assert.Equal([shape.Id], board.Window.Board.SelectedItems);
            Assert.Empty(board.Window.Board.Selection);
            ShiftClick(board, ToScreen(board, 160, 101));
            Assert.Equal([stroke.Id], board.Window.Board.Selection);
            Assert.Equal([shape.Id], board.Window.Board.SelectedItems);
            ShiftClick(board, ToScreen(board, 160, 101));
            Assert.Empty(board.Window.Board.Selection);

            // Clique no vazio limpa a seleção.
            board.ClickOnBoard(ToScreen(board, 300, 300));
            Assert.False(board.Window.Board.HasAnySelection);
            return Task.CompletedTask;
        });

    [Fact]
    public Task PressingOnAnObjectAndDraggingMovesIt() =>
        BoardDriver.RunAsync(board =>
        {
            var shape = new ShapeItem(ItemId.New(), ShapeKind.Ellipse, [(300, 200), (360, 200), (300, 250)], StrokeStyle.Default);
            board.Window.History.Execute(DocumentCommands.AddItem(shape));
            board.Key(Key.L);
            Bounds before = shape.Bounds;

            board.DragOnBoard(ToScreen(board, 300, 200), ToScreen(board, 360, 240));

            Bounds after = Assert.Single(board.Window.History.Document.Items).Bounds;
            Assert.Equal(before.Left + 60, after.Left, 3);
            Assert.Equal(before.Top + 40, after.Top, 3);
            Assert.Equal("Mover", board.Window.History.UndoDescription);
            return Task.CompletedTask;
        });

    private static Point ToScreen(BoardDriver board, double x, double y) => board.Window.Board.BoardToScreen(new Point(x, y));

    private static void ShiftClick(BoardDriver board, Point at)
    {
        Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;
        board.Window.MouseDown(origin + at, MouseButton.Left, RawInputModifiers.Shift);
        board.Window.MouseUp(origin + at, MouseButton.Left, RawInputModifiers.Shift);
    }
}
