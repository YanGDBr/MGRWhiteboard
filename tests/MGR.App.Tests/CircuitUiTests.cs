using Avalonia;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Ferramenta Circuitos: pôr componentes, ligar com fio, mover (o fio acompanha) e girar.</summary>
public sealed class CircuitUiTests(ITestOutputHelper output)
{
    [Fact]
    public Task ComponentsAreWiredMovedAndRotated() =>
        BoardDriver.RunAsync(board =>
        {
            Point At(double x, double y) => board.Window.Board.BoardToScreen(new Point(x, y));
            board.Key(Key.C);
            Assert.Equal(BoardTool.Circuit, board.Window.Board.Tool);

            board.Window.SetCircuitChoice(CircuitPart.Battery);
            board.ClickOnBoard(At(200, 250));
            board.Window.SetCircuitChoice(CircuitPart.Resistor);
            board.ClickOnBoard(At(360, 200));
            Assert.Equal(2, board.Window.History.Document.Items.Count);

            // O fio do terminal direito da bateria ao esquerdo do resistor junta os dois circuitos.
            board.Window.SetCircuitChoice(null);
            board.DragOnBoard(At(230, 250), At(300, 230), At(330, 201));
            CircuitItem circuit = Assert.IsType<CircuitItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(2, circuit.Components.Length);
            CircuitWire wire = Assert.Single(circuit.Wires);
            Assert.NotNull(wire.A.Component);
            Assert.NotNull(wire.B.Component);

            // Arrastar o resistor: o fio continua preso ao terminal.
            board.Window.SetCircuitChoice(CircuitPart.Resistor);
            board.DragOnBoard(At(360, 200), At(380, 170), At(400, 150));
            circuit = Assert.IsType<CircuitItem>(Assert.Single(board.Window.History.Document.Items));
            CircuitComponent resistor = circuit.Components.Single(c => c.Part == CircuitPart.Resistor);
            Assert.Equal((400.0, 150.0), (resistor.X, resistor.Y));
            Assert.Equal((370.0, 150.0), circuit.PositionOf(circuit.Wires[0].B));

            board.ClickOnBoard(At(400, 150));
            circuit = Assert.IsType<CircuitItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(90, circuit.Components.Single(c => c.Part == CircuitPart.Resistor).Rotation);

            board.Window.SetCircuitChoice(CircuitPart.Lamp);
            board.ClickOnBoard(At(470, 250));
            board.Window.SetCircuitChoice(CircuitPart.Ammeter);
            board.ClickOnBoard(At(300, 330));
            output.WriteLine(board.Snapshot("circuit.png"));
            return Task.CompletedTask;
        });
}
