using Avalonia;
using Avalonia.Input;

using MGR.Core.Documents;

namespace MGR.App.Tests;

/// <summary>Marcar um lugar, ligar a escrita a ele e seguir a ligação pelo botão.</summary>
public sealed class PlaceLinkUiTests
{
    [Fact]
    public Task ClickingTheLinkButtonGoesToThePlace() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(150, 200), new Point(300, 200));
            board.Key(Key.L);
            board.ClickOnBoard(board.Window.Board.BoardToScreen(new Point(220, 200)));
            BoardPlace place = board.Window.MarkPlace("Exercício 3");

            // Outra escrita, longe, liga ao lugar.
            board.Window.Board.PanBy(new Vector(-2000, 0));
            board.Key(Key.P);
            board.DragOnBoard(new Point(300, 250), new Point(420, 250));
            board.Key(Key.L);
            board.ClickOnBoard(new Point(360, 250));
            Assert.True(board.Window.LinkSelectionToPlace(place));
            board.ClickOnBoard(new Point(640, 360));
            Assert.Contains(board.Window.BuildCommands(), c => c.Title == "Ir para: Exercício 3");

            // O botão fica acima e à direita da escrita ligada.
            Point badge = board.Window.Board.BoardToScreen(new Point(board.Window.Board.VisibleArea.Left + 420 + 8, board.Window.Board.VisibleArea.Top + 250 - 8));
            board.ClickOnBoard(badge);

            Assert.True(board.Window.Board.VisibleArea.Contains(place.Area.CenterX, place.Area.CenterY));
            return Task.CompletedTask;
        });
}
