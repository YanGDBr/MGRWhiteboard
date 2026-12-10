using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Chemistry;
using MGR.Core.Commands;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Painel da ferramenta Química e o menu do clique direito num átomo ou numa ligação.</summary>
public partial class MainWindow
{
    private readonly List<(ToggleButton Button, ChemistryChoice Choice)> _chemistryButtons = [];
    private ToggleButton? _pickedElementButton;
    private Button? _periodicTableButton;
    private Flyout? _periodicTable;

    /// <summary>Botão que abre a tabela periódica (para os testes).</summary>
    internal Button PeriodicTableButton => _periodicTableButton!;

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
            if (choice == ChemistryChoice.PickedElement)
            {
                // O elemento escolhido na tabela aparece aqui depois da primeira escolha, seguido do botão da tabela.
                button.Content = new TextBlock { Classes = { "toolText" }, FontWeight = FontWeight.SemiBold };
                button.IsVisible = false;
                _pickedElementButton = button;
                ChemistryOptions.Children.Add(button);
                _periodicTableButton = new Button { Content = new TextBlock { Text = "Tp", Classes = { "toolText" }, FontWeight = FontWeight.SemiBold } };
                _periodicTableButton.Classes.Add("tool");
                ToolTip.SetTip(_periodicTableButton, Text("Chemistry.PeriodicTable"));
                _periodicTableButton.Click += (_, _) => OpenPeriodicTable();
                ChemistryOptions.Children.Add(_periodicTableButton);
                _chemistryButtons.Add((button, choice));
                continue;
            }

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

    /// <summary>Abre a tabela periódica sobre o botão (montada na primeira vez).</summary>
    internal void OpenPeriodicTable()
    {
        if (_periodicTable is null)
        {
            _periodicTable = new Flyout { Placement = PlacementMode.Top, Content = BuildPeriodicTable() };
            _periodicTable.FlyoutPresenterClasses.Add("wide");
        }

        // Centrada sobre o painel da química, para caber inteira mesmo com o botão perto da borda.
        _periodicTable.ShowAt(ChemistryOptions);
    }

    /// <summary>Escolhe um elemento da tabela para pôr nos átomos (exposto para os testes).</summary>
    internal void PickElement(string symbol)
    {
        Board.PickedElement = symbol;
        if (_pickedElementButton is not null)
        {
            ((TextBlock)_pickedElementButton.Content!).Text = symbol;
            _pickedElementButton.IsVisible = true;
            ToolTip.SetTip(_pickedElementButton, Format("Chemistry.Picked", $"{Text($"Element.{symbol}")} ({symbol})"));
        }

        _periodicTable?.Hide();
        SetChemistryChoice(ChemistryChoice.PickedElement);
        StatusText.Text = Format("Chemistry.Picked", $"{Text($"Element.{symbol}")} ({symbol})");
        ShowToast();
    }

    /// <summary>A tabela periódica: 18 colunas, 7 períodos e, separados, lantanídeos e actinídeos; cores por família.</summary>
    internal Control BuildPeriodicTable()
    {
        const double Cell = 34;
        var grid = new Grid();
        for (int c = 0; c < 18; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(Cell, GridUnitType.Pixel));
        }

        for (int r = 0; r < 10; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(r == 7 ? 10 : Cell + 4, GridUnitType.Pixel));
        }

        foreach (ChemicalElement element in PeriodicTable.Elements)
        {
            var symbol = new TextBlock { Text = element.Symbol, FontSize = 13, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            var number = new TextBlock { Text = element.Number.ToString(CultureInfo.InvariantCulture), FontSize = 8, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.75 };
            var button = new Button
            {
                Width = Cell - 2,
                Height = Cell + 2,
                Padding = new Thickness(0),
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(CategoryColor(element.Category)),
                Content = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center, Children = { number, symbol } },
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(button, Format("Element.Tip", Text($"Element.{element.Symbol}"), element.Symbol, element.Number, element.MassText(CultureInfo.CurrentCulture)));
            string chosen = element.Symbol;
            button.Click += (_, _) => PickElement(chosen);
            Grid.SetRow(button, element.Row - 1);
            Grid.SetColumn(button, element.Column - 1);
            grid.Children.Add(button);
        }

        // Onde ficariam lantanídeos e actinídeos na tabela principal.
        foreach ((int row, string text) in new[] { (5, "57–71"), (6, "89–103") })
        {
            var mark = new TextBlock { Text = text, FontSize = 8, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(mark, row);
            Grid.SetColumn(mark, 2);
            grid.Children.Add(mark);
        }

        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Text("Chemistry.PeriodicTable.Title"), FontWeight = FontWeight.SemiBold },
                grid,
            },
        };
    }

    /// <summary>Tom claro de cada família, translúcido para servir nos dois temas.</summary>
    private static Color CategoryColor(ElementCategory category)
    {
        uint rgb = category switch
        {
            ElementCategory.AlkaliMetal => 0xFF8A8A,
            ElementCategory.AlkalineEarthMetal => 0xFFB86B,
            ElementCategory.TransitionMetal => 0xF2D45C,
            ElementCategory.PostTransitionMetal => 0x8FD18A,
            ElementCategory.Metalloid => 0x6FD3C0,
            ElementCategory.Nonmetal => 0x7FB5FF,
            ElementCategory.Halogen => 0xB39BFF,
            ElementCategory.NobleGas => 0xF09BD8,
            ElementCategory.Lanthanide => 0xFFA98A,
            _ => 0xD9A87A,
        };
        return Color.FromArgb(0x70, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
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
