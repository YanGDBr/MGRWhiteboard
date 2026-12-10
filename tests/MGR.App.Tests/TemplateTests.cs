using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Modelos de página: inseridos num passo, agrupados e selecionados.</summary>
public sealed class TemplateTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(PageTemplate.Exercise)]
    [InlineData(PageTemplate.Cornell)]
    [InlineData(PageTemplate.FormulaSheet)]
    public Task TemplateIsInsertedAsOneGroupedUndoableStep(PageTemplate template) =>
        BoardDriver.RunAsync(board =>
        {
            List<BoardItem> items = board.Window.InsertTemplate(template);

            Assert.True(items.Count >= 5);
            Assert.Equal(items.Count, board.Window.History.Document.Items.Count);
            Assert.Single(board.Window.History.Document.Groups);
            Assert.Equal(items.Count, board.Window.Board.SelectedItems.Count);
            Assert.Contains(items, i => i is TextItem);
            output.WriteLine(board.Snapshot($"template-{template.ToString().ToLowerInvariant()}.png"));

            board.Window.History.Undo();
            Assert.Empty(board.Window.History.Document.Items);
            Assert.Empty(board.Window.History.Document.Groups);
            return Task.CompletedTask;
        });
}
