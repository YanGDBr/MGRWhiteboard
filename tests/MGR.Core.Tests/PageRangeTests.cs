using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.Core.Tests;

/// <summary>Escolha de páginas de um PDF e o comando que põe as páginas na lousa (inseridas ou como fundo).</summary>
public sealed class PageRangeTests
{
    [Theory]
    [InlineData("", "0 1 2 3 4 5")]
    [InlineData("todas", "0 1 2 3 4 5")]
    [InlineData("1-3, 5", "0 1 2 4")]
    [InlineData(" 6 ; 2–2 ;1 ", "0 1 5")]
    public void ReadsWhatThePersonTypes(string text, string expected) =>
        Assert.Equal(expected, string.Join(" ", PageRange.Parse(text, 6)!));

    [Theory]
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("3-1")]
    [InlineData("a")]
    [InlineData("1-2-3")]
    [InlineData(",")]
    public void RefusesWhatDoesNotExist(string text) => Assert.Null(PageRange.Parse(text, 6));

    [Fact]
    public void PagesAsBackgroundGoBehindEverythingLockedAndUndoInOneStep()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var text = new TextItem(ItemId.New(), "já estava aqui", new Bounds(0, 0, 50, 20), 16, 0xFF000000);
        history.Execute(DocumentCommands.AddItem(text));

        byte[] first = [1, 2, 3], second = [4, 5, 6];
        var page1 = new ImageItem(ItemId.New(), ImageItem.KeyFor(first, ".png"), new Bounds(0, 0, 100, 140));
        var page2 = new ImageItem(ItemId.New(), ImageItem.KeyFor(second, ".png"), new Bounds(0, 180, 100, 320));
        history.Execute(DocumentCommands.AddPages([(page1, first), (page2, second)], background: true));

        Assert.Equal([page1.Id, page2.Id, text.Id], document.Items.Select(i => i.Id));
        Assert.True(document.IsLocked(page1.Id) && document.IsLocked(page2.Id));
        Assert.False(document.IsLocked(text.Id));

        history.Undo();
        Assert.Equal([text.Id], document.Items.Select(i => i.Id));

        history.Execute(DocumentCommands.AddPages([(page1, first)], background: false));
        Assert.Equal([text.Id, page1.Id], document.Items.Select(i => i.Id));
        Assert.False(document.IsLocked(page1.Id));
    }
}
