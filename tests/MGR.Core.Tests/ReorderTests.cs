using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Tests;

/// <summary>Trazer para frente e enviar para trás, com desfazer.</summary>
public sealed class ReorderTests
{
    [Fact]
    public void ItemsMoveToTheTopOrBottomKeepingTheirOrder()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        ShapeItem[] shapes = [.. Enumerable.Range(0, 4).Select(i => Shape(i * 10))];
        foreach (ShapeItem shape in shapes)
        {
            history.Execute(DocumentCommands.AddItem(shape));
        }

        history.Execute(DocumentCommands.Reorder(document, [shapes[2].Id, shapes[0].Id], toFront: true));
        Assert.Equal([shapes[1].Id, shapes[3].Id, shapes[0].Id, shapes[2].Id], document.Items.Select(i => i.Id));

        history.Execute(DocumentCommands.Reorder(document, [shapes[3].Id, shapes[2].Id], toFront: false));
        Assert.Equal([shapes[3].Id, shapes[2].Id, shapes[1].Id, shapes[0].Id], document.Items.Select(i => i.Id));
        Assert.Equal("Enviar para trás", history.UndoDescription);

        history.Undo();
        history.Undo();
        Assert.Equal(shapes.Select(s => s.Id), document.Items.Select(i => i.Id));
    }

    private static ShapeItem Shape(double x) =>
        new(ItemId.New(), ShapeKind.Rectangle, [(x, 0), (x + 5, 0), (x + 5, 5), (x, 5)], StrokeStyle.Default, fill: FillStyle.Solid);
}
