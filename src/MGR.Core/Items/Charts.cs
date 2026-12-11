using System.Globalization;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Gráfico de estatística feito a partir de uma tabela.</summary>
public enum ChartKind
{
    Bars,
    Histogram,
    Lines,
    Pie,
}

/// <summary>
/// Gráficos de estatística a partir de uma tabela da lousa: a primeira coluna dá as categorias e a segunda, os
/// valores (o que está escrito em cada célula, digitado ou convertido da escrita, calculado como número). Uma
/// primeira linha sem número na segunda coluna é o cabeçalho.
/// </summary>
public static class Charts
{
    /// <summary>Cores das fatias do gráfico de setores.</summary>
    private static readonly uint[] Palette = [0xFF2F6FDE, 0xFFE07A1F, 0xFF2E9E5B, 0xFFC8324B, 0xFF8A4FD1, 0xFF1FA7B8, 0xFFB38B12, 0xFF6B7684];

    /// <summary>Categorias e valores da tabela, ou vazio se não houver pelo menos dois valores.</summary>
    public static IReadOnlyList<(string Label, double Value)> Data(BoardDocument document, TableItem table)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(table);
        if (table.Columns < 2)
        {
            return [];
        }

        var data = new List<(string Label, double Value)>();
        for (int row = 0; row < table.Rows; row++)
        {
            string? label = Cell(document, table, row, 0).Text;
            (string? text, MathNode? node) = Cell(document, table, row, 1);
            double? value = node is null ? null : MathEvaluator.Evaluate(node, new Dictionary<string, double>());
            if (value is { } number)
            {
                data.Add((label ?? (row + 1).ToString(CultureInfo.InvariantCulture), number));
            }
            else if (row > 0 || text is null)
            {
                // Linha sem número que não é o cabeçalho: fica de fora.
                continue;
            }
        }

        return data.Count >= 2 ? data : [];
    }

    /// <summary>O que está escrito numa célula: texto (o de uma fórmula é o próprio texto digitado) e a fórmula, se houver.</summary>
    private static (string? Text, MathNode? Node) Cell(BoardDocument document, TableItem table, int row, int column)
    {
        Geometry.Bounds p = table.Placement;
        var cell = new Geometry.Bounds(p.Left + (column * table.CellWidth), p.Top + (row * table.CellHeight),
            p.Left + ((column + 1) * table.CellWidth), p.Top + ((row + 1) * table.CellHeight));
        bool Inside(Geometry.Bounds b) => cell.Contains(b.CenterX, b.CenterY);

        // Texto ou fórmula digitados: o número também vale escrito como texto ("12" ou "3,5").
        if (document.Items.OfType<TextItem>().FirstOrDefault(t => Inside(t.Bounds)) is { } text)
        {
            return MathTextParser.TryParse(text.Text, out MathNode? node, out string? _) ? (text.Text.Trim(), node) : (text.Text.Trim(), null);
        }

        ConvertedExpression? expression = document.Expressions.FirstOrDefault(e => Inside(e.InkBounds));
        return expression is null ? (null, null) : (MathText.Format(expression.Root), expression.Root);
    }

    /// <summary>Monta o gráfico com o canto de cima à esquerda em <paramref name="origin"/>.</summary>
    public static DiagramSketch Build(ChartKind kind, IReadOnlyList<(string Label, double Value)> data, (double X, double Y) origin, StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Count == 0)
        {
            throw new ArgumentException("O gráfico precisa de dados.", nameof(data));
        }

        var sketch = new Diagrams.Sketch(origin, style);
        if (kind == ChartKind.Pie)
        {
            Pie(sketch, data);
        }
        else
        {
            Columns(sketch, data, kind);
        }

        return sketch.Build();
    }

    /// <summary>Barras, histograma (barras encostadas) ou linhas, com eixos e marcas de valor redondas.</summary>
    private static void Columns(Diagrams.Sketch s, IReadOnlyList<(string Label, double Value)> data, ChartKind kind)
    {
        double width = Math.Max(240, 60 * data.Count), height = 220, left = 50, top = 20, bottom = top + height;
        double max = Math.Max(data.Max(d => d.Value), 0), min = Math.Min(data.Min(d => d.Value), 0);
        double step = NiceStep((max - min) / 4);
        double high = Math.Ceiling(max / step) * step, low = Math.Floor(min / step) * step;
        double Y(double value) => bottom - ((value - low) / Math.Max(high - low, 1e-9) * height);

        s.Arrow(left, bottom + 10, left, top - 15);
        s.Arrow(left - 5, Y(0), left + width + 25, Y(0));
        for (double v = low; v <= high + (step / 2); v += step)
        {
            s.Line(left - 4, Y(v), left + 4, Y(v), s.Thin);
            s.Formula(Number(v), left - 8, Y(v), LabelAnchor.Right, 11);
        }

        double slot = width / data.Count;
        var line = new List<(double X, double Y)>();
        for (int i = 0; i < data.Count; i++)
        {
            double x0 = left + (i * slot), mid = x0 + (slot / 2);
            double gap = kind == ChartKind.Histogram ? 0 : slot * 0.2;
            if (kind == ChartKind.Lines)
            {
                line.Add((mid, Y(data[i].Value)));
                s.Dot(mid, Y(data[i].Value), 4, filled: true, s.Accent);
            }
            else
            {
                s.Rectangle(x0 + gap, Math.Min(Y(data[i].Value), Y(0)), x0 + slot - gap, Math.Max(Y(data[i].Value), Y(0)), FillStyle.Light, s.Accent);
            }

            s.Text(data[i].Label, mid, Math.Max(bottom, Y(0)) + 8, LabelAnchor.Below, 12);
        }

        if (line.Count >= 2)
        {
            s.Curve(line, s.Accent);
        }
    }

    /// <summary>Setores: uma fatia por categoria, com a porcentagem; valores negativos não entram.</summary>
    private static void Pie(Diagrams.Sketch s, IReadOnlyList<(string Label, double Value)> data)
    {
        double total = data.Where(d => d.Value > 0).Sum(d => d.Value);
        double r = 120, cx = 260, cy = 150, start = -Math.PI / 2;
        s.Ellipse(cx, cy, r, r);
        int color = 0;
        foreach ((string label, double value) in data.Where(d => d.Value > 0))
        {
            double sweep = 2 * Math.PI * value / Math.Max(total, 1e-9);
            int steps = Math.Max(2, (int)(sweep / 0.1));
            List<(double X, double Y)> wedge = [(cx, cy), .. Enumerable.Range(0, steps + 1).Select(k =>
            {
                double a = start + (sweep * k / steps);
                return (cx + (r * Math.Cos(a)), cy + (r * Math.Sin(a)));
            })];
            s.Polygon(wedge, FillStyle.Light, new StrokeStyle(Palette[color++ % Palette.Length], s.Style.Width));
            double middle = start + (sweep / 2);
            s.Text($"{label} ({Number(Math.Round(100 * value / total, 1))}%)", cx + ((r + 18) * Math.Cos(middle)), cy + ((r + 18) * Math.Sin(middle)),
                Math.Cos(middle) >= 0 ? LabelAnchor.Left : LabelAnchor.Right, 12);
            start += sweep;
        }
    }

    /// <summary>Passo redondo (1, 2 ou 5 vezes uma potência de 10) perto do pedido.</summary>
    private static double NiceStep(double rough)
    {
        if (rough <= 0)
        {
            return 1;
        }

        double power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        double fraction = rough / power;
        return power * (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10);
    }

    /// <summary>Número com vírgula decimal e no máximo duas casas.</summary>
    private static string Number(double value) =>
        Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');
}
