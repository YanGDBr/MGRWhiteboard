using Avalonia;
using Avalonia.Input;

using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Ferramenta Formas na janela real (headless): esboço vira forma regular; na dúvida, fica livre.</summary>
public sealed class ShapeToolTests
{
    private readonly ITestOutputHelper _output;

    public ShapeToolTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task RoughCircleBecomesAnEllipseItem() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            var random = new Random(5);
            Point[] circle = [.. Enumerable.Range(0, 49).Select(i =>
            {
                double t = 2 * Math.PI * i / 48;
                double r = 80 + ((random.NextDouble() - 0.5) * 6);
                return new Point(300 + (r * Math.Cos(t)), 200 + (r * Math.Sin(t)));
            })];

            board.DragOnBoard(circle);

            ShapeItem shape = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(ShapeKind.Ellipse, shape.Kind);
            Assert.Empty(board.Window.History.Document.Strokes);
            return Task.CompletedTask;
        });

    [Fact]
    public Task LineThenHeadBecomesOneArrowWithOneUndoStep() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            board.DragOnBoard([.. Enumerable.Range(0, 21).Select(i => new Point(100 + (i * 15), 250 + ((i % 2) * 1.5)))]);
            Assert.Equal(ShapeKind.Line, ((ShapeItem)board.Window.History.Document.Items.Single()).Kind);

            board.DragOnBoard(new Point(370, 225), new Point(385, 238), new Point(400, 251), new Point(385, 263), new Point(370, 276));

            ShapeItem arrow = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(ShapeKind.Arrow, arrow.Kind);
            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(ShapeKind.Line, ((ShapeItem)board.Window.History.Document.Items.Single()).Kind);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ScribbleStaysAsFreeInk() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            var random = new Random(11);
            board.DragOnBoard([.. Enumerable.Range(0, 30).Select(_ => new Point(200 + (random.NextDouble() * 120), 150 + (random.NextDouble() * 120)))]);

            Assert.Empty(board.Window.History.Document.Items);
            Assert.Equal(StrokeKind.Free, Assert.Single(board.Window.History.Document.Strokes).Kind);
            _output.WriteLine(board.Snapshot("shape-tool.png"));
            return Task.CompletedTask;
        });
}
