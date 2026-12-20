using System.IO.Compression;
using System.Text.Json.Nodes;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Sólidos 3D e polígonos: itens, comandos e arquivo (com a versão do formato).</summary>
public sealed class SolidAndPolygonTests
{
    private static readonly StrokeStyle Pen = new(0xFF2F6FDB, 2);

    [Fact]
    public void SolidMovesResizesAndCopies()
    {
        var cube = new SolidItem(ItemId.New(), SolidKind.Cube, new Bounds(0, 0, 100, 100), Pen);

        var moved = (SolidItem)cube.Transform(Transform2D.Translation(10, 20));
        var copy = (SolidItem)cube.WithId(ItemId.New());

        Assert.Equal(new Bounds(10, 20, 110, 120), moved.Placement);
        Assert.Equal(2, moved.Version);
        Assert.NotEqual(cube.Id, copy.Id);
        Assert.Equal((cube.Kind, cube.Placement, cube.Style), (copy.Kind, copy.Placement, copy.Style));
        Assert.Throws<ArgumentException>(() => new SolidItem(ItemId.New(), SolidKind.Cone, Bounds.Empty, Pen));
    }

    [Fact]
    public void LinesBecomeOnePolygonInOneStep()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        ShapeItem[] lines =
        [
            new(ItemId.New(), ShapeKind.Line, [(0, 0), (100, 0)], Pen),
            new(ItemId.New(), ShapeKind.Line, [(100, 0), (50, 80)], Pen),
            new(ItemId.New(), ShapeKind.Line, [(50, 80), (0, 0)], Pen),
        ];
        foreach (ShapeItem line in lines)
        {
            history.Execute(DocumentCommands.AddItem(line));
        }

        var triangle = new ShapeItem(ItemId.New(), ShapeKind.Triangle, [(0, 0), (100, 0), (50, 80)], Pen);
        history.Execute(DocumentCommands.ReplaceItems(document, lines.Select(l => l.Id), triangle, "Adicionar forma"));

        Assert.Same(triangle, Assert.Single(document.Items));
        history.Undo();
        Assert.Equal(3, document.Items.Count);
    }

    [Fact]
    public void StrokesAndLinesBecomeOneShapeInOneStep()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke corner = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(100, 0, 10), new InkPoint(100, 60, 20)], StrokeKind.Free, Pen);
        var line = new ShapeItem(ItemId.New(), ShapeKind.Line, [(100, 60), (0, 60)], Pen);
        history.Execute(DocumentCommands.AddStroke(corner));
        history.Execute(DocumentCommands.AddItem(line));

        var rectangle = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(0, 0), (100, 0), (100, 60), (0, 60)], Pen);
        history.Execute(DocumentCommands.ReplaceWithItem(document, [corner.Id], [line.Id], rectangle, "Adicionar forma"));

        Assert.Empty(document.Strokes);
        Assert.Same(rectangle, Assert.Single(document.Items));
        history.Undo();
        Assert.Same(corner, Assert.Single(document.Strokes));
        Assert.Same(line, Assert.Single(document.Items));
    }

    [Fact]
    public void PolygonNeedsAtLeastThreePoints()
    {
        Assert.Equal(5, new ShapeItem(ItemId.New(), ShapeKind.Polygon, [(0, 0), (2, 0), (3, 2), (1, 3), (-1, 2)], Pen).Points.Length);
        Assert.Throws<ArgumentException>(() => new ShapeItem(ItemId.New(), ShapeKind.Polygon, [(0, 0), (1, 1)], Pen));
    }

    [Fact]
    public void SolidsAndPolygonsSurviveSaveAndLoadAndRaiseTheFormatVersion()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Assert.Equal(1, SavedVersion(document));

        var sphere = new SolidItem(ItemId.New(), SolidKind.Sphere, new Bounds(10, 10, 90, 90), Pen);
        var rhombus = new ShapeItem(ItemId.New(), ShapeKind.Polygon, [(50, 0), (100, 60), (50, 120), (0, 60)], Pen);
        history.Execute(DocumentCommands.AddItem(sphere));
        history.Execute(DocumentCommands.AddItem(rhombus));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        SolidItem solid = Assert.Single(loaded.Items.OfType<SolidItem>());
        Assert.Equal((sphere.Id, sphere.Kind, sphere.Placement, sphere.Style), (solid.Id, solid.Kind, solid.Placement, solid.Style));
        Assert.Equal(rhombus.Points, Assert.Single(loaded.Items.OfType<ShapeItem>()).Points);
        Assert.Equal(2, SavedVersion(document));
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
