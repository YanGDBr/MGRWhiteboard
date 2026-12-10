using Avalonia;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Modelos de página prontos.</summary>
public enum PageTemplate
{
    /// <summary>Folha de exercício: dados, pedido, resolução e resposta.</summary>
    Exercise,

    /// <summary>Anotações no método Cornell: perguntas e palavras-chave, anotações e resumo.</summary>
    Cornell,

    /// <summary>Resumo de fórmulas: tabela com a fórmula e o significado.</summary>
    FormulaSheet,
}

/// <summary>
/// Monta os itens de um modelo de página (molduras, linhas e rótulos) a partir de um canto. Os rótulos
/// vêm dos recursos de texto; as molduras são cinza, para aparecer nos dois temas sem competir com a escrita.
/// </summary>
internal static class PageTemplates
{
    /// <summary>Largura de todos os modelos, em unidades da lousa.</summary>
    public const double Width = 720;

    private const uint FrameColor = 0xFF9AA5B1;
    private const uint LabelColor = 0xFF6B7684;

    /// <summary>Itens do modelo com o canto de cima à esquerda em <paramref name="origin"/>.</summary>
    public static List<BoardItem> Build(PageTemplate template, Point origin, Func<string, string> text)
    {
        var items = new List<BoardItem>();
        void Box(double left, double top, double right, double bottom, string? label, double width = 1.5)
        {
            items.Add(new ShapeItem(ItemId.New(), ShapeKind.Rectangle,
                [(origin.X + left, origin.Y + top), (origin.X + right, origin.Y + top), (origin.X + right, origin.Y + bottom), (origin.X + left, origin.Y + bottom)],
                new StrokeStyle(FrameColor, width)));
            if (label is not null)
            {
                Label(left + 10, top + 8, label, 14, LabelColor);
            }
        }

        void Line(double x1, double y1, double x2, double y2, double width = 1.5) =>
            items.Add(new ShapeItem(ItemId.New(), ShapeKind.Line, [(origin.X + x1, origin.Y + y1), (origin.X + x2, origin.Y + y2)], new StrokeStyle(FrameColor, width)));

        void Label(double left, double top, string value, double size, uint color)
        {
            FormattedText measured = TextLayout.Format(value, size, Brushes.Black);
            items.Add(new TextItem(ItemId.New(), value,
                new Bounds(origin.X + left, origin.Y + top, origin.X + left + measured.WidthIncludingTrailingWhitespace, origin.Y + top + measured.Height),
                size, color));
        }

        switch (template)
        {
            case PageTemplate.Exercise:
                Label(0, 0, text("Template.Exercise.Title"), 22, StrokeStyle.Default.ColorArgb);
                Box(0, 44, 350, 194, text("Template.Exercise.Data"));
                Box(370, 44, Width, 194, text("Template.Exercise.Asked"));
                Box(0, 214, Width, 594, text("Template.Exercise.Solution"));
                Box(0, 614, Width, 694, text("Template.Exercise.Answer"), 2.5);
                break;
            case PageTemplate.Cornell:
                Label(0, 0, text("Template.Cornell.Topic"), 20, StrokeStyle.Default.ColorArgb);
                Line(70, 28, Width, 28);
                Box(0, 44, 220, 524, text("Template.Cornell.Cues"));
                Box(230, 44, Width, 524, text("Template.Cornell.Notes"));
                Box(0, 534, Width, 694, text("Template.Cornell.Summary"));
                break;
            case PageTemplate.FormulaSheet:
                Label(0, 0, text("Template.Formulas.Title"), 22, StrokeStyle.Default.ColorArgb);
                Box(0, 44, Width, 504, null);
                Line(300, 44, 300, 504);
                Line(0, 84, Width, 84, 2.5);
                for (double y = 154; y < 504; y += 70)
                {
                    Line(0, y, Width, y);
                }

                Label(10, 54, text("Template.Formulas.Formula"), 14, LabelColor);
                Label(310, 54, text("Template.Formulas.Meaning"), 14, LabelColor);
                break;
        }

        return items;
    }
}
