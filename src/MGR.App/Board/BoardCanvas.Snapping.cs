using Avalonia;
using Avalonia.Media;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>
/// Encaixe ao mover e ao desenhar formas: guias aparecem quando bordas ou centros da seleção se alinham
/// com outro objeto visível, e, nos fundos quadriculado e milimetrado, formas, sólidos e o que é movido
/// encaixam na grade. Segurar Alt desliga o encaixe.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Distância de encaixe das guias, em pixels da tela.</summary>
    private const double GuideThreshold = 6;

    // Guias mostradas durante o arraste, em coordenadas da lousa.
    private readonly List<(Point From, Point To)> _guides = [];

    /// <summary>Passo da grade do fundo, se o fundo for quadriculado ou milimetrado.</summary>
    private double? GridStep => _backgroundPattern switch
    {
        BoardBackground.Grid => GridSpacing,
        BoardBackground.Graph => GraphMinor,
        _ => null,
    };

    /// <summary>Guias mostradas agora (para os testes).</summary>
    internal IReadOnlyList<(Point From, Point To)> Guides => _guides;

    /// <summary>Ponto encaixado na grade (sem grade ou com Alt, o próprio ponto).</summary>
    private Point SnapToGrid(Point point, bool disabled) =>
        disabled || !SnapToGuides || GridStep is not double step
            ? point
            : new Point(Math.Round(point.X / step) * step, Math.Round(point.Y / step) * step);

    /// <summary>
    /// Deslocamento do arraste com encaixe: em cada eixo, primeiro a guia mais próxima (bordas e centros
    /// alinhados com outro objeto visível); sem guia, a grade (a borda de cima à esquerda vai para a grade).
    /// </summary>
    private Vector SnapDrag(BoardDocument document, Vector offset, bool disabled)
    {
        _guides.Clear();
        Bounds start = SelectionBounds();
        if (disabled || !SnapToGuides || start.IsEmpty)
        {
            return offset;
        }

        Bounds moving = new(start.Left + offset.X, start.Top + offset.Y, start.Right + offset.X, start.Bottom + offset.Y);
        List<Bounds> others = OtherVisibleBounds(document);
        double threshold = GuideThreshold / _viewport.Scale;

        (double dx, Bounds? alignedX, double lineX) = Nearest(
            [moving.Left, moving.CenterX, moving.Right], others, b => [b.Left, b.CenterX, b.Right], threshold);
        (double dy, Bounds? alignedY, double lineY) = Nearest(
            [moving.Top, moving.CenterY, moving.Bottom], others, b => [b.Top, b.CenterY, b.Bottom], threshold);

        if (alignedX is null && GridStep is double stepX)
        {
            dx = (Math.Round(moving.Left / stepX) * stepX) - moving.Left;
        }

        if (alignedY is null && GridStep is double stepY)
        {
            dy = (Math.Round(moving.Top / stepY) * stepY) - moving.Top;
        }

        var snapped = new Bounds(moving.Left + dx, moving.Top + dy, moving.Right + dx, moving.Bottom + dy);
        if (alignedX is Bounds bx)
        {
            _guides.Add((new Point(lineX, Math.Min(bx.Top, snapped.Top)), new Point(lineX, Math.Max(bx.Bottom, snapped.Bottom))));
        }

        if (alignedY is Bounds by)
        {
            _guides.Add((new Point(Math.Min(by.Left, snapped.Left), lineY), new Point(Math.Max(by.Right, snapped.Right), lineY)));
        }

        return offset + new Vector(dx, dy);
    }

    /// <summary>A menor correção que alinha uma das linhas da seleção com uma linha de outro objeto.</summary>
    private static (double Delta, Bounds? Other, double Line) Nearest(
        double[] mine, List<Bounds> others, Func<Bounds, double[]> linesOf, double threshold)
    {
        double best = threshold;
        double delta = 0, line = 0;
        Bounds? match = null;
        foreach (Bounds other in others)
        {
            foreach (double target in linesOf(other))
            {
                foreach (double value in mine)
                {
                    double distance = Math.Abs(target - value);
                    if (distance <= best)
                    {
                        best = distance;
                        delta = target - value;
                        line = target;
                        match = other;
                    }
                }
            }
        }

        return (delta, match, line);
    }

    /// <summary>Áreas dos objetos visíveis que não estão sendo movidos: itens, expressões e traços soltos.</summary>
    private List<Bounds> OtherVisibleBounds(BoardDocument document)
    {
        Bounds visible = VisibleArea;
        var result = new List<Bounds>();
        result.AddRange(document.ItemsIntersecting(visible).Where(i => !_selectedItems.Contains(i.Id)).Select(i => i.Bounds));
        foreach (ConvertedExpression expression in document.Expressions)
        {
            Bounds drawn = DrawnBounds(expression);
            if (!expression.Strokes.Overlaps(_selection) && drawn.Intersects(visible))
            {
                result.Add(drawn);
            }
        }

        result.AddRange(document.StrokesIntersecting(visible)
            .Where(s => !_selection.Contains(s.Id) && document.ExpressionFor(s.Id) is null)
            .Take(400)
            .Select(s => s.Bounds));
        return result;
    }

    private void DrawGuides(DrawingContext context)
    {
        if (!_dragging || _guides.Count == 0)
        {
            return;
        }

        var pen = new Pen(AccentBrush, 1 / _viewport.Scale);
        foreach ((Point from, Point to) in _guides)
        {
            context.DrawLine(pen, from, to);
        }
    }
}
