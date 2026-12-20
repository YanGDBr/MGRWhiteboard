using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Física separada das Formas, tamanho dos desenhos, ligações que acertam o átomo e tabela periódica.</summary>
public sealed class DiagramAndPeriodicTests(ITestOutputHelper output)
{
    [Fact]
    public Task PhysicsHasItsOwnToolAndSizesApplyToNewAndSelectedDrawings() =>
        BoardDriver.RunAsync(board =>
        {
            // As formas de física saíram do painel de Formas.
            Assert.Equal(Enum.GetValues<ShapePreset>().Length - 3, board.Window.ShapeOptions.Children.Count);

            board.Key(Key.V);
            board.Window.ChooseDiagramSize(DiagramSize.Large);
            Assert.Equal(DiagramSize.Large, board.Window.Settings.DiagramSize);
            board.Window.SetPhysicsChoice(PhysicsChoice.Vector);
            board.DragOnBoard(new Point(150, 300), new Point(330, 200));
            board.Key(Key.Escape);
            VectorItem vector = Assert.IsType<VectorItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(1.4, vector.Size, 6);

            board.Key(Key.Q);
            board.Window.SetChemistryChoice(ChemistryChoice.Benzene);
            board.ClickOnBoard(new Point(520, 250));
            MoleculeItem ring = Assert.Single(board.Window.History.Document.Items.OfType<MoleculeItem>());
            Assert.Equal(56, ring.BondLength, 6);
            output.WriteLine(board.Snapshot("sizes-large.png"));

            // Com o laço, o tamanho muda o que está selecionado (cada um em volta do próprio centro).
            board.Key(Key.L);
            board.Window.Board.Select([], [vector.Id, ring.Id]);
            board.Window.ChooseDiagramSize(DiagramSize.Small);
            Assert.Equal(0.7, Assert.IsType<VectorItem>(board.Window.History.Document.FindItem(vector.Id)).Size, 6);
            Assert.Equal(28, Assert.IsType<MoleculeItem>(board.Window.History.Document.FindItem(ring.Id)).BondLength, 6);
            Assert.Equal(DiagramSize.Large, board.Window.Board.DiagramSize);
            Assert.Equal("Mudar o tamanho", board.Window.History.UndoDescription);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ReferenceCardIsATableAndItsAreaCanBeMarkedWithASubject() =>
        BoardDriver.RunAsync(board =>
        {
            // A ficha de valores notáveis entra como uma tabela com as fórmulas nas células.
            List<BoardItem> card = board.Window.InsertDiagram(Diagram.TrigValues);
            Assert.Single(card.OfType<TableItem>());
            Assert.Contains(card.OfType<TextItem>(), t => t.IsFormula && t.Text == @"\frac{\sqrt{3}}{2}");

            // O menu tem os assuntos das três matérias; marcar um cria o lugar com o nome dele.
            var areas = Assert.IsAssignableFrom<IEnumerable<MenuItem>>(board.Window.SubjectMenuItem.ItemsSource).ToList();
            Assert.Equal(["Matemática", "Física", "Química"], areas.Select(a => a.Header));
            board.Window.MarkSubject("Trigonometry");
            Assert.Equal("Assunto: Trigonometria", Assert.Single(board.Window.History.Document.Places).Name);
            output.WriteLine(board.Snapshot("reference-card.png"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task ToolbarButtonOffersTheDrawingsAndTheSubjects() =>
        BoardDriver.RunAsync(board =>
        {
            // Desligados na interface (o código fica): nem o botão, nem o menu, nem a paleta os mostram.
            Assert.False(board.Window.DiagramsButton.IsVisible);
            Assert.False(board.Window.DiagramMenuItem.IsVisible);
            Assert.False(board.Window.TemplateMenuItem.IsVisible);
            Assert.DoesNotContain(board.Window.BuildCommands(), c => c.Title.StartsWith("Desenho:", StringComparison.Ordinal) || c.Title.StartsWith("Modelo", StringComparison.Ordinal));

            // O botão continua montado por baixo: as matérias, a consulta e "Marcar assunto".
            var flyout = Assert.IsType<MenuFlyout>(board.Window.DiagramsButton.Flyout);
            var menus = Assert.IsAssignableFrom<IEnumerable<Control>>(flyout.ItemsSource).OfType<MenuItem>().ToList();
            Assert.Equal(["Matemática", "Física", "Química", "Consulta (formulários e tabelas)", "Marcar assunto"], menus.Select(m => m.Header));

            // Escolher um desenho o insere como os do menu ☰ (um grupo que um desfazer tira).
            MenuItem lens = Assert.IsAssignableFrom<IEnumerable<MenuItem>>(menus[1].ItemsSource).First();
            lens.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.NotEmpty(board.Window.History.Document.Items);
            board.Window.History.Undo();
            Assert.Empty(board.Window.History.Document.Items);
            return Task.CompletedTask;
        });

    [Fact]
    public Task DraggingFromOneAtomToAnotherBondsThemDirectly() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.Q);
            board.Window.SetChemistryChoice(ChemistryChoice.Oxygen);
            board.ClickOnBoard(new Point(200, 200));
            board.Window.SetChemistryChoice(ChemistryChoice.Nitrogen);
            board.ClickOnBoard(new Point(420, 270));
            Assert.Equal(2, board.Window.History.Document.Items.Count);

            // Passar o mouse sobre um átomo o destaca.
            Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;
            board.Window.MouseMove(origin + new Point(203, 204));
            Assert.NotNull(board.Window.Board.ChemistryHover);

            // Do O ao N, longe e fora dos 30 graus: a ligação vai direto de um ao outro.
            board.Window.SetChemistryChoice(ChemistryChoice.DoubleBond);
            board.DragOnBoard(new Point(203, 204), new Point(300, 240), new Point(416, 266));
            MoleculeItem molecule = Assert.IsType<MoleculeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(["O", "N"], molecule.Atoms.Select(a => a.Label));
            MoleculeBond bond = Assert.Single(molecule.Bonds);
            Assert.Equal(2, bond.Order);
            output.WriteLine(board.Snapshot("chemistry-direct-bond.png"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task AnyElementCanBePickedFromThePeriodicTable() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.Q);
            Control table = board.Window.BuildPeriodicTable();
            Assert.Equal(118, table.GetLogicalDescendants().OfType<Button>().Count());

            board.Window.PickElement("Fe");
            Assert.Equal(ChemistryChoice.PickedElement, board.Window.Board.ChemistryChoice);
            board.ClickOnBoard(new Point(300, 250));
            MoleculeItem iron = Assert.IsType<MoleculeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal("Fe", Assert.Single(iron.Atoms).Label);

            board.Window.OpenPeriodicTable();
            Dispatcher.UIThread.RunJobs();
            output.WriteLine(board.Snapshot("periodic-table.png"));
            return Task.CompletedTask;
        });
}
