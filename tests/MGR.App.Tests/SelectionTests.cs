using Avalonia;
using Avalonia.Input;

using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Laço: selecionar, mover e apagar, na janela real (headless).</summary>
public sealed class SelectionTests
{
    [Fact]
    public Task LassoMovesAConvertedExpressionAndDeleteRemovesIt() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.X, 0, 20, 24);
            board.Write(ShapeClasses.Digit(2), 28, 4, 16);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Assert.Equal(["x^{2}"], board.Expressions());
            double leftBefore = board.Window.History.Document.Expressions.Single().InkBounds.Left;

            board.Key(Key.L);
            board.DragOnBoard(new Point(20, 20), new Point(400, 20), new Point(400, 300), new Point(20, 300), new Point(20, 21));
            Assert.Equal(3, board.Window.Board.Selection.Count);

            Point inside = board.Window.Board.GlyphCenters().First().Center;
            board.DragOnBoard(inside, inside + new Point(60, 0), inside + new Point(120, 30));

            Assert.Equal(["x^{2}"], board.Expressions());
            Assert.Equal(leftBefore + 120, board.Window.History.Document.Expressions.Single().InkBounds.Left, precision: 6);

            board.Key(Key.Delete);
            Assert.Empty(board.Window.History.Document.Strokes);

            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(["x^{2}"], board.Expressions());
        });
}
