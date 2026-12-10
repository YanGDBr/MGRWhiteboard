using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class ExpressionRecognizerTests
{
    private static readonly ExpressionRecognizer Recognizer = new(new ShapeRecognizer(DefaultTemplates.Create()));

    private readonly ITestOutputHelper _output;

    public ExpressionRecognizerTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void AlgebraWithExponent()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.X, 0, 20, 24)
            .Write(ShapeClasses.Digit(2), 28, 4, 16)
            .Write(ShapeClasses.Plus, 46, 22, 20)
            .Write(ShapeClasses.Digit(2), 74, 12, 32)
            .Write(ShapeClasses.X, 98, 22, 22)
            .Write(ShapeClasses.EqualsSign, 128, 22, 24)
            .Write(ShapeClasses.Digit(3), 160, 12, 32);

        RecognizedExpression result = Single(ink);

        Assert.Equal("x^{2}+2x=3", MathText.Format(result.Root));
        Assert.Equal(ExpressionStatus.Confident, result.Status);
    }

    [Fact]
    public void StackedFraction()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(1), 14, -6, 30)
            .Write(ShapeClasses.HorizontalLine, 0, 10, 40)
            .Write(ShapeClasses.Digit(2), 10, 36, 30);

        Assert.Equal(@"\frac{1}{2}", MathText.Format(Single(ink).Root));
    }

    [Fact]
    public void FractionInsideAnEquation()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.X, 0, 20, 22)
            .Write(ShapeClasses.EqualsSign, 30, 21, 22)
            .Write(ShapeClasses.Digit(3), 66, -12, 26)
            .Write(ShapeClasses.HorizontalLine, 60, 12, 34)
            .Write(ShapeClasses.Digit(4), 66, 36, 26);

        Assert.Equal(@"x=\frac{3}{4}", MathText.Format(Single(ink).Root));
    }

    [Fact]
    public void XBetweenNumbersIsAlwaysTheVariable()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.X, 26, 8, 16)
            .Write(ShapeClasses.Digit(3), 48, 0, 30);

        Assert.Equal("2x3", MathText.Format(Single(ink).Root));
    }

    [Fact]
    public void TwoOppositeHarpoonsFormEquilibrium()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.HarpoonRight, 28, -6, 32)
            .Write(ShapeClasses.HarpoonLeft, 28, 10, 32)
            .Write(ShapeClasses.Digit(3), 66, 0, 30);

        Assert.Equal("2⇌3", MathText.Format(Single(ink).Root));
    }

    [Fact]
    public void EqualsCompletedLaterIsStillGrouped()
    {
        // Primeiro risco do "=", depois o 2, e só então o segundo risco.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.X, 0, 6, 22)
            .WriteStroke(ShapeClasses.EqualsSign, 0, 30, 7, 24)
            .Write(ShapeClasses.Digit(2), 62, 0, 30)
            .WriteStroke(ShapeClasses.EqualsSign, 1, 30, 7, 24);

        Assert.Equal("x=2", MathText.Format(Single(ink).Root));
    }

    [Fact]
    public void SmallIsolatedDotBetweenNumbersIsMultiplication()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Digit(3), 44, 0, 30);
        var dot = Stroke.Create([new InkPoint(34, 15, 0), new InkPoint(36, 16, 8), new InkPoint(35, 17, 16)], StrokeKind.Formula);

        Assert.Equal("2·3", MathText.Format(Single(DocumentWith([.. ink.Strokes, dot])).Root));
    }

    [Fact]
    public void CrossingStrokesFormAPlusEvenWhenEachAloneLooksLikeOneAndMinus()
    {
        // O "+" de uma escrita real: cada risco sozinho é um "1" e um "−" quase perfeitos.
        var vertical = Stroke.Create([new InkPoint(235, 66, 0), new InkPoint(236, 82, 8), new InkPoint(237, 98, 16)], StrokeKind.Formula);
        var horizontal = Stroke.Create([new InkPoint(226, 76, 30), new InkPoint(242, 75, 38), new InkPoint(258, 75, 46)], StrokeKind.Formula);

        RecognizedExpression result = Single(DocumentWith([vertical, horizontal]));

        Assert.Equal("+", MathText.Format(result.Root));
    }

    [Fact]
    public void SeparateLinesBecomeSeparateExpressions()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Digit(3), 0, 200, 30);

        RegionRecognition result = Recognize(ink.Strokes);

        Assert.Equal(2, result.Expressions.Length);
    }

    [Fact]
    public void ScribbleOutsideTheRepertoireIsUncertain()
    {
        Handwriting ink = new Handwriting().Scribble(0, 0, 40);

        Assert.Equal(ExpressionStatus.Uncertain, Single(ink).Status);
    }

    [Fact]
    public void ManualDecisionsWin()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.X, 26, 8, 16)
            .Write(ShapeClasses.Digit(3), 48, 0, 30);
        BoardDocument document = DocumentWith(ink.Strokes);
        var history = new CommandHistory(document);
        StrokeId[] xStrokes = [.. ink.Strokes.Skip(1).Take(2).Select(s => s.Id)];

        history.Execute(DocumentCommands.ChooseReading(document, xStrokes, "×"));

        Assert.Equal("2×3", MathText.Format(Single(document).Root));
    }

    [Fact]
    public void KeepInkStrokesAreLeftOut()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Digit(3), 30, 0, 30);
        BoardDocument document = DocumentWith(ink.Strokes);
        var history = new CommandHistory(document);

        history.Execute(DocumentCommands.Decide(
            document, [new SymbolDecision([ink.Strokes[0].Id], SymbolDecisionKind.KeepInk)], "Manter"));

        Assert.Equal("3", MathText.Format(Single(document).Root));
    }

    [Fact]
    public void TableLinesKeepNeighbouringCellsApart()
    {
        // "2" e "3" lado a lado viram uma expressão só; com a linha de uma tabela entre eles, duas.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Digit(3), 36, 0, 30);
        Assert.Single(Recognize(ink.Strokes).Expressions);

        BoardDocument document = DocumentWith(ink.Strokes);
        var history = new CommandHistory(document);
        var table = new TableItem(ItemId.New(), new Bounds(-6, -6, 66, 40), 1, 2, StrokeStyle.Default);
        history.Execute(DocumentCommands.AddItem(table));

        Assert.Equal(2, Recognizer.Recognize(RegionSnapshot.Capture(document, Everything)).Expressions.Length);
    }

    private RecognizedExpression Single(Handwriting ink) => Single(DocumentWith(ink.Strokes));

    private RecognizedExpression Single(BoardDocument document)
    {
        RegionRecognition result = Recognizer.Recognize(RegionSnapshot.Capture(document, Everything));
        foreach (RecognizedExpression expression in result.Expressions)
        {
            _output.WriteLine(expression.ToString());
            foreach (var symbol in expression.Symbols)
            {
                _output.WriteLine($"  {symbol}  margem={symbol.Margin:F2}");
            }
        }

        return Assert.Single(result.Expressions);
    }

    private static RegionRecognition Recognize(IReadOnlyList<Stroke> strokes) =>
        Recognizer.Recognize(RegionSnapshot.Capture(DocumentWith(strokes), Everything));

    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);

    private static BoardDocument DocumentWith(IReadOnlyList<Stroke> strokes)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        return document;
    }
}
