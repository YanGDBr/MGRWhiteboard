using Avalonia;
using Avalonia.Input;

using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Vetor com rótulo e componentes, ângulo e plano inclinado pela ferramenta Formas.</summary>
public sealed class PhysicsUiTests(ITestOutputHelper output)
{
    [Fact]
    public Task VectorsAnglesAndTheInclinedPlaneAreDrawnFromTheShapesPanel() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            board.Window.SetShapePreset(ShapePreset.InclinedPlane);
            board.DragOnBoard(new Point(80, 340), new Point(360, 180));
            Assert.Equal(3, board.Window.History.Document.Items.Count);
            Assert.Single(board.Window.History.Document.Groups);

            VectorItem? placed = null;
            board.Window.Board.VectorPlaced += (_, v) => placed = v;
            board.Window.SetShapePreset(ShapePreset.Vector);
            board.DragOnBoard(new Point(480, 320), new Point(620, 200));
            Assert.NotNull(placed);
            board.Key(Key.Escape);
            board.Window.SetItemLabel(placed!.Id, "F_1");
            board.Window.ToggleComponents(placed.Id);
            VectorItem vector = Assert.IsType<VectorItem>(board.Window.History.Document.FindItem(placed.Id));
            Assert.Equal("F_1", vector.Label);
            Assert.True(vector.ShowComponents);

            board.Window.SetShapePreset(ShapePreset.Angle);
            board.DragOnBoard(new Point(700, 320), new Point(760, 270));
            Assert.Single(board.Window.History.Document.Items.OfType<AngleItem>(), a => a.Vertex.X > 600);
            output.WriteLine(board.Snapshot("physics.png"));
            return Task.CompletedTask;
        });
}
