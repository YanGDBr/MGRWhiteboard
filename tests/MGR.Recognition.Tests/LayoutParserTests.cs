using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Casos de posição apontados na revisão, com símbolos e caixas controlados.</summary>
public sealed class LayoutParserTests
{
    [Fact]
    public void NegativeExponentKeepsTheMinusInTheExponent() =>
        Assert.Equal("x^{−2}", Parse(
            Sym(ShapeClasses.X, 0, 20, 20, 40),
            Sym(ShapeClasses.HorizontalLine, 22, 10, 30, 11),
            Sym(ShapeClasses.Digit(2), 31, 2, 39, 16)));

    [Fact]
    public void ExponentWithAnOperatorStaysTogether() =>
        Assert.Equal("x^{2+2}", Parse(
            Sym(ShapeClasses.X, 0, 20, 20, 40),
            Sym(ShapeClasses.Digit(2), 22, 2, 30, 16),
            Sym(ShapeClasses.Plus, 31, 5, 37, 11),
            Sym(ShapeClasses.Digit(2), 38, 2, 46, 16)));

    [Fact]
    public void ExponentStartingSlightlyBeforeTheEndOfTheBaseIsStillAnExponent() =>
        Assert.Equal("2+x^{2}", Parse(
            Sym(ShapeClasses.Digit(2), 0, 10, 18, 40),
            Sym(ShapeClasses.Plus, 22, 18, 38, 34),
            Sym(ShapeClasses.X, 42, 20, 62, 40),
            Sym(ShapeClasses.Digit(2), 59, 4, 67, 18)));

    [Fact]
    public void SmallTwoBelowAndRightOfXIsASubscript() =>
        Assert.Equal("x_{2}", Parse(
            Sym(ShapeClasses.X, 0, 0, 20, 20),
            Sym(ShapeClasses.Digit(2), 12, 16, 20, 30)));

    [Fact]
    public void DistantSmallTwoIsNotASubscript() =>
        Assert.Equal("x2", Parse(
            Sym(ShapeClasses.X, 0, 0, 20, 20),
            Sym(ShapeClasses.Digit(2), 46, 16, 54, 30)));

    [Fact]
    public void FractionWithNegativeNumeratorIsNotMistakenForEquals() =>
        Assert.Equal(@"\frac{−2}{3}", Parse(
            Sym(ShapeClasses.HorizontalLine, 2, 8, 14, 9),
            Sym(ShapeClasses.Digit(2), 16, 0, 26, 18),
            Sym(ShapeClasses.HorizontalLine, 0, 22, 40, 23),
            Sym(ShapeClasses.Digit(3), 12, 28, 24, 46)));

    [Fact]
    public void BarMisreadAsSevenStillFormsAFraction()
    {
        SymbolHypothesis bar = new(
            [Stroke(0, 22, 40, 24)],
            [new ShapeCandidate(ShapeClasses.Digit(7), 0.002, false), new ShapeCandidate(ShapeClasses.HorizontalLine, 0.0025, false)]);

        Assert.Equal(@"\frac{1}{2}", MathText.Format(LayoutParser.Parse(
            [Sym(ShapeClasses.Digit(1), 15, 0, 25, 18), bar, Sym(ShapeClasses.Digit(2), 12, 28, 24, 46)])));
    }

    [Fact]
    public void OperatorChosenManuallyDoesNotReceiveAnExponent()
    {
        SymbolHypothesis plus = new([Stroke(22, 22, 36, 36)], [new ShapeCandidate(ShapeClasses.X, 0.001, false)], forcedLabel: "+");

        Assert.Equal("x^{2}+3", MathText.Format(LayoutParser.Parse(
        [
            Sym(ShapeClasses.X, 0, 20, 20, 40),
            Sym(ShapeClasses.Digit(2), 21, 4, 29, 18),
            plus,
            Sym(ShapeClasses.Digit(3), 40, 12, 56, 40),
        ])));
    }

    [Fact]
    public void LowercaseXNextToADigitIsNotASubscript() =>
        // Geometria de uma escrita real de mouse: o "x" é ~80% da altura do "2" e fica um pouco mais baixo.
        Assert.Equal("2x", Parse(
            Sym(ShapeClasses.Digit(2), 278, 58, 306, 86),
            Sym(ShapeClasses.X, 313, 70, 329, 93)));

    [Fact]
    public void WideGapEqualsFromMouseWritingIsStillEquals() =>
        // Riscos de 18 e 22 de largura, 23 de distância (escrita real de mouse).
        Assert.Equal("x=3", Parse(
            Sym(ShapeClasses.X, 135, 63, 167, 116),
            Sym(ShapeClasses.HorizontalLine, 205, 52, 226, 53),
            Sym(ShapeClasses.HorizontalLine, 199, 75, 218, 77),
            Sym(ShapeClasses.Digit(3), 250, 40, 275, 100)));

    [Fact]
    public void SmallLetterOnTheBaselineAfterALetterIsASubscript() =>
        // "Vm" de velocidade média: o "m" tem ~40% da altura do "V" e fica apoiado na mesma linha.
        Assert.Equal("V_{m}", Parse(
            Neural("v", 0, 0, 30, 60),
            Neural("m", 32, 36, 52, 60)));

    [Fact]
    public void SmallDigitOnTheBaselineAfterALetterIsASubscript() =>
        Assert.Equal("V_{0}", Parse(
            Neural("v", 0, 0, 30, 60),
            Neural("0", 32, 34, 44, 60)));

    [Fact]
    public void SmallLetterAfterADigitIsACoefficientNotASubscript() =>
        Assert.Equal("2s", Parse(
            Neural("2", 0, 0, 24, 40),
            Neural("s", 28, 22, 40, 40)));

    [Fact]
    public void LetterAsTallAsADigitIsUppercase() =>
        Assert.Equal("2S", Parse(
            Neural("2", 0, 0, 24, 40),
            Neural("s", 28, 2, 50, 40)));

    [Fact]
    public void SmallLetterSlightlyLowerAfterADigitIsStillACoefficient() =>
        Assert.Equal("2x", Parse(
            Neural("2", 0, 0, 24, 40),
            Neural("x", 28, 25, 44, 47)));

    [Fact]
    public void ExponentDoesNotMakeTheBaseUppercase() =>
        Assert.Equal("v^{2}", Parse(
            Neural("v", 0, 20, 20, 40),
            Neural("2", 22, 8, 30, 18)));

    [Fact]
    public void LetterAloneStaysLowercase() =>
        Assert.Equal("v=3", Parse(
            Neural("v", 0, 20, 20, 40),
            Neural("=", 26, 24, 40, 36),
            Neural("3", 46, 0, 66, 40)));

    private static string Parse(params SymbolHypothesis[] symbols) => MathText.Format(LayoutParser.Parse(symbols));

    // Símbolo lido pelo modelo neural (rótulo = significado, com probabilidade).
    private static SymbolHypothesis Neural(string label, double left, double top, double right, double bottom) =>
        new([Stroke(left, top, right, bottom)], [new ShapeCandidate(label, 0.01, false, 0.99)]);

    private static SymbolHypothesis Sym(string shape, double left, double top, double right, double bottom) =>
        new([Stroke(left, top, right, bottom)], [new ShapeCandidate(shape, 0.001, false)]);

    private static Stroke Stroke(double left, double top, double right, double bottom) =>
        MGR.Core.Ink.Stroke.Create([new InkPoint(left, top, 0), new InkPoint(right, bottom, 10)], StrokeKind.Formula);
}
