using Avalonia;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Sólidos 3D e polígonos na janela real.</summary>
public sealed class SolidAndPolygonUiTests
{
    private readonly ITestOutputHelper _output;

    public SolidAndPolygonUiTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task DraggingWithTheSolidsToolDrawsTheChosenSolid() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.S);
            Assert.Equal(BoardTool.Solids, board.Window.Board.Tool);
            Assert.True(board.Window.SolidOptions.IsVisible);
            board.Window.SetSolidKind(SolidKind.Cylinder);
            board.DragOnBoard(new Point(100, 100), new Point(180, 260));

            SolidItem cylinder = Assert.IsType<SolidItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(SolidKind.Cylinder, cylinder.Kind);
            Assert.Equal(SolidKind.Cylinder, board.Window.Settings.SolidKind);

            // Cubo: o arraste vira um quadrado; um clique põe um de tamanho padrão.
            board.Window.SetSolidKind(SolidKind.Cube);
            board.DragOnBoard(new Point(300, 100), new Point(400, 160));
            SolidItem cube = (SolidItem)board.Window.History.Document.Items[^1];
            Assert.Equal(cube.Placement.Width, cube.Placement.Height, 6);
            board.ClickOnBoard(new Point(600, 300));
            Assert.Equal(3, board.Window.History.Document.Items.Count);

            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(2, board.Window.History.Document.Items.Count);
            return Task.CompletedTask;
        });

    [Fact]
    public Task TriangleDrawnSideBySideBecomesOneShape() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            board.DragOnBoard([.. Line(new Point(100, 300), new Point(300, 300))]);
            board.DragOnBoard([.. Line(new Point(302, 297), new Point(201, 130))]);
            board.DragOnBoard([.. Line(new Point(198, 133), new Point(103, 296))]);

            ShapeItem triangle = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(ShapeKind.Triangle, triangle.Kind);
            Assert.Contains("triângulo", board.Window.StatusText.Text, StringComparison.Ordinal);

            // O terceiro lado fecha o triângulo direto: desfazer volta aos dois lados de antes dele.
            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(2, board.Window.History.Document.Items.Count);
            return Task.CompletedTask;
        });

    [Fact]
    public Task RoundedSquareBecomesASquare() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            // Quadrado de 160 px com cantos arredondados e o fim passando do começo.
            var path = new List<Point>();
            foreach ((Point from, Point to) in new[] { (new Point(120, 100), new Point(270, 100)), (new Point(280, 110), new Point(280, 250)), (new Point(270, 260), new Point(130, 260)), (new Point(120, 250), new Point(120, 110)) })
            {
                path.AddRange(Line(from, to));
            }

            path.AddRange(Line(new Point(125, 102), new Point(160, 99)));
            board.DragOnBoard([.. path]);

            ShapeItem square = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(ShapeKind.Rectangle, square.Kind);
            Assert.Contains("quadrado", board.Window.StatusText.Text, StringComparison.Ordinal);
            return Task.CompletedTask;
        });

    [Fact]
    public Task SolidsLook() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.S);
            SolidKind[] kinds = Enum.GetValues<SolidKind>();
            for (int i = 0; i < kinds.Length; i++)
            {
                board.Window.SetSolidKind(kinds[i]);
                double left = 30 + ((i % 4) * 210), top = 70 + ((i / 4) * 190);
                board.DragOnBoard(new Point(left, top), new Point(left + 150, top + 150));
            }

            _output.WriteLine(board.Snapshot("solids.png"));
            return Task.CompletedTask;
        });

    private static IEnumerable<Point> Line(Point from, Point to) =>
        Enumerable.Range(0, 21).Select(i => new Point(from.X + ((to.X - from.X) * i / 20), from.Y + ((to.Y - from.Y) * i / 20)));
}
