using Avalonia;
using Avalonia.Input;

using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Tabela pela ferramenta Formas e linhas a mais pelo menu da seleção.</summary>
public sealed class TableUiTests(ITestOutputHelper output)
{
    [Fact]
    public Task TableIsDrawnByDraggingAndGrowsFromTheMenu() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            board.Window.SetShapePreset(ShapePreset.Table);
            board.DragOnBoard(new Point(120, 100), new Point(450, 232));

            TableItem table = Assert.IsType<TableItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal((3, 3), (table.Rows, table.Columns));

            board.Key(Key.L);
            board.ClickOnBoard(board.Window.Board.BoardToScreen(new Point(200, 150)));
            BoardDriver.Choose(board.Window.BuildSelectionMenu(), "Adicionar uma linha");
            Assert.Equal(4, Assert.IsType<TableItem>(Assert.Single(board.Window.History.Document.Items)).Rows);

            board.Key(Key.P);
            board.DragOnBoard(new Point(150, 160), new Point(200, 170));
            output.WriteLine(board.Snapshot("table.png"));
            return Task.CompletedTask;
        });
}
