using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

/// <summary>Copiar e colar dentro da lousa, e o traço de marca-texto.</summary>
public sealed class ClipTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 9, 9, 9];

    private readonly BoardDocument _document = new();
    private readonly CommandHistory _history;

    public ClipTests() => _history = new CommandHistory(_document);

    [Fact]
    public void PastedCopyIsNewShiftedAndStillConverted()
    {
        Stroke x1 = Line(0, 0, 10, 10);
        Stroke x2 = Line(0, 10, 10, 0);
        Stroke two = Line(12, -8, 16, -4);
        foreach (Stroke s in new[] { x1, x2, two })
        {
            _history.Execute(DocumentCommands.AddStroke(s));
        }

        _history.Execute(DocumentCommands.ChooseReading(_document, [x1.Id, x2.Id], "x"));
        var root = new ScriptNode(new SymbolNode("x", SymbolRole.Identifier, [x1.Id, x2.Id]), new SymbolNode("2", SymbolRole.Digit, [two.Id]), null);
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [new ConvertedExpression(root, new Bounds(0, -8, 16, 10))]));

        BoardClip clip = BoardClip.Capture(_document, [x1.Id, x2.Id, two.Id], []);
        PastedClip pasted = DocumentCommands.Paste(clip, 100, 50);
        _history.Execute(pasted.Command);

        Assert.Equal(6, _document.Strokes.Count);
        Assert.Equal(2, _document.Expressions.Count);
        Assert.Empty(pasted.Strokes.Intersect([x1.Id, x2.Id, two.Id]));
        ConvertedExpression copy = Assert.Single(_document.Expressions, e => e.Strokes.SetEquals(pasted.Strokes));
        Assert.Equal("x^{2}", MathText.Format(copy.Root));
        Assert.Equal(new Bounds(100, 42, 116, 60), copy.InkBounds);
        Assert.Equal(100, _document.FindStroke(pasted.Strokes[0])!.Bounds.Left, 6);
        // A decisão manual (ler como "x") vai junto, apontando para os traços novos.
        Assert.Equal("x", _document.DecisionFor(pasted.Strokes[0])?.Label);

        _history.Undo();

        Assert.Equal(3, _document.Strokes.Count);
        Assert.Single(_document.Expressions);
    }

    [Fact]
    public void ExpressionCopiedOnlyInPartIsPastedAsInk()
    {
        Stroke a = Line(0, 0, 10, 10);
        Stroke b = Line(20, 0, 30, 10);
        _history.Execute(DocumentCommands.AddStroke(a));
        _history.Execute(DocumentCommands.AddStroke(b));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("ab", a, b)]));

        _history.Execute(DocumentCommands.Paste(BoardClip.Capture(_document, [a.Id], []), 0, 40).Command);

        Assert.Single(_document.Expressions);
        Assert.Equal(3, _document.Strokes.Count);
    }

    [Fact]
    public void ItemsAndImagesAreCopiedWithNewIds()
    {
        var image = new ImageItem(ItemId.New(), ImageItem.KeyFor(Png, ".png"), new Bounds(0, 0, 40, 20));
        var text = new TextItem(ItemId.New(), "x^2", new Bounds(0, 30, 40, 50), 20, StrokeStyle.Default.ColorArgb, isFormula: true);
        _history.Execute(DocumentCommands.AddItem(image, Png));
        _history.Execute(DocumentCommands.AddItem(text));
        BoardClip clip = BoardClip.Capture(_document, [], [image.Id, text.Id]);

        // A cópia continua valendo depois que o original é apagado.
        _history.Execute(DocumentCommands.EraseSelection(_document, [], [image.Id, text.Id]));
        PastedClip pasted = DocumentCommands.Paste(clip, 10, 10);
        _history.Execute(pasted.Command);

        Assert.Equal(2, _document.Items.Count);
        Assert.DoesNotContain(image.Id, pasted.Items);
        ImageItem copy = Assert.Single(_document.Items.OfType<ImageItem>());
        Assert.Equal(new Bounds(10, 10, 50, 30), copy.Placement);
        Assert.Equal(1, copy.Version);
        Assert.Equal(Png, _document.Images[copy.ImageKey]);
        Assert.True(Assert.Single(_document.Items.OfType<TextItem>()).IsFormula);
    }

    [Fact]
    public void HighlighterStrokesSurviveSaveAndLoad()
    {
        Stroke highlight = Line(0, 0, 100, 0, StrokeKind.Highlighter).WithStyle(new StrokeStyle(0x66FFD43B, 16));
        _history.Execute(DocumentCommands.AddStroke(highlight));
        string path = Path.Combine(Path.GetTempPath(), $"mgr-highlight-{Guid.NewGuid():N}{BoardFile.Extension}");
        try
        {
            BoardFile.Save(_document, path);

            Stroke loaded = Assert.Single(BoardFile.Load(path).Strokes);

            Assert.Equal(StrokeKind.Highlighter, loaded.Kind);
            Assert.Equal(highlight.Style, loaded.Style);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
