using Avalonia;
using Avalonia.Media;

using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>
/// Ligações e lugares marcados: um botão redondo com uma seta no canto do que está ligado; um clique nele,
/// com qualquer ferramenta, segue a ligação (vai ao lugar ou abre a outra lousa).
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Raio do botão da ligação, em pixels da tela.</summary>
    private const double LinkBadgeRadius = 10;

    /// <summary>Clique no botão de uma ligação.</summary>
    public event EventHandler<BoardLink>? LinkFollowed;

    /// <summary>Clique direito no botão de uma ligação (para tirá-la).</summary>
    public event EventHandler<BoardLink>? LinkContextRequested;

    /// <summary>Leva a vista ao lugar marcado (a área inteira na tela).</summary>
    internal void GoToPlace(BoardPlace place)
    {
        MGR.Core.Geometry.Bounds area = place.Area;
        _viewport.Fit(new Rect(area.Left, area.Top, Math.Max(1, area.Width), Math.Max(1, area.Height)), Bounds.Size, FitMargin);
        AfterZoom();
    }

    /// <summary>Centro do botão da ligação: acima à direita do que está ligado (nada, se os membros sumiram).</summary>
    private Point? LinkBadge(BoardDocument document, BoardLink link)
    {
        MGR.Core.Geometry.Bounds area = MGR.Core.Geometry.Bounds.Empty;
        foreach (StrokeId id in link.Strokes)
        {
            if (document.FindStroke(id) is { } stroke)
            {
                area = area.Union(document.ExpressionFor(id) is { } expression ? DrawnBounds(expression) : stroke.Bounds);
            }
        }

        foreach (ItemId id in link.Items)
        {
            if (document.FindItem(id) is { } item)
            {
                area = area.Union(item.Bounds);
            }
        }

        return area.IsEmpty ? null : new Point(area.Right + (8 / _viewport.Scale), area.Top - (8 / _viewport.Scale));
    }

    private BoardLink? LinkAt(BoardDocument document, Point board)
    {
        double radius = (LinkBadgeRadius + 3) / _viewport.Scale;
        foreach (BoardLink link in document.Links)
        {
            if (LinkBadge(document, link) is Point center &&
                Math.Abs(center.X - board.X) <= radius && Math.Abs(center.Y - board.Y) <= radius)
            {
                return link;
            }
        }

        return null;
    }

    private bool PressLink(BoardDocument document, Point board)
    {
        if (LinkAt(document, board) is not { } link)
        {
            return false;
        }

        LinkFollowed?.Invoke(this, link);
        return true;
    }

    private void DrawLinkBadges(DrawingContext context, BoardDocument document)
    {
        double scale = _viewport.Scale;
        foreach (BoardLink link in document.Links)
        {
            if (LinkBadge(document, link) is not Point center)
            {
                continue;
            }

            double r = LinkBadgeRadius / scale;
            context.DrawEllipse(AccentBrush, null, center, r, r);
            var pen = new Pen(Brushes.White, 1.6 / scale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            double a = r * 0.42;
            context.DrawLine(pen, new Point(center.X - a, center.Y + a), new Point(center.X + a, center.Y - a));
            context.DrawLine(pen, new Point(center.X + a, center.Y - a), new Point(center.X - (a * 0.1), center.Y - a));
            context.DrawLine(pen, new Point(center.X + a, center.Y - a), new Point(center.X + a, center.Y + (a * 0.1)));
        }
    }
}
