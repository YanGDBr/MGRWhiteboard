using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Lugares marcados e ligações: comandos, desfazer e arquivo.</summary>
public sealed class PlaceLinkTests
{
    [Fact]
    public void PlacesAndLinksAreSavedAndRemovingAPlaceRemovesItsLinks()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke stroke = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(10, 0, 8)], StrokeKind.Free);
        history.Execute(DocumentCommands.AddStroke(stroke));
        var place = BoardPlace.Create("Exercício 3", new Bounds(1000, 1000, 1400, 1300));
        history.Execute(DocumentCommands.PutPlace(place));
        history.Execute(DocumentCommands.Link(document, BoardLink.ToPlace([stroke.Id], [], place.Id)));
        history.Execute(DocumentCommands.Link(document, BoardLink.ToBoard([stroke.Id], [], @"C:\aulas\fisica.mgrwb")));
        Assert.Single(document.Links);

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);
        Assert.Equal(place, Assert.Single(loaded.Places));
        Assert.Equal(@"C:\aulas\fisica.mgrwb", Assert.Single(loaded.Links).BoardPath);

        history.Undo();
        Assert.Equal(place.Id, Assert.Single(document.Links).PlaceId);
        history.Execute(DocumentCommands.RemovePlace(document, place.Id));
        Assert.Empty(document.Places);
        Assert.Empty(document.Links);
        history.Undo();
        Assert.Single(document.Places);
        Assert.Single(document.Links);
    }
}
