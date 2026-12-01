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
    public Task StrokeGroupedWithTheWrongSymbolGoesBackToItsNeighbor() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Plus, 0, 6, 24);
            board.Write(ShapeClasses.Digit(2), 34, 0, 30);
            MGR.Core.Documents.BoardDocument document = board.Window.History.Document;
            MGR.Core.Ink.Stroke[] plus = [.. document.Strokes.OrderBy(s => s.StartTimeMs).Take(2)];
            MGR.Core.Ink.Stroke stem = plus.MaxBy(s => s.Bounds.Height)!;
            MGR.Core.Ink.Stroke bar = plus.Single(s => s != stem);
            MGR.Core.Ink.Stroke two = document.Strokes.OrderBy(s => s.StartTimeMs).Last();

            // Agrupamento errado: o traço vertical do "+" foi junto com o "2" e convertido como "2".
            board.Window.History.Execute(MGR.Core.Commands.DocumentCommands.Regroup(document, [[bar.Id], [stem.Id, two.Id]]));
            board.Window.History.Execute(MGR.Core.Commands.DocumentCommands.ChooseReading(document, [stem.Id, two.Id], "2"));
            board.Key(Key.Enter);
            await board.SettleAsync();
            Avalonia.Point wrong = board.Window.Board.GlyphCenters().MaxBy(g => g.Center.X).Center;

            BoardDriver.Choose(board.RightClickMenu(wrong), "Passar um traço para o símbolo anterior");
            await board.SettleAsync();

            Assert.Equal(["+2"], board.Expressions());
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
