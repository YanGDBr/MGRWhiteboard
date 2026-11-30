using Avalonia.Input;

using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Correção por símbolo com o clique direito, na janela real (headless).</summary>
public sealed class CorrectionTests
{
    [Fact]
    public Task ChoosingAnotherReadingFixesOnlyThatSymbol() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Write(ShapeClasses.X, 26, 8, 16);
            board.Write(ShapeClasses.Digit(3), 48, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Assert.Equal(["2x3"], board.Expressions());

            // O "x" é sempre a variável; quem quiser o "×" escolhe a leitura manualmente.
            Avalonia.Point x = board.Window.Board.GlyphCenters().Single(g => g.Text == "x").Center;
            List<Avalonia.Controls.MenuItem> menu = board.RightClickMenu(x);
            BoardDriver.Choose(menu, "Ler como ×");
            await board.SettleAsync();

            Assert.Equal(["2×3"], board.Expressions());
        });

    [Fact]
    public Task RestoreInkKeepsTheManuscriptEvenAfterConvertNow() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(4), 0, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Avalonia.Point four = board.Window.Board.GlyphCenters().Single().Center;
            int strokes = board.Window.History.Document.Strokes.Count;

            BoardDriver.Choose(board.RightClickMenu(four), "Restaurar manuscrito");
            board.Key(Key.Enter);
            await board.SettleAsync();

            Assert.Empty(board.Expressions());
            Assert.Equal(strokes, board.Window.History.Document.Strokes.Count);
            Assert.All(board.Window.History.Document.Strokes, s => Assert.Null(board.Window.History.Document.ExpressionFor(s.Id)));
        });
}
