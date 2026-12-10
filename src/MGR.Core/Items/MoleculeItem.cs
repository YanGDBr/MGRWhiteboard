using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Átomo da fórmula estrutural. Rótulo vazio é carbono implícito (só o vértice da linha).</summary>
public sealed record MoleculeAtom(double X, double Y, string Label, int Charge);

/// <summary>Ligação entre dois átomos (índices), simples, dupla ou tripla.</summary>
public sealed record MoleculeBond(int A, int B, int Order);

/// <summary>Anéis prontos.</summary>
public enum RingKind
{
    /// <summary>Benzeno: hexágono com ligações duplas alternadas.</summary>
    Benzene,

    Cyclohexane,

    Cyclopentane,
}

/// <summary>
/// Fórmula estrutural (esqueleto, como na química orgânica): átomos e ligações. As ligações novas saem
/// com comprimento fixo, em ângulos múltiplos de 30 graus, e uma ponta que cai sobre um átomo existente
/// se liga a ele (fecha anéis). Todas as edições devolvem uma molécula nova (versão maior).
/// </summary>
public sealed class MoleculeItem : BoardItem
{
    public const double DefaultBondLength = 40;

    public MoleculeItem(ItemId id, ImmutableArray<MoleculeAtom> atoms, ImmutableArray<MoleculeBond> bonds, StrokeStyle style, double bondLength = DefaultBondLength, int version = 1)
        : base(id, version)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bondLength);
        Atoms = atoms.IsDefault ? [] : atoms;
        Bonds = bonds.IsDefault ? [] : bonds;
        Style = style;
        BondLength = bondLength;
    }

    public ImmutableArray<MoleculeAtom> Atoms { get; }

    public ImmutableArray<MoleculeBond> Bonds { get; }

    public StrokeStyle Style { get; }

    public double BondLength { get; }

    public override Bounds Bounds
    {
        get
        {
            Bounds area = Bounds.Empty;
            foreach (MoleculeAtom atom in Atoms)
            {
                area = area.Union(new Bounds(atom.X, atom.Y, atom.X, atom.Y));
            }

            return area.IsEmpty ? area : area.Inflate(BondLength * 0.45);
        }
    }

    /// <summary>Átomo a até <paramref name="reach"/> do ponto (o mais perto), se houver.</summary>
    public int? AtomAt(double x, double y, double reach)
    {
        int? best = null;
        double bestDistance = reach;
        for (int i = 0; i < Atoms.Length; i++)
        {
            double d = Distance(Atoms[i].X, Atoms[i].Y, x, y);
            if (d <= bestDistance)
            {
                best = i;
                bestDistance = d;
            }
        }

        return best;
    }

    /// <summary>Ligação a até <paramref name="reach"/> do ponto, se houver.</summary>
    public int? BondAt(double x, double y, double reach)
    {
        for (int i = 0; i < Bonds.Length; i++)
        {
            MoleculeAtom a = Atoms[Bonds[i].A], b = Atoms[Bonds[i].B];
            if (SegmentDistance(a.X, a.Y, b.X, b.Y, x, y) <= reach)
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>Vizinhos de um átomo.</summary>
    public IEnumerable<int> Neighbours(int atom) =>
        Bonds.Where(b => b.A == atom || b.B == atom).Select(b => b.A == atom ? b.B : b.A);

    /// <summary>
    /// Direção (graus anti-horários) da próxima ligação a partir do átomo: sem vizinhos, 30°; com um, o
    /// zigue-zague (120° do vizinho, mais na horizontal); com mais, o meio do maior espaço livre.
    /// </summary>
    public double NextDirection(int atom)
    {
        List<double> around = [.. Neighbours(atom).Select(n => AngleTo(Atoms[atom], Atoms[n]))];
        if (around.Count == 0)
        {
            return 30;
        }

        if (around.Count == 1)
        {
            double first = around[0] + 120, second = around[0] - 120;
            return Math.Abs(Math.Cos(first * Math.PI / 180)) >= Math.Abs(Math.Cos(second * Math.PI / 180)) ? first : second;
        }

        double sx = around.Sum(a => Math.Cos(a * Math.PI / 180)), sy = around.Sum(a => Math.Sin(a * Math.PI / 180));
        return Math.Abs(sx) + Math.Abs(sy) < 1e-6 ? around[0] + 90 : (Math.Atan2(-sy, -sx) * 180 / Math.PI);
    }

    /// <summary>
    /// Nova ligação saindo do átomo (ou de um átomo novo no ponto), na direção dada arredondada a 30°.
    /// A ponta reaproveita um átomo que já esteja ali.
    /// </summary>
    public MoleculeItem AddBond(int? from, (double X, double Y) start, double directionDegrees, int order = 1)
    {
        List<MoleculeAtom> atoms = [.. Atoms];
        int a = from ?? AddAtom(atoms, start.X, start.Y);
        double angle = Math.Round(directionDegrees / 30) * 30 * Math.PI / 180;
        double x = atoms[a].X + (BondLength * Math.Cos(angle)), y = atoms[a].Y - (BondLength * Math.Sin(angle));
        int b = FindOrAdd(atoms, x, y);
        if (a == b)
        {
            return this;
        }

        List<MoleculeBond> bonds = [.. Bonds];
        int existing = bonds.FindIndex(bond => (bond.A == a && bond.B == b) || (bond.A == b && bond.B == a));
        if (existing >= 0)
        {
            bonds[existing] = bonds[existing] with { Order = order };
        }
        else
        {
            bonds.Add(new MoleculeBond(a, b, order));
        }

        return With([.. atoms], [.. bonds]);
    }

    /// <summary>Liga dois átomos que já existem (qualquer distância); se já estão ligados, muda a ordem.</summary>
    public MoleculeItem AddBondBetween(int a, int b, int order = 1)
    {
        if (a == b)
        {
            return this;
        }

        int existing = -1;
        for (int i = 0; i < Bonds.Length && existing < 0; i++)
        {
            if ((Bonds[i].A == a && Bonds[i].B == b) || (Bonds[i].A == b && Bonds[i].B == a))
            {
                existing = i;
            }
        }

        return existing >= 0
            ? With(Atoms, Bonds.SetItem(existing, Bonds[existing] with { Order = Math.Clamp(order, 1, 3) }))
            : With(Atoms, Bonds.Add(new MoleculeBond(a, b, Math.Clamp(order, 1, 3))));
    }

    /// <summary>Um átomo novo no ponto, ligado a um átomo que já existe.</summary>
    public MoleculeItem AddBondToAtom((double X, double Y) start, int atom, int order = 1)
    {
        List<MoleculeAtom> atoms = [.. Atoms];
        int a = AddAtom(atoms, start.X, start.Y);
        return new MoleculeItem(Id, [.. atoms], Bonds, Style, BondLength, Version).AddBondBetween(a, atom, order);
    }

    public MoleculeItem SetBondOrder(int bond, int order) =>
        With(Atoms, Bonds.SetItem(bond, Bonds[bond] with { Order = Math.Clamp(order, 1, 3) }));

    public MoleculeItem SetLabel(int atom, string label) =>
        With(Atoms.SetItem(atom, Atoms[atom] with { Label = label == "C" ? "" : label }), Bonds);

    public MoleculeItem AddCharge(int atom, int delta)
    {
        int charge = Math.Clamp(Atoms[atom].Charge + delta, -3, 3);
        return With(Atoms.SetItem(atom, Atoms[atom] with { Charge = charge }), Bonds);
    }

    /// <summary>Átomo solto com rótulo (O, Na⁺...), para começar uma molécula pelo elemento.</summary>
    public MoleculeItem AddLoneAtom(double x, double y, string label)
    {
        List<MoleculeAtom> atoms = [.. Atoms];
        AddAtom(atoms, x, y, label);
        return With([.. atoms], Bonds);
    }

    public MoleculeItem RemoveBond(int bond) => With(Atoms, Bonds.RemoveAt(bond));

    /// <summary>Tira o átomo e as ligações dele; os índices dos outros são refeitos.</summary>
    public MoleculeItem RemoveAtom(int atom)
    {
        int Shift(int i) => i > atom ? i - 1 : i;
        ImmutableArray<MoleculeBond> bonds = [.. Bonds.Where(b => b.A != atom && b.B != atom).Select(b => new MoleculeBond(Shift(b.A), Shift(b.B), b.Order))];
        return With(Atoms.RemoveAt(atom), bonds);
    }

    /// <summary>Anel solto com centro no ponto (um vértice em cima).</summary>
    public MoleculeItem AddRing(RingKind kind, double centerX, double centerY)
    {
        int n = Sides(kind);
        double radius = BondLength / (2 * Math.Sin(Math.PI / n));
        List<(double X, double Y)> vertices = [.. Enumerable.Range(0, n).Select(i =>
        {
            double angle = (Math.PI / 2) + (i * 2 * Math.PI / n);
            return (centerX + (radius * Math.Cos(angle)), centerY - (radius * Math.Sin(angle)));
        })];
        return Ring(kind, vertices);
    }

    /// <summary>Anel preso a um átomo, do lado oposto às ligações que ele já tem.</summary>
    public MoleculeItem AddRingAtAtom(RingKind kind, int atom)
    {
        int n = Sides(kind);
        double radius = BondLength / (2 * Math.Sin(Math.PI / n));
        MoleculeAtom a = Atoms[atom];
        List<double> around = [.. Neighbours(atom).Select(i => AngleTo(a, Atoms[i]))];
        double away = around.Count == 0 ? 90 : (Math.Atan2(-around.Sum(x => Math.Sin(x * Math.PI / 180)), -around.Sum(x => Math.Cos(x * Math.PI / 180))) * 180 / Math.PI);
        double cx = a.X + (radius * Math.Cos(away * Math.PI / 180)), cy = a.Y - (radius * Math.Sin(away * Math.PI / 180));
        double start = Math.Atan2(-(a.Y - cy), a.X - cx);
        List<(double X, double Y)> vertices = [.. Enumerable.Range(0, n).Select(i =>
        {
            double angle = start + (i * 2 * Math.PI / n);
            return (cx + (radius * Math.Cos(angle)), cy - (radius * Math.Sin(angle)));
        })];
        return Ring(kind, vertices);
    }

    /// <summary>Anel que divide uma ligação com o que já existe (anéis fundidos), do lado do ponto dado.</summary>
    public MoleculeItem AddRingOnBond(RingKind kind, int bond, double sideX, double sideY)
    {
        int n = Sides(kind);
        MoleculeAtom a = Atoms[Bonds[bond].A], b = Atoms[Bonds[bond].B];
        double mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
        double length = Math.Max(1e-9, Distance(a.X, a.Y, b.X, b.Y));
        double nx = -(b.Y - a.Y) / length, ny = (b.X - a.X) / length;
        if (((sideX - mx) * nx) + ((sideY - my) * ny) < 0)
        {
            (nx, ny) = (-nx, -ny);
        }

        double apothem = length / (2 * Math.Tan(Math.PI / n));
        double cx = mx + (nx * apothem), cy = my + (ny * apothem);
        double radius = length / (2 * Math.Sin(Math.PI / n));
        double start = Math.Atan2(-(a.Y - cy), a.X - cx);

        // O sentido que leva de A para B como segundo vértice.
        double step = 2 * Math.PI / n;
        double bx = cx + (radius * Math.Cos(start + step)), by = cy - (radius * Math.Sin(start + step));
        if (Distance(bx, by, b.X, b.Y) > length * 0.2)
        {
            step = -step;
        }

        List<(double X, double Y)> vertices = [.. Enumerable.Range(0, n).Select(i => (cx + (radius * Math.Cos(start + (i * step))), cy - (radius * Math.Sin(start + (i * step)))))];
        return Ring(kind, vertices);
    }

    /// <summary>Junta outra molécula a esta (para uma ligação entre as duas).</summary>
    public MoleculeItem Merge(MoleculeItem other)
    {
        ArgumentNullException.ThrowIfNull(other);
        int offset = Atoms.Length;
        return With([.. Atoms, .. other.Atoms], [.. Bonds, .. other.Bonds.Select(b => new MoleculeBond(b.A + offset, b.B + offset, b.Order))]);
    }

    public MoleculeItem Restyle(StrokeStyle style) => new(Id, Atoms, Bonds, style, BondLength, Version + 1);

    public override BoardItem Transform(Transform2D transform)
    {
        double scale = Math.Sqrt(Math.Abs(transform.ScaleX * transform.ScaleY));
        ImmutableArray<MoleculeAtom> atoms = [.. Atoms.Select(a =>
        {
            (double x, double y) = transform.Apply(a.X, a.Y);
            return a with { X = x, Y = y };
        })];
        return new MoleculeItem(Id, atoms, Bonds, Style, BondLength * scale, Version + 1);
    }

    /// <summary>A molécula girada em volta do centro (ângulo em radianos, horário na tela).</summary>
    public MoleculeItem Rotate(double centerX, double centerY, double angle) =>
        With([.. Atoms.Select(a =>
        {
            (double x, double y) = Transform2D.Rotate(a.X, a.Y, centerX, centerY, angle);
            return a with { X = x, Y = y };
        })], Bonds);

    public override BoardItem WithId(ItemId id) => new MoleculeItem(id, Atoms, Bonds, Style, BondLength);

    private MoleculeItem Ring(RingKind kind, List<(double X, double Y)> vertices)
    {
        List<MoleculeAtom> atoms = [.. Atoms];
        List<MoleculeBond> bonds = [.. Bonds];
        int[] indexes = [.. vertices.Select(v => FindOrAdd(atoms, v.X, v.Y))];

        // Benzeno: duplas alternadas, começando pela que não encosta numa dupla que já existe.
        int first = bonds.FirstOrDefault(b => (b.A == indexes[0] && b.B == indexes[1]) || (b.A == indexes[1] && b.B == indexes[0]))?.Order == 2 ? 1 : 0;
        for (int i = 0; i < indexes.Length; i++)
        {
            int a = indexes[i], b = indexes[(i + 1) % indexes.Length];
            if (a == b || bonds.Any(bond => (bond.A == a && bond.B == b) || (bond.A == b && bond.B == a)))
            {
                continue;
            }

            int order = kind == RingKind.Benzene && (i + first) % 2 == 0 ? 2 : 1;
            bonds.Add(new MoleculeBond(a, b, order));
        }

        return With([.. atoms], [.. bonds]);
    }

    private int FindOrAdd(List<MoleculeAtom> atoms, double x, double y)
    {
        for (int i = 0; i < atoms.Count; i++)
        {
            if (Distance(atoms[i].X, atoms[i].Y, x, y) <= BondLength * 0.3)
            {
                return i;
            }
        }

        return AddAtom(atoms, x, y);
    }

    private static int AddAtom(List<MoleculeAtom> atoms, double x, double y, string label = "")
    {
        atoms.Add(new MoleculeAtom(x, y, label, 0));
        return atoms.Count - 1;
    }

    private static int Sides(RingKind kind) => kind == RingKind.Cyclopentane ? 5 : 6;

    private static double AngleTo(MoleculeAtom from, MoleculeAtom to) => Math.Atan2(-(to.Y - from.Y), to.X - from.X) * 180 / Math.PI;

    private static double Distance(double x1, double y1, double x2, double y2) => Math.Sqrt(((x1 - x2) * (x1 - x2)) + ((y1 - y2) * (y1 - y2)));

    private static double SegmentDistance(double x1, double y1, double x2, double y2, double px, double py)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double length = (dx * dx) + (dy * dy);
        double t = length <= 1e-12 ? 0 : Math.Clamp((((px - x1) * dx) + ((py - y1) * dy)) / length, 0, 1);
        return Distance(x1 + (t * dx), y1 + (t * dy), px, py);
    }

    private MoleculeItem With(ImmutableArray<MoleculeAtom> atoms, ImmutableArray<MoleculeBond> bonds) =>
        new(Id, atoms, bonds, Style, BondLength, Version + 1);
}
