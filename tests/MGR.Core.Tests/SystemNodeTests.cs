using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Sistema de equações na árvore: texto, digitação e arquivo.</summary>
public sealed class SystemNodeTests
{
    [Fact]
    public void SystemsAreWrittenTypedAndSaved()
    {
        MathNode typed = MathTextParser.Parse(@"\begin{cases}x+y=2\\x-y=0\end{cases}");
        SystemNode system = Assert.IsType<SystemNode>(typed);
        Assert.Equal(2, system.Lines.Length);
        Assert.Equal(@"\begin{cases}x+y=2\\x−y=0\end{cases}", MathText.Format(system));

        // Uma expressão convertida que é um sistema volta igual do arquivo, com os traços da chave.
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke brace = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(-4, 30, 8), new InkPoint(0, 60, 16)], StrokeKind.Formula);
        Stroke one = Stroke.Create([new InkPoint(20, 0, 20), new InkPoint(20, 20, 28)], StrokeKind.Formula);
        Stroke two = Stroke.Create([new InkPoint(20, 40, 40), new InkPoint(30, 60, 48)], StrokeKind.Formula);
        foreach (Stroke stroke in new[] { brace, one, two })
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var root = new SystemNode(
            [new SymbolNode("1", SymbolRole.Digit, [one.Id]), new SymbolNode("2", SymbolRole.Digit, [two.Id])],
            [brace.Id]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(-4, 0, 30, 60))]));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);
        ConvertedExpression restored = Assert.Single(loaded.Expressions);
        Assert.Equal(@"\begin{cases}1\\2\end{cases}", MathText.Format(restored.Root));
        Assert.Same(restored, loaded.ExpressionFor(brace.Id));
    }
}
