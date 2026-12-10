using System.IO.Compression;
using System.Text.Json.Nodes;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Cartão que esconde a resposta: comando, transformação e arquivo (formato 3).</summary>
public sealed class CoverItemTests
{
    [Fact]
    public void CoverIsAddedMovedSavedAndRaisesTheFormatVersion()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var cover = new CoverItem(ItemId.New(), new Bounds(10, 20, 110, 70));

        history.Execute(DocumentCommands.AddItem(cover));
        Assert.Equal("Esconder", history.UndoDescription);
        history.Execute(DocumentCommands.TransformSelection(document, [], [cover.Id], Transform2D.Translation(5, 5), "Mover"));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        CoverItem loaded = Assert.IsType<CoverItem>(Assert.Single(BoardFile.Read(stream).Items));
        Assert.Equal(new Bounds(15, 25, 115, 75), loaded.Placement);
        Assert.Equal(cover.Id, loaded.Id);
        Assert.Equal(3, SavedVersion(document));

        Assert.Throws<ArgumentException>(() => new CoverItem(ItemId.New(), new Bounds(0, 0, 0, 10)));
    }

    private static int SavedVersion(BoardDocument document)
    {
        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("manifest.json")!.Open());
        return (int)JsonNode.Parse(reader.ReadToEnd())!["version"]!;
    }
}
