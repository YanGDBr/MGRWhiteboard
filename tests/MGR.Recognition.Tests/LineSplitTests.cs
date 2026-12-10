using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Equações uma embaixo da outra viram expressões separadas; frações e expoentes não se partem.</summary>
public sealed class LineSplitTests
{
    private static readonly ExpressionRecognizer Recognizer = new(new ShapeRecognizer(DefaultTemplates.Create()));
    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);

    [Theory]
    [InlineData(12)]
    [InlineData(20)]
    [InlineData(30)]
    public void EquationsWrittenOneBelowTheOtherStayApart(double lineGap)
    {
        // "2+3=5" e, logo abaixo, "4=1": perto o bastante para a regra antiga juntar tudo.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 34, 6, 20)
            .Write(ShapeClasses.Digit(3), 60, 0, 30)
            .Write(ShapeClasses.EqualsSign, 96, 8, 22)
            .Write(ShapeClasses.Digit(5), 126, 0, 30)
            .Write(ShapeClasses.Digit(4), 0, 30 + lineGap, 30)
            .Write(ShapeClasses.EqualsSign, 36, 38 + lineGap, 22)
            .Write(ShapeClasses.Digit(1), 66, 30 + lineGap, 30);

        Assert.Equal(["2+3=5", "4=1"], Read(ink));
    }

    [Fact]
    public void ThreeLinesBecomeThreeExpressions()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(1), 0, 0, 30).Write(ShapeClasses.EqualsSign, 34, 8, 22).Write(ShapeClasses.Digit(1), 62, 0, 30)
            .Write(ShapeClasses.Digit(2), 0, 44, 30).Write(ShapeClasses.EqualsSign, 34, 52, 22).Write(ShapeClasses.Digit(2), 62, 44, 30)
            .Write(ShapeClasses.Digit(3), 0, 88, 30).Write(ShapeClasses.EqualsSign, 34, 96, 22).Write(ShapeClasses.Digit(3), 62, 88, 30);

        Assert.Equal(["1=1", "2=2", "3=3"], Read(ink));
    }

    [Fact]
    public void AFractionStaysOneExpression()
    {
        // Com folga entre o numerador, a barra e o denominador (faixas vazias dos dois lados da barra).
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(1), 14, -14, 30)
            .Write(ShapeClasses.HorizontalLine, 0, 10, 40)
            .Write(ShapeClasses.Digit(2), 10, 42, 30);

        Assert.Equal(["\\frac{1}{2}"], Read(ink));
    }

    [Fact]
    public void AHighExponentBesideItsBaseStaysOneExpression()
    {
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.X, 0, 20, 30)
            .Write(ShapeClasses.Digit(2), 28, 0, 16);

        Assert.Single(Read(ink));
    }

    private static List<string> Read(Handwriting ink)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach (Stroke stroke in ink.Strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        return [.. Recognizer.Recognize(RegionSnapshot.Capture(document, Everything)).Expressions
            .OrderBy(e => e.InkBounds.Top)
            .Select(e => MathText.Format(e.Root))];
    }
}
