using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Raiz na árvore: erros da digitação e arquivo.</summary>
public sealed class RootNodeTests
{
    [Theory]
    [InlineData("√")]
    [InlineData(@"\sqrt")]
    [InlineData(@"\sqrt[3]")]
    [InlineData("√)")]
    public void RootWithoutRadicandIsRejected(string text) =>
        Assert.False(MathTextParser.TryParse(text, out _, out string? _));

    [Fact]
    public void ConvertedRootSurvivesTheFileWithItsStrokes()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke radical = Stroke.Create([new InkPoint(0, 20, 0), new InkPoint(8, 40, 8), new InkPoint(16, 0, 16), new InkPoint(60, 0, 24)], StrokeKind.Formula);
        Stroke three = Stroke.Create([new InkPoint(0, 0, 30), new InkPoint(6, 8, 38)], StrokeKind.Formula);
        Stroke x = Stroke.Create([new InkPoint(25, 10, 40), new InkPoint(45, 35, 48)], StrokeKind.Formula);
        foreach (Stroke stroke in new[] { radical, three, x })
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var root = new RootNode(
            new SymbolNode("x", SymbolRole.Identifier, [x.Id]),
            new SymbolNode("3", SymbolRole.Digit, [three.Id]),
            [radical.Id]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, 0, 60, 40))]));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        ConvertedExpression restored = Assert.Single(loaded.Expressions);
        Assert.Equal(@"\sqrt[3]{x}", MathText.Format(restored.Root));
        Assert.Same(restored, loaded.ExpressionFor(radical.Id));
        Assert.Equal([radical.Id, three.Id, x.Id], restored.Root.SourceStrokes());
    }
}
