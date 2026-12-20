using Avalonia;
using Avalonia.Media;

using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>
/// Grupos e itens travados na lousa: selecionar um membro de um grupo seleciona o grupo todo; itens
/// travados ficam fora do clique, do laço, de "selecionar tudo" e da borracha, e mostram um cadeado
/// quando o laço está ativo. O clique direito num item travado oferece destravar.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Clique direito sobre um item travado (para destravar).</summary>
    public event EventHandler<ItemId>? LockedItemContextRequested;

    /// <summary>Põe na seleção todos os membros dos grupos que já têm algum membro selecionado.</summary>
    private void ExpandGroups(BoardDocument document)
    {
        foreach (BoardGroup group in document.Groups)
        {
            if (group.Strokes.Overlaps(_selection) || group.Items.Overlaps(_selectedItems))
            {
                _selection.UnionWith(group.Strokes.Where(id => document.FindStroke(id) is not null));
                _selectedItems.UnionWith(group.Items.Where(id => document.FindItem(id) is not null && !document.IsLocked(id)));
            }
        }

        // Expressões convertidas entram inteiras.
        foreach (StrokeId id in _selection.ToList())
        {
            if (document.ExpressionFor(id) is { } expression)
            {
                _selection.UnionWith(expression.Strokes);
            }
        }
    }

    /// <summary>Item travado sob o ponto (o de cima), para o clique direito.</summary>
    private ItemId? LockedItemAt(BoardDocument document, Point board)
    {
        double tolerance = PickTolerance / _viewport.Scale;
        for (int i = document.Items.Count - 1; i >= 0; i--)
        {
            BoardItem item = document.Items[i];
            if (document.IsLocked(item.Id) && item.Bounds.Inflate(tolerance).Contains(board.X, board.Y))
            {
                return item.Id;
            }
        }

        return null;
    }

    /// <summary>Cadeado pequeno no canto de cima à direita dos itens travados (só com o laço ou Selecionar).</summary>
    private void DrawLockBadges(DrawingContext context, BoardDocument document)
    {
        if (!Tool.IsSelecting() || document.LockedItems.Count == 0)
        {
            return;
        }

        double scale = _viewport.Scale;
        var pen = new Pen(MutedBrush, 1.4 / scale);
        foreach (ItemId id in document.LockedItems)
        {
            if (document.FindItem(id) is not { } item)
            {
                continue;
            }

            Bounds b = item.Bounds;
            double size = 12 / scale;
            double left = b.Right - size - (4 / scale), top = b.Top + (4 / scale);
            context.DrawRectangle(Brush(IsDark ? Color.FromRgb(0x1E, 0x22, 0x2A) : Colors.White), pen,
                new Rect(left, top + (size * 0.45), size, size * 0.55), 1.5 / scale, 1.5 / scale);
            var shackle = new StreamGeometry();
            using (StreamGeometryContext g = shackle.Open())
            {
                g.BeginFigure(new Point(left + (size * 0.25), top + (size * 0.45)), false);
                g.LineTo(new Point(left + (size * 0.25), top + (size * 0.25)));
                g.ArcTo(new Point(left + (size * 0.75), top + (size * 0.25)), new Size(size * 0.25, size * 0.25), 0, false, SweepDirection.Clockwise);
                g.LineTo(new Point(left + (size * 0.75), top + (size * 0.45)));
                g.EndFigure(false);
            }

            context.DrawGeometry(null, pen, shackle);
        }
    }
}
