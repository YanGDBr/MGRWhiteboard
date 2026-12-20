using Avalonia;
using Avalonia.Input;

using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Vetor com rótulo e componentes, ângulo e plano inclinado pela ferramenta Física.</summary>
public sealed class PhysicsUiTests(ITestOutputHelper output)
{
    [Fact]
    public Task VectorsAnglesAndTheInclinedPlaneAreDrawnFromTheShapesPanel() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.Y);
            Assert.Equal(MGR.App.Board.BoardTool.Physics, board.Window.Board.Tool);
            board.Window.SetPhysicsChoice(MGR.App.Board.PhysicsChoice.InclinedPlane);
            board.DragOnBoard(new Point(80, 340), new Point(360, 180));
            Assert.Equal(3, board.Window.History.Document.Items.Count);
            Assert.Single(board.Window.History.Document.Groups);

            VectorItem? placed = null;
            board.Window.Board.VectorPlaced += (_, v) => placed = v;
            board.Window.SetPhysicsChoice(MGR.App.Board.PhysicsChoice.Vector);
            board.DragOnBoard(new Point(470, 250), new Point(610, 130));
            Assert.NotNull(placed);
            board.Key(Key.Escape);
            board.Window.SetItemLabel(placed!.Id, "F_1");
            board.Window.ToggleComponents(placed.Id);
            VectorItem vector = Assert.IsType<VectorItem>(board.Window.History.Document.FindItem(placed.Id));
            Assert.Equal("F_1", vector.Label);
            Assert.True(vector.ShowComponents);

            board.Window.SetPhysicsChoice(MGR.App.Board.PhysicsChoice.Angle);
            board.DragOnBoard(new Point(720, 230), new Point(780, 180));
            Assert.Single(board.Window.History.Document.Items.OfType<AngleItem>(), a => a.Vertex.X > 600);
            output.WriteLine(board.Snapshot("physics.png"));
            return Task.CompletedTask;
        });
}
