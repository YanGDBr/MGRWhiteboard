using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Seta com condições e índices à esquerda (isótopos): digitação e arquivo.</summary>
public sealed class ChemistryNotationTests
{
    [Theory]
    [InlineData("^")]
    [InlineData("{}^{14}")]
    [InlineData("_6")]
    [InlineData(@"\xrightarrow")]
    public void IncompleteNotationIsRejected(string text) =>
        Assert.False(MathTextParser.TryParse(text, out _, out string? _));

    [Fact]
    public void ArrowWithConditionsAndIsotopeSurviveTheFile()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke[] strokes = [.. Enumerable.Range(0, 4).Select(i =>
            Stroke.Create([new InkPoint(i * 30, 0, i * 20), new InkPoint((i * 30) + 20, 30, (i * 20) + 8)], StrokeKind.Formula))];
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var root = new RowNode(
        [
            new PrescriptNode(new SymbolNode("C", SymbolRole.Identifier, [strokes[0].Id]), new SymbolNode("14", SymbolRole.Digit, [strokes[1].Id]), null),
            new StackNode(new SymbolNode("→", SymbolRole.Arrow, [strokes[2].Id]), new SymbolNode("Δ", SymbolRole.Identifier, [strokes[3].Id]), null),
        ]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, 0, 110, 30))]));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        ConvertedExpression restored = Assert.Single(loaded.Expressions);
        Assert.Equal(@"{}^{14}C\xrightarrow{Δ}", MathText.Format(restored.Root));
        Assert.All(strokes, s => Assert.Same(restored, loaded.ExpressionFor(s.Id)));
    }
}
