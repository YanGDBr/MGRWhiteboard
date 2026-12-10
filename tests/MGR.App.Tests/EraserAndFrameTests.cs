using Avalonia;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Ink;
using MGR.Rendering.Handwriting;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Borracha parcial e moldura de destaque, na janela real.</summary>
public sealed class EraserAndFrameTests
{
    private readonly ITestOutputHelper _output;

    public EraserAndFrameTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task PartialEraserSplitsAStrokeAndUndoRestoresIt() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(100, 200), new Point(400, 200));
            Stroke line = Assert.Single(board.Window.History.Document.Strokes);

            board.Key(Key.E);
            Assert.True(board.Window.EraserOptions.IsVisible);
            board.Window.SetEraser(EraserMode.Partial, EraserDefaults.Size);
            board.DragOnBoard(new Point(250, 170), new Point(250, 230));

            Assert.Equal(2, board.Window.History.Document.Strokes.Count);
            Assert.All(board.Window.History.Document.Strokes, s => Assert.Equal((line.Style, line.Kind), (s.Style, s.Kind)));
            Assert.Equal(EraserMode.Partial, board.Window.Settings.EraserMode);
            _output.WriteLine(board.Snapshot("eraser-partial.png"));

            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Same(line, Assert.Single(board.Window.History.Document.Strokes));
            return Task.CompletedTask;
        });

    [Fact]
    public Task StrokeEraserStillRemovesTheWholeStroke() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(100, 200), new Point(400, 200));
            board.Key(Key.E);
            board.DragOnBoard(new Point(250, 170), new Point(250, 230));

            Assert.Empty(board.Window.History.Document.Strokes);
            return Task.CompletedTask;
        });

    [Fact]
    public Task FrameSurroundsTheSelectionAndMovesWithIt() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.X, 0, 20, 22);
            board.Write(ShapeClasses.EqualsSign, 30, 21, 22);
            board.Write(ShapeClasses.Digit(3), 60, 18, 26);
            board.Key(Key.Enter);
            await board.SettleAsync();
            board.Key(Key.A, RawInputModifiers.Control);
            MGR.Core.Geometry.Bounds content = board.Window.Board.SelectionArea;

            board.Key(Key.B, RawInputModifiers.Control);

            Stroke frame = Assert.Single(board.Window.History.Document.Strokes, s => s.Kind == StrokeKind.Free);
            Assert.True(frame.Bounds.Left < content.Left && frame.Bounds.Right > content.Right);
            Assert.True(frame.Bounds.Top < content.Top && frame.Bounds.Bottom > content.Bottom);
            Assert.Contains(frame.Id, board.Window.Board.Selection);
            Assert.Single(board.Window.History.Document.Expressions);
            _output.WriteLine(board.Snapshot("frame-box.png"));

            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.DoesNotContain(board.Window.History.Document.Strokes, s => s.Kind == StrokeKind.Free);
        });

    [Fact]
    public Task RightClickMenusOfferFrames() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();

            // No símbolo convertido: emoldurar a expressão.
            Point two = board.Window.Board.GlyphCenters().Single().Center;
            List<Avalonia.Controls.MenuItem> symbolMenu = board.RightClickMenu(two);
            BoardDriver.Choose(symbolMenu, "Emoldurar a expressão");
            Assert.Single(board.Window.History.Document.Strokes, s => s.Kind == StrokeKind.Free);

            // Na seleção: emoldurar, chaves, copiar, recortar, duplicar e apagar.
            List<string> selectionMenu = [.. board.Window.BuildSelectionMenu().Select(i => (string)i.Header!)];
            Assert.Equal(["Emoldurar", "Chave à esquerda", "Chave à direita"], selectionMenu.Take(3));
            Assert.Contains("Duplicar a seleção", selectionMenu);

            // O menu de verdade aberto pelo clique direito fica com o teclado: seleciona direto.
            board.Window.SelectAllOnBoard();
            Assert.True(board.Window.FrameSelection(FrameKind.BraceLeft));
            Assert.Equal(2, board.Window.History.Document.Strokes.Count(s => s.Kind == StrokeKind.Free));
        });

    [Fact]
    public Task FramingWithoutSelectionExplainsWhatToDo() =>
        BoardDriver.RunAsync(board =>
        {
            Assert.False(board.Window.FrameSelection(FrameKind.Box));
            Assert.Empty(board.Window.History.Document.Strokes);
            return Task.CompletedTask;
        });
}
