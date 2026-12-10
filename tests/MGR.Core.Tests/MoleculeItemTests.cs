using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Fórmulas estruturais: cadeia em zigue-zague, anéis (soltos, presos e fundidos), rótulos e arquivo.</summary>
public sealed class MoleculeItemTests
{
    private static MoleculeItem Empty => new(ItemId.New(), [], [], StrokeStyle.Default);

    [Fact]
    public void ClickingAlongAChainMakesAZigzag()
    {
        MoleculeItem chain = Empty.AddBond(null, (0, 0), 30);
        for (int i = 0; i < 3; i++)
        {
            int last = chain.Atoms.Length - 1;
            chain = chain.AddBond(last, (0, 0), chain.NextDirection(last));
        }

        Assert.Equal(5, chain.Atoms.Length);
        Assert.Equal(4, chain.Bonds.Length);

        // As alturas alternam (sobe, desce, sobe, desce) e a cadeia anda sempre para a direita.
        double[] ys = [.. chain.Atoms.Select(a => Math.Round(a.Y, 3))];
        Assert.Equal(ys[0], ys[2]);
        Assert.Equal(ys[1], ys[3]);
        Assert.NotEqual(ys[0], ys[1]);
        Assert.True(chain.Atoms.Zip(chain.Atoms.Skip(1)).All(p => p.Second.X > p.First.X));
    }

    [Fact]
    public void RingsCloseFuseAndAttach()
    {
        MoleculeItem benzene = Empty.AddRing(RingKind.Benzene, 100, 100);
        Assert.Equal(6, benzene.Atoms.Length);
        Assert.Equal(6, benzene.Bonds.Length);
        Assert.Equal(3, benzene.Bonds.Count(b => b.Order == 2));
        Assert.All(benzene.Bonds, b => Assert.Equal(40, Length(benzene, b), 6));

        // Naftaleno: o segundo anel divide uma ligação com o primeiro.
        int shared = benzene.Bonds.Select((b, i) => (b, i)).First(x => benzene.Atoms[x.b.A].X > 100 && benzene.Atoms[x.b.B].X > 100).i;
        MoleculeItem naphthalene = benzene.AddRingOnBond(RingKind.Benzene, shared, 200, 100);
        Assert.Equal(10, naphthalene.Atoms.Length);
        Assert.Equal(11, naphthalene.Bonds.Length);

        MoleculeItem withRing = Empty.AddBond(null, (0, 0), 0).AddRingAtAtom(RingKind.Cyclopentane, 1);
        Assert.Equal(6, withRing.Atoms.Length);
        Assert.Equal(6, withRing.Bonds.Length);
        Assert.True(withRing.Atoms.Skip(2).All(a => a.X > withRing.Atoms[1].X - 1));

        // Uma ligação cuja ponta cai num átomo existente fecha o anel em vez de criar outro átomo.
        MoleculeItem closed = withRing.AddBond(1, (0, 0), 180);
        Assert.Equal(6, closed.Atoms.Length);
    }

    [Fact]
    public void LabelsChargesAndRemovalSurviveSaveAndLoad()
    {
        MoleculeItem acid = Empty.AddBond(null, (0, 0), 30).AddBond(1, (0, 0), -30, order: 2).AddBond(1, (0, 0), 90)
            .SetLabel(2, "O").SetLabel(3, "OH").AddCharge(2, -1);
        Assert.Equal("OH", acid.Atoms[3].Label);
        Assert.Equal(-1, acid.Atoms[2].Charge);
        Assert.Equal("", acid.SetLabel(2, "C").Atoms[2].Label);
        MoleculeItem without = acid.RemoveAtom(0);
        Assert.Equal(3, without.Atoms.Length);
        Assert.Equal(2, without.Bonds.Length);

        var document = new BoardDocument();
        new CommandHistory(document).Execute(DocumentCommands.AddItem(acid));
        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        MoleculeItem loaded = Assert.IsType<MoleculeItem>(Assert.Single(BoardFile.Read(stream).Items));
        Assert.Equal(acid.Atoms, loaded.Atoms);
        Assert.Equal(acid.Bonds, loaded.Bonds);
    }

    private static double Length(MoleculeItem m, MoleculeBond b) =>
        Math.Sqrt(Math.Pow(m.Atoms[b.A].X - m.Atoms[b.B].X, 2) + Math.Pow(m.Atoms[b.A].Y - m.Atoms[b.B].Y, 2));
}
