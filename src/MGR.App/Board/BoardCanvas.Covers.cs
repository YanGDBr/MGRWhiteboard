using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>
/// Cartões que escondem a resposta (<see cref="CoverItem"/>). Escondido, o cartão cobre tudo o que está
/// embaixo (escrita, fórmulas e itens); um clique com qualquer ferramenta de escrever o abre. Aberto, ele
/// vira só um contorno tracejado, e a escrita embaixo pode ser usada normalmente. A etiqueta logo acima
/// do canto ("Mostrar" / "Esconder") alterna com qualquer ferramenta e nunca cobre a resposta. Aberto ou fechado é só da tela: ao reabrir a
/// lousa, os cartões voltam fechados.
/// </summary>
public sealed partial class BoardCanvas
{
    private readonly HashSet<ItemId> _revealedCovers = [];

    /// <summary>Altura da etiqueta do cartão, em pixels da tela.</summary>
    private const double CoverTabHeight = 22;

    /// <summary>O cartão está aberto (mostrando o que esconde).</summary>
    internal bool IsRevealed(ItemId cover) => _revealedCovers.Contains(cover);

    /// <summary>Abre ou fecha um cartão.</summary>
    internal void ToggleCover(ItemId cover)
    {
        if (!_revealedCovers.Remove(cover))
        {
            _revealedCovers.Add(cover);
        }

        InvalidateVisual();
    }

    /// <summary>Abre ou fecha todos os cartões da lousa.</summary>
    internal void SetAllCovers(bool revealed)
    {
        _revealedCovers.Clear();
        if (revealed && Document is { } document)
        {
            _revealedCovers.UnionWith(document.Items.OfType<CoverItem>().Select(c => c.Id));
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Clique sobre um cartão: na etiqueta, alterna com qualquer ferramenta; no corpo de um cartão fechado,
    /// abre com as ferramentas de escrever (o laço seleciona, a borracha e a mão seguem o normal).
    /// </summary>
    private bool PressCover(BoardDocument document, Point board)
    {
        foreach (CoverItem cover in document.Items.OfType<CoverItem>().Reverse())
        {
            if (CoverTab(cover).Contains(board.X, board.Y))
            {
                ToggleCover(cover.Id);
                return true;
            }

            bool drawingTool = Tool is not (BoardTool.Lasso or BoardTool.Select or BoardTool.Eraser or BoardTool.Hand);
            if (drawingTool && !IsRevealed(cover.Id) && cover.Placement.Contains(board.X, board.Y))
            {
                ToggleCover(cover.Id);
                return true;
            }
        }

        return false;
    }

    /// <summary>Cartão sob o clique do laço: o corpo de um fechado, a etiqueta ou a borda de um aberto.</summary>
    private CoverItem? PickCover(BoardDocument document, Point board, double tolerance)
    {
        foreach (CoverItem cover in document.Items.OfType<CoverItem>().Reverse())
        {
            Bounds p = cover.Placement;
            bool onBorder = p.Inflate(tolerance).Contains(board.X, board.Y) && !p.Inflate(-tolerance).Contains(board.X, board.Y);
            if (CoverTab(cover).Contains(board.X, board.Y) || onBorder || (!IsRevealed(cover.Id) && p.Contains(board.X, board.Y)))
            {
                return cover;
            }
        }

        return null;
    }

    /// <summary>Etiqueta logo acima do canto de cima à esquerda, de tamanho fixo na tela.</summary>
    private Bounds CoverTab(CoverItem cover)
    {
        double scale = _viewport.Scale;
        double width = (TabLabel(cover).Width + 20) / scale;
        double left = cover.Placement.Left, top = cover.Placement.Top - ((CoverTabHeight + 4) / scale);
        return new Bounds(left, top, left + width, top + (CoverTabHeight / scale));
    }

    private FormattedText TabLabel(CoverItem cover) =>
        TextLayout.Format(IsRevealed(cover.Id) ? Text("Cover.Hide") : Text("Cover.Show"), 12, CoverTextBrush);

    private IBrush CoverFill => Brush(IsDark ? Color.FromRgb(0x2B, 0x31, 0x3C) : Color.FromRgb(0xE9, 0xED, 0xF3));

    private IBrush CoverBorder => Brush(IsDark ? Color.FromRgb(0x4A, 0x52, 0x62) : Color.FromRgb(0xB8, 0xC2, 0xD0));

    private IBrush CoverTextBrush => Brush(IsDark ? Color.FromRgb(0xC9, 0xD1, 0xDD) : Color.FromRgb(0x4A, 0x55, 0x68));

    /// <summary>Desenha os cartões por cima de tudo (escrita e fórmulas também).</summary>
    private void DrawCovers(DrawingContext context, BoardDocument document)
    {
        double scale = _viewport.Scale;
        foreach (CoverItem cover in document.Items.OfType<CoverItem>())
        {
            bool selected = _selectedItems.Contains(cover.Id);
            using (context.PushTransform(selected ? PreviewMatrix : Matrix.Identity))
            {
                Bounds p = cover.Placement;
                var rect = new Rect(p.Left, p.Top, p.Width, p.Height);
                double radius = 10 / scale;
                IBrush border = selected ? AccentBrush : CoverBorder;
                if (IsRevealed(cover.Id))
                {
                    var dashed = new Pen(border, 1.5 / scale, new DashStyle([4, 3], 0));
                    context.DrawRectangle(null, dashed, rect, radius, radius);
                }
                else
                {
                    context.DrawRectangle(CoverFill, new Pen(border, 1.5 / scale), rect, radius, radius);
                    DrawCoverCaption(context, cover);
                }

                Bounds tab = CoverTab(cover);
                using (context.PushTransform(Matrix.CreateTranslation(tab.Left, tab.Top)))
                using (context.PushTransform(Matrix.CreateScale(1 / scale, 1 / scale)))
                {
                    var pill = new Rect(0, 0, tab.Width * scale, CoverTabHeight);
                    context.DrawRectangle(CoverFill, new Pen(border, 1), pill, CoverTabHeight / 2, CoverTabHeight / 2);
                    FormattedText label = TabLabel(cover);
                    context.DrawText(label, new Point(10, (CoverTabHeight - label.Height) / 2));
                }
            }
        }
    }

    /// <summary>Texto no meio do cartão fechado, se couber na tela.</summary>
    private void DrawCoverCaption(DrawingContext context, CoverItem cover)
    {
        double scale = _viewport.Scale;
        Bounds p = cover.Placement;
        double height = p.Height * scale, width = p.Width * scale;
        double centerX = p.CenterX * scale, centerY = p.CenterY * scale;
        using (context.PushTransform(Matrix.CreateScale(1 / scale, 1 / scale)))
        {
            if (height >= 56 && width >= 160)
            {
                FormattedText title = TextLayout.Format(Text("Cover.Title"), 15, CoverTextBrush);
                FormattedText hint = TextLayout.Format(Text("Cover.Hint"), 12, CoverTextBrush);
                context.DrawText(title, new Point(centerX - (title.Width / 2), centerY - title.Height));
                context.DrawText(hint, new Point(centerX - (hint.Width / 2), centerY + 2));
            }
            else if (height >= 22)
            {
                // Cartão baixo: uma linha só, se couber.
                FormattedText line = TextLayout.Format(Text("Cover.Title"), 12, CoverTextBrush);
                if (line.Width + 16 <= width)
                {
                    context.DrawText(line, new Point(centerX - (line.Width / 2), centerY - (line.Height / 2)));
                }
            }
        }
    }

    private static string Text(string key) => Avalonia.Application.Current?.FindResource(key) as string ?? key;
}
