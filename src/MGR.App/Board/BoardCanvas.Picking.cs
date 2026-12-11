using Avalonia;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>
/// Clicar para selecionar (laço): o clique pega o que está por cima no ponto (expressão convertida,
/// traço ou item, na ordem inversa do desenho), sem precisar cercar com o laço.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Folga do clique, em pixels da tela.</summary>
    private const double PickTolerance = 6;

    /// <summary>O que está sob o ponto: os traços (de um traço solto ou de uma expressão inteira) ou um item.</summary>
    private (IReadOnlyCollection<StrokeId> Strokes, ItemId? Item)? PickAt(BoardDocument document, Point board)
    {
        double tolerance = PickTolerance / _viewport.Scale;

        // Os cartões ficam por cima de tudo; depois, expressões e traços, desenhados por cima dos itens.
        if (PickCover(document, board, tolerance) is { } cover && !document.IsLocked(cover.Id))
        {
            return ([], cover.Id);
        }

        foreach (ConvertedExpression expression in document.Expressions.Reverse())
        {
            if (DrawnBounds(expression).Inflate(tolerance).Contains(board.X, board.Y))
            {
                return (expression.Strokes, null);
            }
        }

        var probe = new Bounds(board.X - tolerance, board.Y - tolerance, board.X + tolerance, board.Y + tolerance);
        Stroke? nearest = null;
        double nearestDistance = double.MaxValue;
        foreach (Stroke stroke in document.StrokesIntersecting(probe.Inflate(20)))
        {
            if (document.ExpressionFor(stroke.Id) is not null)
            {
                continue;
            }

            double distance = DistanceToStroke(stroke, board) - (stroke.Style.Width / 2);
            if (distance <= tolerance && distance < nearestDistance)
            {
                nearest = stroke;
                nearestDistance = distance;
            }
        }

        if (nearest is not null)
        {
            return ([nearest.Id], null);
        }

        for (int i = document.Items.Count - 1; i >= 0; i--)
        {
            if (document.Items[i] is not CoverItem && !document.IsLocked(document.Items[i].Id) && Hits(document.Items[i], board, tolerance))
            {
                return ([], document.Items[i].Id);
            }
        }

        return null;
    }

    /// <summary>
    /// O ponto cai no item: retas e setas perto do traço; elipses e polígonos dentro da figura (ou na borda),
    /// para o canto vazio de uma elipse não pegar a elipse; os outros itens, na área deles.
    /// </summary>
    private static bool Hits(BoardItem item, Point p, double tolerance)
    {
        if (item is MoleculeItem molecule)
        {
            return molecule.AtomAt(p.X, p.Y, tolerance * 2) is not null || molecule.BondAt(p.X, p.Y, tolerance + molecule.Style.Width) is not null;
        }

        if (item is CircuitItem circuit)
        {
            for (int c = 0; c < circuit.Components.Length; c++)
            {
                if (circuit.BoxOf(c).Inflate(tolerance).Contains(p.X, p.Y))
                {
                    return true;
                }
            }

            foreach (CircuitWire wire in circuit.Wires)
            {
                IReadOnlyList<(double X, double Y)> path = circuit.PathOf(wire);
                for (int i = 1; i < path.Count; i++)
                {
                    if (SegmentDistance(path[i - 1], path[i], p) <= tolerance + circuit.Style.Width)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        if (item is VectorItem vector)
        {
            return SegmentDistance(vector.Start, vector.End, p) <= (tolerance * 1.5) + (vector.Style.Width / 2);
        }

        if (item is not ShapeItem shape)
        {
            return item.Bounds.Inflate(tolerance).Contains(p.X, p.Y);
        }

        var points = shape.Points;
        double reach = tolerance + (shape.Style.Width / 2);
        switch (shape.Kind)
        {
            case ShapeKind.Line or ShapeKind.Arrow:
                return SegmentDistance(points[0], points[1], p) <= reach;
            case ShapeKind.Curve:
                for (int i = 1; i < points.Length; i++)
                {
                    if (SegmentDistance(points[i - 1], points[i], p) <= reach)
                    {
                        return true;
                    }
                }

                return false;
            case ShapeKind.Ellipse:
                // Coordenadas do ponto nos eixos da elipse: dentro quando u² + v² ≤ 1.
                double ax = points[1].X - points[0].X, ay = points[1].Y - points[0].Y;
                double bx = points[2].X - points[0].X, by = points[2].Y - points[0].Y;
                double det = (ax * by) - (bx * ay);
                if (Math.Abs(det) < 1e-9)
                {
                    return shape.Bounds.Inflate(reach).Contains(p.X, p.Y);
                }

                double dx = p.X - points[0].X, dy = p.Y - points[0].Y;
                double u = ((dx * by) - (bx * dy)) / det, v = ((ax * dy) - (dx * ay)) / det;
                double smallest = Math.Min(Math.Sqrt((ax * ax) + (ay * ay)), Math.Sqrt((bx * bx) + (by * by)));
                return Math.Sqrt((u * u) + (v * v)) <= 1 + (reach / Math.Max(1e-9, smallest));
            default:
                bool inside = false;
                for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                {
                    if (SegmentDistance(points[i], points[j], p) <= reach)
                    {
                        return true;
                    }

                    if ((points[i].Y > p.Y) != (points[j].Y > p.Y) &&
                        p.X < ((points[j].X - points[i].X) * (p.Y - points[i].Y) / (points[j].Y - points[i].Y)) + points[i].X)
                    {
                        inside = !inside;
                    }
                }

                return inside;
        }
    }

    private static double SegmentDistance((double X, double Y) a, (double X, double Y) b, Point p)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double length = (dx * dx) + (dy * dy);
        double t = length <= 1e-12 ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length, 0, 1);
        return Math.Sqrt(Square(a.X + (t * dx) - p.X) + Square(a.Y + (t * dy) - p.Y));
    }

    /// <summary>O clique cai num objeto que não está selecionado (dentro da área da seleção, ele passa a ser o escolhido).</summary>
    private bool PicksOutsideSelection(Point board) =>
        Document is { } document && PickAt(document, board) is { } picked &&
        (picked.Item is ItemId item ? !_selectedItems.Contains(item) : !picked.Strokes.All(_selection.Contains));

    /// <summary>
    /// Clique do laço sobre algo: sem Shift, seleciona só aquilo; com Shift, põe ou tira da seleção.
    /// Devolve falso se não havia nada no ponto.
    /// </summary>
    private bool SelectAt(BoardDocument document, Point board, bool additive)
    {
        if (PickAt(document, board) is not { } picked)
        {
            return false;
        }

        if (!additive)
        {
            _selection.Clear();
            _selectedItems.Clear();
        }

        // Um membro de grupo traz o grupo inteiro (para pôr, tirar ou selecionar).
        BoardGroup? group = picked.Item is ItemId member ? document.GroupOf(member) : picked.Strokes.Select(document.GroupOf).FirstOrDefault(g => g is not null);
        IEnumerable<StrokeId> strokes = group is null ? picked.Strokes : picked.Strokes.Concat(group.Strokes.Where(id => document.FindStroke(id) is not null));
        IEnumerable<ItemId> items = group is null
            ? picked.Item is ItemId single ? [single] : []
            : group.Items.Where(id => document.FindItem(id) is not null && !document.IsLocked(id));
        List<StrokeId> strokeList = [.. strokes];
        List<ItemId> itemList = [.. items];

        bool alreadySelected = strokeList.All(_selection.Contains) && itemList.All(_selectedItems.Contains);
        if (additive && alreadySelected)
        {
            _selection.ExceptWith(strokeList);
            _selectedItems.ExceptWith(itemList);
        }
        else
        {
            _selection.UnionWith(strokeList);
            _selectedItems.UnionWith(itemList);
            ExpandGroups(document);
        }

        SelectionChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private static double DistanceToStroke(Stroke stroke, Point point)
    {
        if (stroke.Points.Length == 1)
        {
            return Math.Sqrt(Square(stroke.Points[0].X - point.X) + Square(stroke.Points[0].Y - point.Y));
        }

        double best = double.MaxValue;
        for (int i = 1; i < stroke.Points.Length; i++)
        {
            InkPoint a = stroke.Points[i - 1];
            InkPoint b = stroke.Points[i];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = (dx * dx) + (dy * dy);
            double t = length <= 1e-12 ? 0 : Math.Clamp((((point.X - a.X) * dx) + ((point.Y - a.Y) * dy)) / length, 0, 1);
            best = Math.Min(best, Math.Sqrt(Square(a.X + (t * dx) - point.X) + Square(a.Y + (t * dy) - point.Y)));
        }

        return best;
    }

    private static double Square(double value) => value * value;
}
