using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

using MGR.Core.Commands;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Vetores e ângulos: pedir o rótulo depois de desenhar, trocar o rótulo e mostrar as componentes.</summary>
public partial class MainWindow
{
    private void SetUpPhysics() => Board.VectorPlaced += (_, vector) => AskLabel(vector.Id, vector.Label);

    /// <summary>Caixa pequena, no ponto do mouse, para digitar o rótulo (Enter confirma, Esc deixa como está).</summary>
    private void AskLabel(ItemId id, string current)
    {
        var box = new TextBox { Text = current, Width = 120, PlaceholderText = Text("Vector.LabelHint") };
        var flyout = new Flyout { Content = box, Placement = PlacementMode.Pointer };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                SetItemLabel(id, box.Text ?? "");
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

    /// <summary>Troca o rótulo de um vetor ou ângulo (exposto para os testes).</summary>
    internal void SetItemLabel(ItemId id, string label)
    {
        BoardItem? updated = _history.Document.FindItem(id) switch
        {
            VectorItem vector when vector.Label != label => vector.With(label: label.Trim()),
            AngleItem angle when angle.Label != label => angle.With(label: label.Trim()),
            _ => null,
        };
        if (updated is not null)
        {
            _history.Execute(DocumentCommands.ReplaceItem(_history.Document, id, updated, "Mudar o rótulo"));
        }
    }

    /// <summary>Com um vetor ou ângulo selecionado: rótulo e componentes.</summary>
    private List<MenuItem> PhysicsMenu()
    {
        if (Board.Selection.Count > 0 || Board.SelectedItems.Count != 1)
        {
            return [];
        }

        ItemId id = Board.SelectedItems.First();
        return _history.Document.FindItem(id) switch
        {
            VectorItem vector =>
            [
                Item(Text("Vector.Rename"), () => AskLabel(id, vector.Label)),
                Item(Text(vector.ShowComponents ? "Vector.HideComponents" : "Vector.ShowComponents"), () => ToggleComponents(id)),
            ],
            AngleItem angle => [Item(Text("Vector.Rename"), () => AskLabel(id, angle.Label))],
            _ => [],
        };
    }

    internal void ToggleComponents(ItemId id)
    {
        if (_history.Document.FindItem(id) is VectorItem vector)
        {
            _history.Execute(DocumentCommands.ReplaceItem(_history.Document, id, vector.With(showComponents: !vector.ShowComponents),
                vector.ShowComponents ? "Esconder componentes" : "Decompor o vetor"));
        }
    }
}
