using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Painel da ferramenta Química e o menu do clique direito num átomo ou numa ligação.</summary>
public partial class MainWindow
{
    private readonly List<(ToggleButton Button, ChemistryChoice Choice)> _chemistryButtons = [];

    private void SetUpChemistry()
    {
        foreach (ChemistryChoice choice in Enum.GetValues<ChemistryChoice>())
        {
            if (choice is ChemistryChoice.Benzene or ChemistryChoice.Carbon or ChemistryChoice.Plus)
            {
                ChemistryOptions.Children.Add(new Border { Classes = { "separator" } });
            }

            var button = new ToggleButton { Content = new ChemistryIcon { Choice = choice, Width = 22, Height = 22 } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text($"Chemistry.{choice}"));
            button.Click += (_, _) => SetChemistryChoice(choice);
            ChemistryOptions.Children.Add(button);
            _chemistryButtons.Add((button, choice));
        }

        Board.ChemistryContextRequested += (_, target) => ShowChemistryMenu(target.Molecule, target.Atom, target.Bond);
        UpdateChemistryButtons();
    }

    internal void SetChemistryChoice(ChemistryChoice choice)
    {
        Board.ChemistryChoice = choice;
        UpdateChemistryButtons();
    }

    private void UpdateChemistryButtons()
    {
        foreach ((ToggleButton button, ChemistryChoice choice) in _chemistryButtons)
        {
            button.IsChecked = choice == Board.ChemistryChoice;
        }
    }

    private void ShowChemistryMenu(ItemId moleculeId, int? atom, int? bond)
    {
        if (_history.Document.FindItem(moleculeId) is not MoleculeItem molecule)
        {
            return;
        }

        void Change(MoleculeItem changed, string description) =>
            _history.Execute(DocumentCommands.ReplaceItem(_history.Document, moleculeId, changed, description));

        var items = new List<MenuItem>();
        if (atom is int a)
        {
            items.Add(Item(Text("Chemistry.OtherLabel"), () => AskAtomLabel(moleculeId, a)));
            items.Add(Item(Text("Chemistry.RemoveAtom"), () => Change(molecule.RemoveAtom(a), "Remover átomo")));
        }
        else if (bond is int b)
        {
            items.Add(Item(Text("Chemistry.SingleBond"), () => Change(molecule.SetBondOrder(b, 1), "Mudar a ligação")));
            items.Add(Item(Text("Chemistry.DoubleBond"), () => Change(molecule.SetBondOrder(b, 2), "Mudar a ligação")));
            items.Add(Item(Text("Chemistry.TripleBond"), () => Change(molecule.SetBondOrder(b, 3), "Mudar a ligação")));
            items.Add(Item(Text("Chemistry.RemoveBond"), () => Change(molecule.RemoveBond(b), "Remover ligação")));
        }

        var menu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.Pointer };
        menu.Open(Board);
    }

    /// <summary>Rótulo livre para o átomo (OH, NH2, COOH, Na...), digitado numa caixa no ponto do mouse.</summary>
    private void AskAtomLabel(ItemId moleculeId, int atom)
    {
        if (_history.Document.FindItem(moleculeId) is not MoleculeItem molecule)
        {
            return;
        }

        var box = new TextBox { Text = molecule.Atoms[atom].Label, Width = 120, PlaceholderText = "OH, NH2, COOH" };
        var flyout = new Flyout { Content = box, Placement = PlacementMode.Pointer };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _history.Document.FindItem(moleculeId) is MoleculeItem current)
            {
                _history.Execute(DocumentCommands.ReplaceItem(_history.Document, moleculeId, current.SetLabel(atom, (box.Text ?? "").Trim()), "Mudar o átomo"));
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
