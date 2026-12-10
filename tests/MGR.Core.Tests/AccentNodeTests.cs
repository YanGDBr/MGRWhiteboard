using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Barra e seta em cima: arquivo e traços.</summary>
public sealed class AccentNodeTests
{
    [Fact]
    public void ConvertedVectorAndMeanSurviveTheFileWithTheirMarks()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke arrow = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(20, 0, 8)], StrokeKind.Formula);
        Stroke f = Stroke.Create([new InkPoint(2, 6, 10), new InkPoint(14, 30, 18)], StrokeKind.Formula);
        Stroke bar = Stroke.Create([new InkPoint(40, 0, 20), new InkPoint(56, 0, 28)], StrokeKind.Formula);
        Stroke x = Stroke.Create([new InkPoint(42, 12, 30), new InkPoint(54, 30, 38)], StrokeKind.Formula);
        foreach (Stroke stroke in new[] { arrow, f, bar, x })
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var root = new RowNode(
        [
            new AccentNode(new SymbolNode("F", SymbolRole.Identifier, [f.Id]), AccentKind.Arrow, [arrow.Id]),
            new SymbolNode("+", SymbolRole.Operator, []),
            new AccentNode(new SymbolNode("x", SymbolRole.Identifier, [x.Id]), AccentKind.Bar, [bar.Id]),
        ]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, 0, 56, 30))]));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        ConvertedExpression restored = Assert.Single(loaded.Expressions);
        Assert.Equal(@"\vec{F}+\overline{x}", MathText.Format(restored.Root));
        Assert.Same(restored, loaded.ExpressionFor(arrow.Id));
        Assert.Same(restored, loaded.ExpressionFor(bar.Id));
    }
}
