using Avalonia;
using Avalonia.Media;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Items;
using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>O que a ferramenta Química faz no clique.</summary>
public enum ChemistryChoice
{
    SingleBond,
    DoubleBond,
    TripleBond,
    Benzene,
    Cyclohexane,
    Cyclopentane,
    Carbon,
    Oxygen,
    Nitrogen,
    Sulfur,
    Chlorine,
    Bromine,
    Hydrogen,

    /// <summary>O elemento escolhido na tabela periódica (<see cref="BoardCanvas.PickedElement"/>).</summary>
    PickedElement,
    Plus,
    Minus,
}

/// <summary>
/// Ferramenta Química (fórmulas estruturais): ligações saem de um átomo (arrastar escolhe a direção, de
/// 30 em 30 graus; um clique continua o zigue-zague) e um clique numa ligação muda para simples, dupla ou
/// tripla; anéis entram soltos, presos a um átomo ou fundidos numa ligação; elementos e cargas vão no
/// átomo clicado. Clique direito num átomo ou ligação: outro rótulo, ordem, remover.
/// </summary>
public sealed partial class BoardCanvas
{
    public ChemistryChoice ChemistryChoice { get; set; } = ChemistryChoice.SingleBond;

    /// <summary>Clique direito num átomo ou numa ligação de uma molécula.</summary>
    public event EventHandler<(ItemId Molecule, int? Atom, int? Bond)>? ChemistryContextRequested;

    private (ItemId? Molecule, int? Atom, Point Start)? _chemDrag;
    private Point _chemDragNow;
    private (ItemId Molecule, int Atom)? _chemHover;

    /// <summary>Elemento escolhido na tabela periódica (vale com a opção <see cref="ChemistryChoice.PickedElement"/>).</summary>
    public string PickedElement { get; set; } = "Fe";

    /// <summary>Átomo sob o mouse com a ferramenta Química (destacado, para mirar).</summary>
    internal (ItemId Molecule, int Atom)? ChemistryHover => _chemHover;

    private static IEnumerable<MoleculeItem> Molecules(BoardDocument document) => document.Items.OfType<MoleculeItem>().Reverse();

    private (MoleculeItem Molecule, int Atom)? AtomAt(BoardDocument document, Point p)
    {
        foreach (MoleculeItem molecule in Molecules(document))
        {
            // Fácil de pegar: pelo menos 12 px na tela ou um terço da ligação (mais, num átomo com rótulo).
            if (molecule.AtomAt(p.X, p.Y, Math.Max(12 / _viewport.Scale, molecule.BondLength * 0.38)) is int atom)
            {
                return (molecule, atom);
            }
        }

        return null;
    }

    private (MoleculeItem Molecule, int Bond)? BondAt(BoardDocument document, Point p)
    {
        foreach (MoleculeItem molecule in Molecules(document))
        {
            if (molecule.BondAt(p.X, p.Y, 6 / _viewport.Scale) is int bond)
            {
                return (molecule, bond);
            }
        }

        return null;
    }

    private static int? OrderOf(ChemistryChoice choice) => choice switch
    {
        ChemistryChoice.SingleBond => 1,
        ChemistryChoice.DoubleBond => 2,
        ChemistryChoice.TripleBond => 3,
        _ => null,
    };

    private static RingKind? RingOf(ChemistryChoice choice) => choice switch
    {
        ChemistryChoice.Benzene => RingKind.Benzene,
        ChemistryChoice.Cyclohexane => RingKind.Cyclohexane,
        ChemistryChoice.Cyclopentane => RingKind.Cyclopentane,
        _ => null,
    };

    private static string? ElementOf(ChemistryChoice choice) => choice switch
    {
        ChemistryChoice.Carbon => "C",
        ChemistryChoice.Oxygen => "O",
        ChemistryChoice.Nitrogen => "N",
        ChemistryChoice.Sulfur => "S",
        ChemistryChoice.Chlorine => "Cl",
        ChemistryChoice.Bromine => "Br",
        ChemistryChoice.Hydrogen => "H",
        _ => null,
    };

    private string? ChosenElement => ChemistryChoice == ChemistryChoice.PickedElement ? PickedElement : ElementOf(ChemistryChoice);

    private void Replace(MoleculeItem before, MoleculeItem after, string description) =>
        _history!.Execute(DocumentCommands.ReplaceItem(_history.Document, before.Id, after, description));

    private MoleculeItem NewMolecule() =>
        new(ItemId.New(), [], [], PenStyle with { Width = Math.Min(PenStyle.Width, 2) * Math.Sqrt(DiagramFactor) }, MoleculeItem.DefaultBondLength * DiagramFactor);

    private void PressChemistry(BoardDocument document, Point board)
    {
        var atom = AtomAt(document, board);
        if (OrderOf(ChemistryChoice) is not null)
        {
            if (atom is null && BondAt(document, board) is { } bond)
            {
                int order = OrderOf(ChemistryChoice)!.Value;
                int current = bond.Molecule.Bonds[bond.Bond].Order;
                Replace(bond.Molecule, bond.Molecule.SetBondOrder(bond.Bond, current == order ? (current % 3) + 1 : order), "Mudar a ligação");
                return;
            }

            _chemDrag = (atom?.Molecule.Id, atom?.Atom, atom is { } a ? new Point(a.Molecule.Atoms[a.Atom].X, a.Molecule.Atoms[a.Atom].Y) : board);
            _chemDragNow = board;
            return;
        }

        if (RingOf(ChemistryChoice) is RingKind ring)
        {
            if (atom is { } onAtom)
            {
                Replace(onAtom.Molecule, onAtom.Molecule.AddRingAtAtom(ring, onAtom.Atom), "Adicionar anel");
            }
            else if (BondAt(document, board) is { } onBond)
            {
                Replace(onBond.Molecule, onBond.Molecule.AddRingOnBond(ring, onBond.Bond, board.X, board.Y), "Adicionar anel");
            }
            else
            {
                _history!.Execute(DocumentCommands.AddItem(NewMolecule().AddRing(ring, board.X, board.Y)));
            }

            return;
        }

        if (ChosenElement is string element)
        {
            if (atom is { } labelled)
            {
                Replace(labelled.Molecule, labelled.Molecule.SetLabel(labelled.Atom, element), "Mudar o átomo");
            }
            else
            {
                _history!.Execute(DocumentCommands.AddItem(NewMolecule().AddLoneAtom(board.X, board.Y, element)));
            }

            return;
        }

        if (atom is { } charged)
        {
            Replace(charged.Molecule, charged.Molecule.AddCharge(charged.Atom, ChemistryChoice == ChemistryChoice.Plus ? 1 : -1), "Mudar a carga");
        }
    }

    private bool MoveChemistry(Point board)
    {
        if (Tool == BoardTool.Chemistry && Document is { } document)
        {
            // O átomo sob o mouse fica destacado (também durante o arraste: é onde a ligação vai chegar).
            (ItemId, int)? hover = AtomAt(document, board) is { } hit ? (hit.Molecule.Id, hit.Atom) : null;
            if (hover != _chemHover)
            {
                _chemHover = hover;
                InvalidateVisual();
            }
        }

        if (_chemDrag is null)
        {
            return false;
        }

        _chemDragNow = board;
        InvalidateVisual();
        return true;
    }

    /// <summary>Átomo onde o arraste terminou (qualquer distância e direção), se não for o de partida.</summary>
    private (MoleculeItem Molecule, int Atom)? DropTarget(BoardDocument document, (ItemId? Molecule, int? Atom, Point Start) drag)
    {
        if ((Math.Abs(_chemDragNow.X - drag.Start.X) + Math.Abs(_chemDragNow.Y - drag.Start.Y)) * _viewport.Scale <= 8)
        {
            return null;
        }

        return AtomAt(document, _chemDragNow) is { } target && !(target.Molecule.Id == drag.Molecule && target.Atom == drag.Atom) ? target : null;
    }

    /// <summary>Liga direto ao átomo onde o arraste terminou, juntando as moléculas se forem duas.</summary>
    private void BondToTarget(BoardDocument document, (ItemId? Molecule, int? Atom, Point Start) drag, (MoleculeItem Molecule, int Atom) target, int order)
    {
        MoleculeItem? source = drag.Molecule is ItemId id ? document.FindItem(id) as MoleculeItem : null;
        if (source is null || drag.Atom is not int from)
        {
            // Começou no vazio: um átomo novo ali, ligado ao átomo de chegada.
            _history!.Execute(DocumentCommands.ReplaceItem(document, target.Molecule.Id, target.Molecule.AddBondToAtom((drag.Start.X, drag.Start.Y), target.Atom, order), "Adicionar ligação"));
        }
        else if (source.Id == target.Molecule.Id)
        {
            _history!.Execute(DocumentCommands.ReplaceItem(document, source.Id, source.AddBondBetween(from, target.Atom, order), "Adicionar ligação"));
        }
        else
        {
            MoleculeItem merged = source.Merge(target.Molecule).AddBondBetween(from, target.Atom + source.Atoms.Length, order);
            _history!.Execute(DocumentCommands.ReplaceItems(document, [source.Id, target.Molecule.Id], merged, "Ligar"));
        }
    }

    private bool ReleaseChemistry(BoardDocument document)
    {
        if (_chemDrag is not { } drag)
        {
            return false;
        }

        _chemDrag = null;
        int order = OrderOf(ChemistryChoice) ?? 1;
        if (DropTarget(document, drag) is { } dropped)
        {
            BondToTarget(document, drag, dropped, order);
            InvalidateVisual();
            return true;
        }

        MoleculeItem molecule = drag.Molecule is ItemId id && document.FindItem(id) is MoleculeItem existing ? existing : NewMolecule();
        double direction = ChemDirection(molecule, drag);

        // A ponta caiu num átomo de outra molécula: as duas viram uma só.
        (double X, double Y) end = EndOf(molecule, drag, direction);
        MoleculeItem? other = Molecules(document).FirstOrDefault(m => m.Id != molecule.Id && m.AtomAt(end.X, end.Y, molecule.BondLength * 0.3) is not null);
        MoleculeItem target = other is null ? molecule : molecule.Merge(other);
        MoleculeItem result = target.AddBond(drag.Atom, (drag.Start.X, drag.Start.Y), direction, order);
        if (document.FindItem(molecule.Id) is null)
        {
            _history!.Execute(other is null
                ? DocumentCommands.AddItem(result)
                : DocumentCommands.ReplaceItem(document, other.Id, MergedInto(other, result), "Ligar"));
        }
        else
        {
            _history!.Execute(other is null
                ? DocumentCommands.ReplaceItem(document, molecule.Id, result, "Adicionar ligação")
                : DocumentCommands.ReplaceItems(document, [molecule.Id, other.Id], result, "Ligar"));
        }

        InvalidateVisual();
        return true;
    }

    /// <summary>A molécula nova que se ligou a uma existente fica com o id da existente.</summary>
    private static MoleculeItem MergedInto(MoleculeItem existing, MoleculeItem merged) =>
        new(existing.Id, merged.Atoms, merged.Bonds, existing.Style, existing.BondLength, existing.Version + 1);

    /// <summary>Direção da ligação: a do arraste (de 30 em 30 graus) ou, num clique, a do zigue-zague.</summary>
    private double ChemDirection(MoleculeItem molecule, (ItemId? Molecule, int? Atom, Point Start) drag)
    {
        double dx = _chemDragNow.X - drag.Start.X, dy = _chemDragNow.Y - drag.Start.Y;
        bool dragged = (Math.Abs(dx) + Math.Abs(dy)) * _viewport.Scale > 8;
        return dragged ? Math.Atan2(-dy, dx) * 180 / Math.PI : drag.Atom is int atom ? molecule.NextDirection(atom) : 30;
    }

    private static (double X, double Y) EndOf(MoleculeItem molecule, (ItemId? Molecule, int? Atom, Point Start) drag, double direction)
    {
        double angle = Math.Round(direction / 30) * 30 * Math.PI / 180;
        return (drag.Start.X + (molecule.BondLength * Math.Cos(angle)), drag.Start.Y - (molecule.BondLength * Math.Sin(angle)));
    }

    private bool RequestChemistryContext(BoardDocument document, Point board)
    {
        if (AtomAt(document, board) is { } atom)
        {
            ChemistryContextRequested?.Invoke(this, (atom.Molecule.Id, atom.Atom, null));
            return true;
        }

        if (BondAt(document, board) is { } bond)
        {
            ChemistryContextRequested?.Invoke(this, (bond.Molecule.Id, null, bond.Bond));
            return true;
        }

        return false;
    }

    private void DrawChemistryPreview(DrawingContext context, BoardDocument document)
    {
        if (Tool == BoardTool.Chemistry && _chemHover is { } hover && document.FindItem(hover.Molecule) is MoleculeItem hovered && hover.Atom < hovered.Atoms.Length)
        {
            MoleculeAtom atom = hovered.Atoms[hover.Atom];
            double r = Math.Max(10 / _viewport.Scale, hovered.BondLength * 0.3);
            context.DrawEllipse(TranslucentAccentBrush, new Pen(AccentBrush, 1.2 / _viewport.Scale), new Point(atom.X, atom.Y), r, r);
        }

        if (_chemDrag is not { } drag)
        {
            return;
        }

        var dashed = new Pen(AccentBrush, 1.6 / _viewport.Scale, new DashStyle([4, 3], 0));
        if (DropTarget(document, drag) is { } target)
        {
            // Vai ligar direto ao átomo destacado.
            MoleculeAtom end = target.Molecule.Atoms[target.Atom];
            context.DrawLine(dashed, drag.Start, new Point(end.X, end.Y));
            return;
        }

        MoleculeItem molecule = drag.Molecule is ItemId id && document.FindItem(id) is MoleculeItem existing ? existing : NewMolecule();
        (double x, double y) = EndOf(molecule, drag, ChemDirection(molecule, drag));
        context.DrawLine(dashed, drag.Start, new Point(x, y));
    }

    /// <summary>Desenha a molécula: ligações (duplas por dentro nos anéis), rótulos com índices e cargas.</summary>
    internal static void DrawMolecule(DrawingContext context, MoleculeItem molecule, IBrush brush)
    {
        var pen = new Pen(brush, molecule.Style.Width, lineCap: PenLineCap.Round);
        double length = molecule.BondLength;
        double size = length * 0.45;
        foreach (MoleculeBond bond in molecule.Bonds)
        {
            MoleculeAtom a = molecule.Atoms[bond.A], b = molecule.Atoms[bond.B];
            Point p = new(a.X, a.Y), q = new(b.X, b.Y);
            Vector d = q - p;
            double l = Math.Max(1e-9, Math.Sqrt((d.X * d.X) + (d.Y * d.Y)));
            Vector u = d / l, n = new(-u.Y, u.X);

            // Átomos com rótulo: a ligação para antes da letra.
            double cutA = a.Label.Length > 0 ? size * 0.75 : 0, cutB = b.Label.Length > 0 ? size * 0.75 : 0;
            Point from = p + (u * cutA), to = q - (u * cutB);
            double gap = length * 0.11;
            switch (bond.Order)
            {
                case 1:
                    context.DrawLine(pen, from, to);
                    break;
                case 2 when RingSide(molecule, bond) is double side:
                    // Dupla num anel: a segunda linha por dentro, mais curta.
                    context.DrawLine(pen, from, to);
                    Vector inner = n * side * gap * 1.4;
                    context.DrawLine(pen, from + inner + (u * l * 0.12), to + inner - (u * l * 0.12));
                    break;
                case 2:
                    context.DrawLine(pen, from + (n * gap * 0.6), to + (n * gap * 0.6));
                    context.DrawLine(pen, from - (n * gap * 0.6), to - (n * gap * 0.6));
                    break;
                default:
                    context.DrawLine(pen, from, to);
                    context.DrawLine(pen, from + (n * gap), to + (n * gap));
                    context.DrawLine(pen, from - (n * gap), to - (n * gap));
                    break;
            }
        }

        for (int i = 0; i < molecule.Atoms.Length; i++)
        {
            MoleculeAtom atom = molecule.Atoms[i];
            if (atom.Label.Length > 0 || atom.Charge != 0)
            {
                DrawChemLabel(context, atom.Label.Length > 0 ? atom.Label : "C", atom.Charge, new Point(atom.X, atom.Y), brush, size);
            }
            else if (!molecule.Neighbours(i).Any())
            {
                context.DrawEllipse(brush, null, new Point(atom.X, atom.Y), molecule.Style.Width, molecule.Style.Width);
            }
        }
    }

    /// <summary>
    /// Se a ligação está num anel, o lado (+1 ou −1 da normal) onde fica o anel: o centro do caminho que
    /// liga as duas pontas sem passar pela ligação.
    /// </summary>
    private static double? RingSide(MoleculeItem molecule, MoleculeBond bond)
    {
        var previous = new Dictionary<int, int> { [bond.A] = -1 };
        var queue = new Queue<int>([bond.A]);
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            foreach (int next in molecule.Neighbours(current))
            {
                if ((current == bond.A && next == bond.B) || previous.ContainsKey(next))
                {
                    continue;
                }

                previous[next] = current;
                if (next == bond.B)
                {
                    queue.Clear();
                    break;
                }

                queue.Enqueue(next);
            }
        }

        if (!previous.ContainsKey(bond.B))
        {
            return null;
        }

        double cx = 0, cy = 0;
        int count = 0;
        for (int at = bond.B; at != -1; at = previous[at])
        {
            cx += molecule.Atoms[at].X;
            cy += molecule.Atoms[at].Y;
            count++;
        }

        MoleculeAtom a = molecule.Atoms[bond.A], b = molecule.Atoms[bond.B];
        double nx = -(b.Y - a.Y), ny = b.X - a.X;
        return (((cx / count) - a.X) * nx) + (((cy / count) - a.Y) * ny) >= 0 ? 1 : -1;
    }

    /// <summary>Rótulo químico reto: algarismos depois de letras viram índice (CH3, NH2) e a carga vai em cima.</summary>
    private static void DrawChemLabel(DrawingContext context, string label, int charge, Point center, IBrush brush, double size)
    {
        var parts = new List<(FormattedText Text, double Shift)>();
        for (int i = 0; i < label.Length;)
        {
            bool digits = char.IsDigit(label[i]) && i > 0;
            int j = i;
            while (j < label.Length && (char.IsDigit(label[j]) && i > 0) == digits && label[j] != '_')
            {
                j++;
            }

            if (j == i)
            {
                j++;
            }

            string piece = label[i..j].Replace("_", "", StringComparison.Ordinal);
            if (piece.Length > 0)
            {
                parts.Add((AvaloniaGlyphMeasurer.Format(piece, digits ? size * 0.65 : size, GlyphStyle.Upright, brush), digits ? size * 0.3 : 0));
            }

            i = j;
        }

        // O primeiro símbolo fica centrado no átomo; o resto continua à direita.
        double first = parts.Count > 0 ? parts[0].Text.WidthIncludingTrailingWhitespace : 0;
        double x = center.X - (first / 2), baseline = center.Y + (size * 0.36);
        foreach ((FormattedText text, double shift) in parts)
        {
            context.DrawText(text, new Point(x, baseline + shift - text.Baseline));
            x += text.WidthIncludingTrailingWhitespace;
        }

        if (charge != 0)
        {
            string sign = charge > 0 ? "+" : "−";
            string value = Math.Abs(charge) == 1 ? sign : $"{Math.Abs(charge)}{sign}";
            FormattedText text = AvaloniaGlyphMeasurer.Format(value, size * 0.6, GlyphStyle.Upright, brush);
            context.DrawText(text, new Point(x, baseline - (size * 0.75) - text.Baseline));
        }
    }
}
