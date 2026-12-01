using System.IO.Compression;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

public sealed class ItemTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4];

    private readonly BoardDocument _document = new();
    private readonly CommandHistory _history;

    public ItemTests() => _history = new CommandHistory(_document);

    [Fact]
    public void ImageNeedsItsContentAndUndoRemovesIt()
    {
        var image = new ImageItem(ItemId.New(), ImageItem.KeyFor(Png, ".png"), new Bounds(0, 0, 100, 50));

        Assert.Throws<ArgumentException>(() => DocumentCommands.AddItem(image));
        _history.Execute(DocumentCommands.AddItem(image, Png));
        Assert.Same(image, Assert.Single(_document.Items));

        _history.Undo();

        Assert.Empty(_document.Items);
    }

    [Fact]
    public void ImageKeyIsStableForTheSameContent() =>
        Assert.Equal(ImageItem.KeyFor(Png, "PNG"), ImageItem.KeyFor([.. Png], ".png"));

    [Fact]
    public void EraseSelectionRemovesStrokesAndItemsInOneStep()
    {
        Stroke stroke = Line(0, 0, 10, 10);
        var text = new TextItem(ItemId.New(), "Lei de Ohm", new Bounds(0, 20, 80, 40), 16, 0xFF000000);
        _history.Execute(DocumentCommands.AddStroke(stroke));
        _history.Execute(DocumentCommands.AddItem(text));

        _history.Execute(DocumentCommands.EraseSelection(_document, [stroke.Id], [text.Id]));
        Assert.Empty(_document.Strokes);
        Assert.Empty(_document.Items);

        _history.Undo();
        Assert.Single(_document.Strokes);
        Assert.Single(_document.Items);
    }

    [Fact]
    public void ResizingKeepsTheExpressionConvertedAndScalesTextAndShapes()
    {
        Stroke a = Line(0, 0, 10, 10);
        Stroke b = Line(0, 10, 10, 0);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.AddStroke(b));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("x", a, b)]));
        var text = new TextItem(ItemId.New(), "nota", new Bounds(0, 20, 40, 30), 10, 0xFF000000);
        var shape = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(0, 40), (20, 40), (20, 50), (0, 50)], StrokeStyle.Default);
        _history.Execute(DocumentCommands.AddItem(text));
        _history.Execute(DocumentCommands.AddItem(shape));

        _history.Execute(DocumentCommands.TransformSelection(
            _document, [a.Id, b.Id], [text.Id, shape.Id], Transform2D.ScaleAbout(0, 0, 2, 2)));

        Assert.Equal(new Bounds(0, 0, 20, 20), Assert.Single(_document.Expressions).InkBounds);
        Assert.Equal(20, ((TextItem)_document.FindItem(text.Id)!).FontSize);
        Assert.Equal((40, 100), ((ShapeItem)_document.FindItem(shape.Id)!).Points[2]);

        _history.Undo();

        Assert.Same(text, _document.FindItem(text.Id));
        Assert.Equal(new Bounds(0, 0, 10, 10), Assert.Single(_document.Expressions).InkBounds);
    }

    [Fact]
    public void EditTextReplacesItAndUndoRestores()
    {
        var text = new TextItem(ItemId.New(), "v = Δs", new Bounds(0, 0, 50, 20), 14, 0xFF000000);
        _history.Execute(DocumentCommands.AddItem(text));

        _history.Execute(DocumentCommands.EditText(_document, text.Id, "v = Δs/Δt", new Bounds(0, 0, 80, 20)));
        Assert.Equal("v = Δs/Δt", ((TextItem)_document.FindItem(text.Id)!).Text);

        _history.Undo();
        Assert.Same(text, _document.FindItem(text.Id));
    }

    [Fact]
    public void FileRoundTripKeepsItemsAndOnlyUsedImages()
    {
        byte[] other = [9, 9, 9];
        var image = new ImageItem(ItemId.New(), ImageItem.KeyFor(Png, "png"), new Bounds(0, 0, 100, 50));
        var removed = new ImageItem(ItemId.New(), ImageItem.KeyFor(other, "png"), new Bounds(0, 0, 10, 10));
        var text = new TextItem(ItemId.New(), "Ácido + base", new Bounds(0, 60, 120, 80), 18, 0xFF336699);
        var arrow = new ShapeItem(ItemId.New(), ShapeKind.Arrow, [(0, 100), (90, 100)], new StrokeStyle(0xFFE8A33D, 3));
        var formula = new TextItem(ItemId.New(), "x^2 + 2x = 3", new Bounds(0, 120, 90, 150), 28, 0xFF000000, isFormula: true);
        _history.Execute(DocumentCommands.AddItem(image, Png));
        _history.Execute(DocumentCommands.AddItem(removed, other));
        _history.Execute(DocumentCommands.AddItem(text));
        _history.Execute(DocumentCommands.AddItem(arrow));
        _history.Execute(DocumentCommands.AddItem(formula));
        _history.Execute(DocumentCommands.EraseSelection(_document, [], [removed.Id]));

        using var stream = new MemoryStream();
        BoardFile.Write(_document, stream);
        stream.Position = 0;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        {
            Assert.Single(zip.Entries, e => e.FullName.StartsWith("images/", StringComparison.Ordinal));
        }

        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        Assert.Equal([image.Id, text.Id, arrow.Id, formula.Id], loaded.Items.Select(i => i.Id));
        Assert.False(((TextItem)loaded.FindItem(text.Id)!).IsFormula);
        Assert.True(((TextItem)loaded.FindItem(formula.Id)!).IsFormula);
        Assert.Equal(Png, loaded.Images[image.ImageKey]);
        var loadedText = (TextItem)loaded.FindItem(text.Id)!;
        Assert.Equal(("Ácido + base", 18.0, 0xFF336699u), (loadedText.Text, loadedText.FontSize, loadedText.ColorArgb));
        var loadedArrow = (ShapeItem)loaded.FindItem(arrow.Id)!;
        Assert.Equal((ShapeKind.Arrow, arrow.Points[1], arrow.Style), (loadedArrow.Kind, loadedArrow.Points[1], loadedArrow.Style));
    }

    [Fact]
    public void ShapeValidatesItsPointCount() =>
        Assert.Throws<ArgumentException>(() =>
            new ShapeItem(ItemId.New(), ShapeKind.Triangle, [(0, 0), (1, 1)], StrokeStyle.Default));

    private static ConvertedExpression Expression(string value, params Stroke[] strokes) => TestInk.Expression(value, strokes);
}
