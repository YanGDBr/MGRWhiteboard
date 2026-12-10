using Avalonia;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Ferramenta Química: cadeia, elemento, anel, troca de ligação e carga.</summary>
public sealed class ChemistryUiTests(ITestOutputHelper output)
{
    [Fact]
    public Task AMoleculeIsBuiltWithClicksAndDrags() =>
        BoardDriver.RunAsync(board =>
        {
            Point At(double x, double y) => board.Window.Board.BoardToScreen(new Point(x, y));
            board.Key(Key.Q);
            Assert.Equal(BoardTool.Chemistry, board.Window.Board.Tool);

            // Uma ligação arrastada para cima e à direita, e dois cliques que continuam o zigue-zague.
            board.Window.SetChemistryChoice(ChemistryChoice.SingleBond);
            board.DragOnBoard(At(150, 260), At(175, 245), At(190, 238));
            MoleculeItem chain = Assert.IsType<MoleculeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(2, chain.Atoms.Length);
            for (int i = 0; i < 2; i++)
            {
                MoleculeAtom last = chain.Atoms[^1];
                board.ClickOnBoard(At(last.X, last.Y));
                chain = Assert.IsType<MoleculeItem>(Assert.Single(board.Window.History.Document.Items));
            }

            Assert.Equal(4, chain.Atoms.Length);
            board.Window.SetChemistryChoice(ChemistryChoice.Oxygen);
            board.ClickOnBoard(At(chain.Atoms[^1].X, chain.Atoms[^1].Y));
            board.Window.SetChemistryChoice(ChemistryChoice.Hydrogen);
            Assert.Equal("O", Assert.IsType<MoleculeItem>(Assert.Single(board.Window.History.Document.Items)).Atoms[^1].Label);

            // Benzeno solto e uma ligação simples dele que vira dupla com um clique.
            board.Window.SetChemistryChoice(ChemistryChoice.Benzene);
            board.ClickOnBoard(At(450, 260));
            MoleculeItem ring = board.Window.History.Document.Items.OfType<MoleculeItem>().Single(m => m.Atoms.Length == 6);
            int single = ring.Bonds.Select((b, i) => (b, i)).First(x => x.b.Order == 1).i;
            MoleculeAtom a = ring.Atoms[ring.Bonds[single].A], b = ring.Atoms[ring.Bonds[single].B];
            board.Window.SetChemistryChoice(ChemistryChoice.DoubleBond);
            board.ClickOnBoard(At((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            ring = board.Window.History.Document.Items.OfType<MoleculeItem>().Single(m => m.Atoms.Length == 6);
            Assert.Equal(4, ring.Bonds.Count(x => x.Order == 2));

            board.Window.SetChemistryChoice(ChemistryChoice.Minus);
            MoleculeItem acid = board.Window.History.Document.Items.OfType<MoleculeItem>().Single(m => m.Atoms.Length == 4);
            board.ClickOnBoard(At(acid.Atoms[^1].X, acid.Atoms[^1].Y));
            Assert.Equal(-1, board.Window.History.Document.Items.OfType<MoleculeItem>().Single(m => m.Atoms.Length == 4).Atoms[^1].Charge);
            output.WriteLine(board.Snapshot("chemistry.png"));
            return Task.CompletedTask;
        });
}
