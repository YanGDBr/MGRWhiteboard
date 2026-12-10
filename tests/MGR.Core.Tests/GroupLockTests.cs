using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Agrupar, desagrupar e travar, com desfazer e no arquivo.</summary>
public sealed class GroupLockTests
{
    [Fact]
    public void GroupsAndLocksAreUndoableAndSaved()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke stroke = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(10, 0, 8)], StrokeKind.Free);
        var image = new CoverItem(ItemId.New(), new Bounds(0, 0, 50, 50));
        var shape = new ShapeItem(ItemId.New(), ShapeKind.Line, [(0, 0), (5, 5)], StrokeStyle.Default);
        history.Execute(DocumentCommands.AddStroke(stroke));
        history.Execute(DocumentCommands.AddItem(image));
        history.Execute(DocumentCommands.AddItem(shape));

        history.Execute(DocumentCommands.Group(document, [stroke.Id], [shape.Id]));
        BoardGroup group = Assert.Single(document.Groups);
        Assert.Same(group, document.GroupOf(stroke.Id));
        Assert.Same(group, document.GroupOf(shape.Id));

        // Regrupar o traço com outro item tira ele do grupo antigo, que fica com um membro só e some.
        history.Execute(DocumentCommands.Group(document, [stroke.Id], [image.Id]));
        Assert.Null(document.GroupOf(shape.Id));
        Assert.Equal(document.GroupOf(stroke.Id), document.GroupOf(image.Id));
        history.Undo();
        Assert.Same(group, document.GroupOf(shape.Id));

        history.Execute(DocumentCommands.SetLocked(document, [image.Id], locked: true));
        Assert.True(document.IsLocked(image.Id));
        Assert.Equal("Travar", history.UndoDescription);

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);
        Assert.True(loaded.IsLocked(image.Id));
        BoardGroup reloaded = Assert.Single(loaded.Groups);
        Assert.Equal([stroke.Id], reloaded.Strokes);
        Assert.Equal([shape.Id], reloaded.Items);

        history.Execute(DocumentCommands.Ungroup(document, [], [shape.Id]));
        Assert.Empty(document.Groups);
        history.Undo();
        history.Undo();
        Assert.False(document.IsLocked(image.Id));
        Assert.Single(document.Groups);
    }
}
