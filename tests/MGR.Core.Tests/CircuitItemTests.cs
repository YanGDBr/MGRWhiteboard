using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Circuito: terminais, fios que acompanham os componentes, rótulos, junção e arquivo.</summary>
public sealed class CircuitItemTests
{
    [Fact]
    public void WiresFollowComponentsAndTheCircuitSurvivesSaveAndLoad()
    {
        var circuit = new CircuitItem(ItemId.New(), [], [], StrokeStyle.Default);
        circuit = circuit.AddComponent(CircuitPart.Battery, 0, 0, rotation: 90)
            .AddComponent(CircuitPart.Resistor, 100, -60)
            .AddComponent(CircuitPart.Resistor, 100, 60);
        Assert.Equal(["ε", "R_1", "R_2"], circuit.Components.Select(c => c.Label));

        // Bateria em pé: terminais em cima e embaixo; resistor deitado: à esquerda e à direita.
        Assert.Equal((0.0, -30.0), Round(circuit.TerminalOf(0, 0)));
        Assert.Equal((70.0, -60.0), Round(circuit.TerminalOf(1, 0)));

        circuit = circuit.AddWire(WireEnd.On(0, 0), WireEnd.On(1, 0));
        Assert.Equal(3, circuit.PathOf(circuit.Wires[0]).Count);

        circuit = circuit.MoveComponent(1, 120, -80);
        Assert.Equal((90.0, -80.0), Round(circuit.PositionOf(circuit.Wires[0].B)));
        circuit = circuit.RotateComponent(1);
        Assert.Equal((120.0, -110.0), Round(circuit.PositionOf(circuit.Wires[0].B)));

        // Tirar o componente tira os fios presos a ele e refaz os índices.
        CircuitItem withoutFirst = circuit.AddWire(WireEnd.On(2, 1), WireEnd.At(200, 60)).RemoveComponent(0);
        Assert.Equal(2, withoutFirst.Components.Length);
        Assert.Equal(1, Assert.Single(withoutFirst.Wires).A.Component);

        CircuitItem merged = circuit.Merge(new CircuitItem(ItemId.New(), [], [], StrokeStyle.Default).AddComponent(CircuitPart.Lamp, 300, 0).AddWire(WireEnd.On(0, 0), WireEnd.At(250, 0)));
        Assert.Equal(4, merged.Components.Length);
        Assert.Equal(3, merged.Wires[^1].A.Component);

        var document = new BoardDocument();
        new CommandHistory(document).Execute(DocumentCommands.AddItem(merged));
        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        CircuitItem loaded = Assert.IsType<CircuitItem>(Assert.Single(BoardFile.Read(stream).Items));
        Assert.Equal(merged.Components, loaded.Components);
        Assert.Equal(merged.Wires, loaded.Wires);
    }

    private static (double, double) Round((double X, double Y) p) => (Math.Round(p.X, 6), Math.Round(p.Y, 6));
}
