using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Tabela: grade, linhas e colunas a mais ou a menos e arquivo.</summary>
public sealed class TableItemTests
{
    [Fact]
    public void TableGrowsShrinksAndSurvivesSaveAndLoad()
    {
        TableItem table = ShapePresets.BuildTable((0, 0), (330, 132), StrokeStyle.Default);
        Assert.Equal((3, 3), (table.Rows, table.Columns));
        Assert.Equal(8, table.Lines.Count());

        TableItem bigger = table.Resize(1, 1);
        Assert.Equal((4, 4), (bigger.Rows, bigger.Columns));
        Assert.Equal(table.CellWidth, bigger.CellWidth, 6);
        Assert.Equal(table.Placement.Bottom + table.CellHeight, bigger.Placement.Bottom, 6);
        Assert.Equal(1, table.Resize(-5, 0).Rows);

        var document = new BoardDocument();
        new CommandHistory(document).Execute(DocumentCommands.AddItem(bigger));
        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        TableItem loaded = Assert.IsType<TableItem>(Assert.Single(BoardFile.Read(stream).Items));
        Assert.Equal((bigger.Rows, bigger.Columns, bigger.Placement), (loaded.Rows, loaded.Columns, loaded.Placement));
    }

    [Fact]
    public void SegmentsCross()
    {
        Assert.True(new Segment(0, 0, 10, 10).Crosses(new Segment(0, 10, 10, 0)));
        Assert.False(new Segment(0, 0, 10, 0).Crosses(new Segment(0, 5, 10, 5)));
        Assert.False(new Segment(0, 0, 4, 4).Crosses(new Segment(6, 0, 10, 0)));
    }
}
