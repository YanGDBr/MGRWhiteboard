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
    public Task TheSelectToolClicksAndSelectsAnAreaWithARectangle() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(100, 100), new Point(220, 100));
            board.DragOnBoard(new Point(100, 300), new Point(220, 300));
            var shape = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(400, 80), (520, 80), (520, 180), (400, 180)], StrokeStyle.Default);
            board.Window.History.Execute(DocumentCommands.AddItem(shape));
            Stroke top = board.Window.History.Document.Strokes.OrderBy(s => s.Bounds.Top).First();

            // V escolhe Selecionar, que fica no grupo da Mão.
            board.Key(Key.V);
            Assert.Equal(BoardTool.Select, board.Window.Board.Tool);
            Assert.True(board.Window.NavGroupButton.IsChecked);
            Assert.True(board.Window.SelectButton.IsChecked);

            // Clique seleciona o que está embaixo, como no laço.
            board.ClickOnBoard(ToScreen(board, 160, 101));
            Assert.Equal([top.Id], board.Window.Board.Selection);

            // Arrastar no vazio seleciona o que fica dentro do retângulo (o traço de cima e a forma, não o de baixo).
            board.DragOnBoard(ToScreen(board, 80, 60), ToScreen(board, 300, 120), ToScreen(board, 560, 200));
            Assert.Equal([top.Id], board.Window.Board.Selection);
            Assert.Equal([shape.Id], board.Window.Board.SelectedItems);

            // Trocar para uma caneta limpa a seleção; a Física ficou com o Y.
            board.Key(Key.Y);
            Assert.Equal(BoardTool.Physics, board.Window.Board.Tool);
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

    [Fact]
    public Task SelectionMenuBringsItemsToTheFront() =>
        BoardDriver.RunAsync(board =>
        {
            var below = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(300, 200), (400, 200), (400, 300), (300, 300)], StrokeStyle.Default, fill: FillStyle.Solid);
            var above = new ShapeItem(ItemId.New(), ShapeKind.Ellipse, [(380, 280), (440, 280), (380, 325)], new StrokeStyle(0xFFE03131, 2), fill: FillStyle.Solid);
            board.Window.History.Execute(DocumentCommands.AddItem(below));
            board.Window.History.Execute(DocumentCommands.AddItem(above));
            board.Key(Key.L);

            // O clique pega o de cima; o retângulo de baixo, clicado onde só ele está, vai para a frente.
            board.ClickOnBoard(ToScreen(board, 380, 280));
            Assert.Equal([above.Id], board.Window.Board.SelectedItems);

            // O canto vazio da elipse (dentro da área dela, fora da figura) pega o retângulo de baixo.
            board.ClickOnBoard(ToScreen(board, 325, 240));
            Assert.Equal([below.Id], board.Window.Board.SelectedItems);
            board.ClickOnBoard(ToScreen(board, 380, 280));
            board.ClickOnBoard(ToScreen(board, 310, 210));
            Assert.Equal([below.Id], board.Window.Board.SelectedItems);
            BoardDriver.Choose(board.Window.BuildSelectionMenu(), "Trazer para frente");

            Assert.Equal([above.Id, below.Id], board.Window.History.Document.Items.Select(i => i.Id));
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

/// <summary>Shift enquanto desenha: reta presa a 15°.</summary>
public sealed class StraightLineTests
{
    [Theory]
    [InlineData(300, 112, 0)]
    [InlineData(250, 260, 45)]
    [InlineData(104, 300, 90)]
    public Task ShiftDrawsAStraightLineSnappedTo15Degrees(double endX, double endY, double expectedDegrees) =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;
            Point start = new(100, 100);
            board.Window.MouseDown(origin + start, MouseButton.Left, RawInputModifiers.Shift);
            for (int i = 1; i <= 20; i++)
            {
                // Caminho torto de propósito: só o ponto final conta.
                Point at = start + ((new Point(endX, endY) - start) * (i / 20.0)) + new Vector(0, 15 * Math.Sin(i));
                board.Window.MouseMove(origin + at, RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
            }

            board.Window.MouseMove(origin + new Point(endX, endY), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
            board.Window.MouseUp(origin + new Point(endX, endY), MouseButton.Left, RawInputModifiers.Shift);

            Stroke stroke = Assert.Single(board.Window.History.Document.Strokes);
            InkPoint first = stroke.Points[0], last = stroke.Points[^1];
            double degrees = Math.Atan2(last.Y - first.Y, last.X - first.X) * 180 / Math.PI;
            Assert.Equal(expectedDegrees, degrees, 1);
            foreach (InkPoint point in stroke.Points)
            {
                // Todos os pontos sobre a reta.
                double cross = ((last.X - first.X) * (point.Y - first.Y)) - ((last.Y - first.Y) * (point.X - first.X));
                Assert.True(Math.Abs(cross) / Math.Max(1, Math.Sqrt(Math.Pow(last.X - first.X, 2) + Math.Pow(last.Y - first.Y, 2))) < 0.5);
            }

            return Task.CompletedTask;
        });
}
