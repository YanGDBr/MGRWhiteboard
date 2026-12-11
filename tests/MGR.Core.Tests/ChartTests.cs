using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Tests;

/// <summary>Gráficos de estatística a partir dos dados de uma tabela.</summary>
public sealed class ChartTests
{
    private static (BoardDocument Document, TableItem Table) Table(params (string Label, string Value)[] rows)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var table = new TableItem(ItemId.New(), new Bounds(0, 0, 200, 40 * rows.Length), rows.Length, 2, StrokeStyle.Default);
        history.Execute(DocumentCommands.AddItem(table));
        for (int r = 0; r < rows.Length; r++)
        {
            history.Execute(DocumentCommands.AddItem(new TextItem(ItemId.New(), rows[r].Label, new Bounds(10, (40 * r) + 10, 60, (40 * r) + 30), 14, 0xFF000000)));
            history.Execute(DocumentCommands.AddItem(new TextItem(ItemId.New(), rows[r].Value, new Bounds(110, (40 * r) + 10, 160, (40 * r) + 30), 14, 0xFF000000, isFormula: true)));
        }

        return (document, table);
    }

    [Fact]
    public void ReadsCategoriesAndValuesSkippingTheHeader()
    {
        (BoardDocument document, TableItem table) = Table(("Cor", "Votos"), ("Azul", "12"), ("Verde", "3,5"), ("Vermelho", "2·5"), ("Sem dado", "?"));

        IReadOnlyList<(string Label, double Value)> data = Charts.Data(document, table);

        Assert.Equal([("Azul", 12.0), ("Verde", 3.5), ("Vermelho", 10.0)], data);
    }

    [Fact]
    public void TableWithoutNumbersHasNoChart()
    {
        (BoardDocument document, TableItem table) = Table(("a", "x"), ("b", "y"));
        Assert.Empty(Charts.Data(document, table));
    }

    [Theory]
    [InlineData(ChartKind.Bars, 3)]
    [InlineData(ChartKind.Histogram, 3)]
    public void BarsHaveOneRectanglePerCategory(ChartKind kind, int bars)
    {
        DiagramSketch chart = Charts.Build(kind, [("A", 1), ("B", 4), ("C", 2)], (0, 0), StrokeStyle.Default);
        Assert.Equal(bars, chart.Items.OfType<ShapeItem>().Count(s => s.Kind == ShapeKind.Rectangle));
        Assert.Equal(["A", "B", "C"], chart.Labels.Where(l => l.Kind == LabelKind.Text).Select(l => l.Text));
    }

    [Fact]
    public void LinesAndPie()
    {
        DiagramSketch lines = Charts.Build(ChartKind.Lines, [("A", 1), ("B", 4), ("C", 2)], (0, 0), StrokeStyle.Default);
        Assert.Single(lines.Items.OfType<ShapeItem>(), s => s.Kind == ShapeKind.Curve);

        DiagramSketch pie = Charts.Build(ChartKind.Pie, [("A", 1), ("B", 1), ("C", 2)], (0, 0), StrokeStyle.Default);
        Assert.Equal(3, pie.Items.OfType<ShapeItem>().Count(s => s.Kind == ShapeKind.Polygon));
        Assert.Contains(pie.Labels, l => l.Text == "C (50%)");
    }
}
