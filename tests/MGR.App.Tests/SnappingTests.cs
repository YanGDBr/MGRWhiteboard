using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Guias ao mover, encaixe na grade e Alt para desligar.</summary>
public sealed class SnappingTests
{
    [Theory]
    [InlineData(false, 100)]
    [InlineData(true, 103)]
    public Task DraggedObjectsLineUpWithTheirNeighbours(bool alt, double expectedLeft) =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.UpdateSettings(board.Window.Settings with { Background = BoardBackground.Plain });
            ShapeItem anchor = Rectangle(100, 100, 200, 160);
            ShapeItem moved = Rectangle(300, 300, 380, 350);
            board.Window.History.Execute(DocumentCommands.AddItem(anchor));
            board.Window.History.Execute(DocumentCommands.AddItem(moved));
            board.Key(Key.L);

            // Aperta sobre o retângulo de baixo e arrasta até a borda esquerda ficar 3 px depois da do outro (300 - 197).
            Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;
            RawInputModifiers modifiers = alt ? RawInputModifiers.Alt : RawInputModifiers.None;
            board.Window.MouseDown(origin + new Point(340, 325), MouseButton.Left, modifiers);
            for (int i = 1; i <= 10; i++)
            {
                board.Window.MouseMove(origin + new Point(340 - (19.7 * i), 325 - (10 * i)), RawInputModifiers.LeftMouseButton | modifiers);
            }

            Assert.Equal(alt ? 0 : 1, board.Window.Board.Guides.Count);
            board.Window.MouseUp(origin + new Point(143, 225), MouseButton.Left, modifiers);

            var after = (ShapeItem)board.Window.History.Document.Items.Single(i => i.Id == moved.Id);
            Assert.Equal(expectedLeft, after.Points.Min(p => p.X), 1);
            Assert.Empty(board.Window.Board.Guides);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ShapesSnapToTheGridBackground() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            board.Window.SetShapePreset(ShapePreset.Rectangle);
            board.Window.UpdateSettings(board.Window.Settings with { Background = BoardBackground.Grid });

            board.DragOnBoard(new Point(101, 99), new Point(171, 147));

            var placed = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal((96.0, 96.0, 168.0, 144.0), (placed.Points.Min(p => p.X), placed.Points.Min(p => p.Y), placed.Points.Max(p => p.X), placed.Points.Max(p => p.Y)));
            return Task.CompletedTask;
        });

    private static ShapeItem Rectangle(double left, double top, double right, double bottom) =>
        new(ItemId.New(), ShapeKind.Rectangle, [(left, top), (right, top), (right, bottom), (left, bottom)], StrokeStyle.Default);
}
