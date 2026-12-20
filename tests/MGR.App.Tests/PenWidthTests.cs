using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Ink;

namespace MGR.App.Tests;

/// <summary>Espessura por número: caixa, controle deslizante, teclas [ e ] e seleção.</summary>
public sealed class PenWidthTests
{
    [Fact]
    public Task TheExactWidthIsTypedAndStepsWithTheBracketKeys() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.F);
            board.Window.WidthBox.Value = 7.5m;
            Assert.Equal(7.5, board.Window.Board.PenStyle.Width);
            Assert.Equal(7.5, board.Window.Settings.PenWidth);
            Assert.Equal("7,5", ((Avalonia.Controls.TextBlock)board.Window.WidthButton.Content!).Text);
            Assert.Equal(7.5, board.Window.WidthSlider.Value);

            // ] aumenta meio ponto; [ diminui; o limite é de 0,5 a 20.
            Bracket(board, "]");
            Assert.Equal(8, board.Window.Board.PenStyle.Width);
            Bracket(board, "[");
            Bracket(board, "[");
            Assert.Equal(7, board.Window.Board.PenStyle.Width);
            Assert.Contains("Espessura: 7", board.Window.StatusText.Text, StringComparison.Ordinal);
            board.Window.ApplyWidth(99);
            Assert.Equal(20, board.Window.Board.PenStyle.Width);

            // O traço novo sai com a espessura escolhida.
            board.DragOnBoard(new Point(100, 100), new Point(200, 120));
            Assert.Equal(20, Assert.Single(board.Window.History.Document.Strokes).Style.Width);

            // O marca-texto tem a própria faixa, mais larga.
            board.Key(Key.H);
            Assert.Equal(60m, board.Window.WidthBox.Maximum);
            board.Window.WidthBox.Value = 30m;
            Assert.Equal(30, board.Window.Board.HighlighterStyle.Width);
            Assert.Equal(20, board.Window.Board.PenStyle.Width);
            return Task.CompletedTask;
        });

    [Fact]
    public Task TheNumberChangesTheSelection() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(100, 100), new Point(200, 120));
            Stroke stroke = Assert.Single(board.Window.History.Document.Strokes);
            double penWidth = board.Window.Board.PenStyle.Width;

            board.Key(Key.V);
            board.Window.Board.Select([stroke.Id], []);
            board.Window.WidthBox.Value = 9m;

            Assert.Equal(9, Assert.Single(board.Window.History.Document.Strokes).Style.Width);
            Assert.Equal(penWidth, board.Window.Board.PenStyle.Width);
            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(stroke.Style.Width, Assert.Single(board.Window.History.Document.Strokes).Style.Width);
            return Task.CompletedTask;
        });

    private static void Bracket(BoardDriver board, string symbol) =>
        board.Window.KeyPress(symbol == "[" ? Key.OemOpenBrackets : Key.OemCloseBrackets, RawInputModifiers.None,
            symbol == "[" ? PhysicalKey.BracketLeft : PhysicalKey.BracketRight, symbol);
}
