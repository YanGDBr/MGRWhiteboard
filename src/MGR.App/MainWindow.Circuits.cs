using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Painel da ferramenta Circuitos (fio e componentes) e o menu do clique direito num componente ou fio.</summary>
public partial class MainWindow
{
    private readonly List<(ToggleButton Button, CircuitPart? Part)> _circuitButtons = [];

    private void SetUpCircuits()
    {
        foreach (CircuitPart? part in new CircuitPart?[] { null }.Concat(Enum.GetValues<CircuitPart>().Cast<CircuitPart?>()))
        {
            var button = new ToggleButton { Content = new CircuitPartIcon { Part = part, Width = 24, Height = 22 } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text(part is null ? "Circuit.Wire" : $"Circuit.{part}"));
            button.Click += (_, _) => SetCircuitChoice(part);
            CircuitOptions.Children.Add(button);
            _circuitButtons.Add((button, part));
        }

        Board.CircuitContextRequested += (_, target) => ShowCircuitMenu(target.Circuit, target.Component, target.Wire);
        UpdateCircuitButtons();
    }

    /// <summary>Escolhe o componente (ou o fio, com nulo) da ferramenta Circuitos.</summary>
    internal void SetCircuitChoice(CircuitPart? part)
    {
        Board.CircuitChoice = part;
        UpdateCircuitButtons();
    }

    private void UpdateCircuitButtons()
    {
        foreach ((ToggleButton button, CircuitPart? part) in _circuitButtons)
        {
            button.IsChecked = part == Board.CircuitChoice;
        }
    }

    private void ShowCircuitMenu(ItemId circuitId, int? component, int? wire)
    {
        if (_history.Document.FindItem(circuitId) is not CircuitItem circuit)
        {
            return;
        }

        void Change(CircuitItem changed, string description) =>
            _history.Execute(DocumentCommands.ReplaceItem(_history.Document, circuitId, changed, description));

        var items = new List<MenuItem>();
        if (component is int c)
        {
            items.Add(Item(Text("Circuit.Rotate"), () => Change(circuit.RotateComponent(c), "Girar componente")));
            items.Add(Item(Text("Circuit.Relabel"), () => AskCircuitLabel(circuitId, c)));
            items.Add(Item(Text("Circuit.RemoveComponent"), () => Change(circuit.RemoveComponent(c), "Remover componente")));
        }
        else if (wire is int w)
        {
            items.Add(Item(Text("Circuit.RemoveWire"), () => Change(circuit.RemoveWire(w), "Remover fio")));
        }

        var menu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.Pointer };
        menu.Open(Board);
    }

    private void AskCircuitLabel(ItemId circuitId, int component)
    {
        if (_history.Document.FindItem(circuitId) is not CircuitItem circuit)
        {
            return;
        }

        var box = new TextBox { Text = circuit.Components[component].Label, Width = 120, PlaceholderText = "R_1" };
        var flyout = new Flyout { Content = box, Placement = PlacementMode.Pointer };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _history.Document.FindItem(circuitId) is CircuitItem current)
            {
                _history.Execute(DocumentCommands.ReplaceItem(_history.Document, circuitId, current.RelabelComponent(component, (box.Text ?? "").Trim()), "Mudar o rótulo"));
                flyout.Hide();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                flyout.Hide();
                e.Handled = true;
            }
        };
        flyout.Opened += (_, _) => box.Focus();
        flyout.ShowAt(Board, showAtPointer: true);
    }
}
