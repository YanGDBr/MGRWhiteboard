using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Matriz e determinante: digitação e arquivo.</summary>
public sealed class MatrixNodeTests
{
    [Theory]
    [InlineData(@"\begin{bmatrix}1&2\\3\end{bmatrix}")]
    [InlineData(@"\begin{bmatrix}1&\end{bmatrix}")]
    [InlineData(@"\begin{bmatrix}1&2")]
    [InlineData(@"\begin{foo}1\end{foo}")]
    [InlineData(@"\begin{bmatrix}1\end{pmatrix}")]
    [InlineData("1&2")]
    [InlineData(@"1\\2")]
    [InlineData(@"\end{bmatrix}")]
    public void MalformedMatrixIsRejected(string text) =>
        Assert.False(MathTextParser.TryParse(text, out _, out string? _));

    [Fact]
    public void TypedMatrixHasItsRowsAndDelimiter()
    {
        MatrixNode matrix = Assert.IsType<MatrixNode>(MathTextParser.Parse(@"\begin{vmatrix}a&b&c\\d&e&f\end{vmatrix}"));

        Assert.Equal(MatrixDelimiter.Bars, matrix.Delimiter);
        Assert.Equal(2, matrix.Rows.Length);
        Assert.Equal(3, matrix.Columns);
    }

    [Fact]
    public void ConvertedBinomialSurvivesTheFile()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke[] strokes = [.. Enumerable.Range(0, 4).Select(i =>
            Stroke.Create([new InkPoint(i * 20, 0, i * 20), new InkPoint((i * 20) + 10, 30, (i * 20) + 8)], StrokeKind.Formula))];
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        var root = new BinomialNode(
            new SymbolNode("n", SymbolRole.Identifier, [strokes[1].Id]),
            new SymbolNode("p", SymbolRole.Identifier, [strokes[2].Id]),
            [strokes[0].Id],
            [strokes[3].Id]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, 0, 70, 30))]));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        ConvertedExpression restored = Assert.Single(BoardFile.Read(stream).Expressions);
        Assert.Equal(@"\binom{n}{p}", MathText.Format(restored.Root));
        Assert.Equal(strokes.Select(s => s.Id), restored.Root.SourceStrokes());
    }

    [Fact]
    public void ConvertedMatrixSurvivesTheFileWithItsDelimiters()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke[] strokes = [.. Enumerable.Range(0, 6).Select(i =>
            Stroke.Create([new InkPoint(i * 20, 0, i * 20), new InkPoint((i * 20) + 10, 30, (i * 20) + 8)], StrokeKind.Formula))];
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        SymbolNode Digit(string value, int stroke) => new(value, SymbolRole.Digit, [strokes[stroke].Id]);
        var root = new MatrixNode(
            [[Digit("1", 1), Digit("2", 2)], [Digit("3", 3), Digit("4", 4)]],
            MatrixDelimiter.Brackets,
            [strokes[0].Id],
            [strokes[5].Id]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, 0, 110, 30))]));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        ConvertedExpression restored = Assert.Single(loaded.Expressions);
        MatrixNode matrix = Assert.IsType<MatrixNode>(restored.Root);
        Assert.Equal(@"\begin{bmatrix}1&2\\3&4\end{bmatrix}", MathText.Format(matrix));
        Assert.Equal([strokes[0].Id], matrix.LeftStrokes);
        Assert.Equal([strokes[5].Id], matrix.RightStrokes);
    }
}
