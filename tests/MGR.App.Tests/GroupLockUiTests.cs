using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;

using MGR.Core.Commands;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Grupos selecionados juntos e itens travados fora do clique, do laço e da borracha.</summary>
public sealed class GroupLockUiTests
{
    [Fact]
    public Task AGroupIsSelectedAndMovedTogether() =>
        BoardDriver.RunAsync(board =>
        {
            ShapeItem a = Square(200, 200), b = Square(400, 200);
            board.Window.History.Execute(DocumentCommands.AddItem(a));
            board.Window.History.Execute(DocumentCommands.AddItem(b));
            board.Key(Key.L);
            board.Window.Board.Select([], [a.Id, b.Id]);
            Assert.True(board.Window.GroupSelection());

            board.ClickOnBoard(At(board, 640, 360));
            board.ClickOnBoard(At(board, 230, 230));
            Assert.Equal(2, board.Window.Board.SelectedItems.Count);

            board.Window.UngroupSelection();
            Assert.Empty(board.Window.History.Document.Groups);
            board.ClickOnBoard(At(board, 640, 360));
            board.ClickOnBoard(At(board, 230, 230));
            Assert.Equal([a.Id], board.Window.Board.SelectedItems);
            return Task.CompletedTask;
        });

    [Fact]
    public Task LockedItemsStayOutOfClicksLassoEraserAndSelectAll() =>
        BoardDriver.RunAsync(board =>
        {
            ShapeItem locked = Square(200, 200);
            board.Window.History.Execute(DocumentCommands.AddItem(locked));
            board.Key(Key.L);
            board.ClickOnBoard(At(board, 230, 230));
            Assert.True(board.Window.LockSelection());
            Assert.False(board.Window.Board.HasAnySelection);

            board.ClickOnBoard(At(board, 230, 230));
            Assert.False(board.Window.Board.HasAnySelection);
            board.DragOnBoard(At(board, 150, 150), At(board, 320, 150), At(board, 320, 320), At(board, 150, 320), At(board, 150, 150));
            Assert.False(board.Window.Board.HasAnySelection);
            board.Window.Board.SelectAll();
            Assert.False(board.Window.Board.HasAnySelection);

            board.Key(Key.E);
            board.DragOnBoard(At(board, 180, 200), At(board, 280, 260));
            Assert.Single(board.Window.History.Document.Items);

            // O clique direito sobre ele oferece destravar.
            ItemId? asked = null;
            board.Window.Board.LockedItemContextRequested += (_, id) => asked = id;
            Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;
            board.Window.MouseDown(origin + At(board, 230, 230), MouseButton.Right);
            board.Window.MouseUp(origin + At(board, 230, 230), MouseButton.Right);
            Assert.Equal(locked.Id, asked);
            board.Key(Key.Escape);

            board.Window.UnlockItems([locked.Id]);
            board.Key(Key.L);
            board.ClickOnBoard(At(board, 230, 230));
            Assert.Equal([locked.Id], board.Window.Board.SelectedItems);
            return Task.CompletedTask;
        });

    private static Point At(BoardDriver board, double x, double y) => board.Window.Board.BoardToScreen(new Point(x, y));

    private static ShapeItem Square(double left, double top) =>
        new(ItemId.New(), ShapeKind.Rectangle, [(left, top), (left + 60, top), (left + 60, top + 60), (left, top + 60)], StrokeStyle.Default, fill: FillStyle.Light);
}
