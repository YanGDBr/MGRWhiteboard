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
    private static string Experimental(params SymbolHypothesis[] symbols) =>
        MathText.Format(LayoutParser.Parse(symbols, experimental: true));

    [Fact]
    public void NineAndQShareTheShapeButOnlyQDescends()
    {
        Assert.Equal("9q+3q=12q", Experimental(
            Neural("9", 123, 137, 173, 244), Neural("9", 199, 203, 223, 271), Neural("+", 245, 131, 300, 192),
            Neural("3", 337, 126, 366, 217), Neural("9", 386, 182, 415, 260), Neural("=", 462, 160, 517, 190),
            Neural("1", 550, 126, 590, 200), Neural("2", 603, 120, 660, 204), Neural("9", 670, 168, 699, 235)));
        Assert.Equal("90q+10q=100q", Experimental(
            Neural("9", 268, 320, 298, 411), Neural("0", 318, 321, 351, 393), Neural("9", 353, 360, 375, 427),
            Neural("+", 400, 317, 435, 383), Neural("1", 448, 322, 485, 386), Neural("0", 491, 322, 530, 383),
            Neural("9", 521, 355, 547, 417), Neural("=", 556, 336, 590, 352), Neural("1", 603, 320, 649, 389),
            Neural("0", 650, 337, 678, 388), Neural("0", 682, 334, 717, 393), Neural("9", 724, 372, 752, 426)));
        Assert.Equal("90q+3q=93q", Experimental(
            Neural("9", 69, 56, 118, 140), Neural("0", 125, 58, 159, 119), Neural("9", 173, 94, 194, 177),
            Neural("+", 212, 83, 245, 118), Neural("3", 262, 61, 291, 119), Neural("9", 300, 106, 330, 164),
            Neural("=", 350, 88, 381, 103), Neural("9", 388, 60, 420, 139), Neural("3", 423, 59, 454, 124),
            Neural("9", 464, 110, 495, 177)));
    }

    [Theory]
    [InlineData("v", "V·v=Vv")]
    [InlineData("c", "C·c=Cc")]
    public void HeightContrastWorksWithoutDigits(string letter, string expected)
    {
        SymbolHypothesis[] line = [Neural(letter, 117, 92, 185, 239), Neural("·", 210, 170, 216, 176),
            Neural(letter, 248, 162, 289, 213), Neural("=", 309, 160, 340, 183),
            Neural(letter, 360, 106, 411, 194), Neural(letter, 419, 155, 446, 190)];
        Assert.NotEqual(expected, Parse(line));
        Assert.Equal(expected, Experimental(line));
    }

    [Fact]
    public void ProportionsRespectScriptsAndDecisions()
    {
        Assert.Equal("Vv", Experimental(Neural("v", 0, 0, 40, 100), Neural("v", 45, 56, 67, 100)));
        Assert.Equal("Cc", Experimental(Neural("c", 0, 0, 40, 100), Neural("c", 45, 56, 67, 100)));
        Assert.Equal("C·c=Cc", Experimental(Neural("c", 117, 286, 178, 395), Neural("·", 202, 350, 209, 357),
            Neural("c", 238, 350, 282, 389), Neural("=", 300, 339, 332, 355),
            Neural("c", 350, 286, 404, 381), Neural("c", 416, 336, 445, 383)));
        Assert.Equal("v_{9}", Experimental(Neural("v", 0, 0, 30, 70), Neural("9", 32, 56, 51, 95)));
        Assert.Equal("v^{v}", Experimental(Neural("v", 0, 0, 30, 70), Neural("v", 32, -14, 51, 12)));
        Assert.Equal("99", Experimental(Neural("9", 0, 0, 35, 90), Neural("9", 39, 2, 70, 88)));
        var longNine = new SymbolHypothesis([Stroke(0, 0, 30, 92)],
            [new ShapeCandidate("q", 0.2, false, 0.8), new ShapeCandidate("9", 1.6, false, 0.2)]);
        Assert.Equal("90", Experimental(longNine, Neural("0", 44, 1, 80, 72)));
        Assert.Equal("q", Experimental(longNine));
        Assert.Equal("39", Experimental(Neural("3", 0, 0, 30, 70),
            new SymbolHypothesis([Stroke(33, 30, 54, 96)], [], "9")));
    }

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
    public void LettersWhoseCaseIsInDoubtAreNotTheRulerOfEachOther()
    {
        // "V=V+a": o primeiro "V", que o modelo lê como "v", não serve de altura de minúscula para o segundo; o "a" sim.
        Assert.Equal("V=V+a", Parse(
            Neural("v", 0, 0, 30, 64),
            Neural("=", 36, 24, 56, 38),
            Neural("v", 62, 2, 92, 64),
            Neural("+", 98, 22, 124, 48),
            Neural("a", 130, 30, 156, 64)));

        // "s=s+v·t" com o "t" de haste curta: ele não é régua de letra alta, e as letras ficam como o modelo leu.
        Assert.Equal("s=s+v·t", Parse(
            Neural("s", 0, 0, 30, 58),
            Neural("=", 36, 20, 56, 34),
            Neural("s", 62, 4, 92, 56),
            Neural("+", 98, 18, 124, 44),
            Neural("v", 130, 6, 160, 52),
            Neural("·", 166, 26, 169, 29),
            Neural("t", 176, 10, 200, 50)));
    }

    [Fact]
    public void LettersThatDescendBelowTheLineAreLowercase()
    {
        // "2p" e "2P" com a mesma altura: só o "p" desce abaixo da linha.
        Assert.Equal("2p", Parse(Neural("2", 0, 0, 24, 40), Neural("p", 28, 16, 48, 56)));
        Assert.Equal("2P", Parse(Neural("2", 0, 0, 24, 40), Neural("p", 28, 0, 48, 40)));
        Assert.Equal("4y", Parse(Neural("4", 0, 0, 24, 40), Neural("Y", 28, 14, 48, 56)));
    }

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
    public void ClearlyRaisedDigitAsTallAsTheBaseIsAnExponent() =>
        // "x²" de mouse: o "2" tem a altura do "x", mas está todo acima dele.
        Assert.Equal("x^{2}", Parse(
            Neural("x", 0, 20, 20, 40),
            Neural("2", 22, 6, 34, 26)));

    [Fact]
    public void LargeDigitClearlyBelowALetterIsASubscript() =>
        // "V₀": o "0" tem ~80% da altura do "V" e desce um terço abaixo da linha.
        Assert.Equal("V_{0}=", Parse(
            Neural("V", 0, 0, 30, 40),
            Neural("0", 34, 22, 52, 54),
            Neural("=", 60, 14, 80, 26)));

    [Fact]
    public void DescenderLetterAfterALetterIsAProductNotASubscript() =>
        Assert.Equal("ay", Parse(
            Neural("a", 0, 10, 20, 30),
            Neural("y", 24, 12, 42, 40)));

    [Fact]
    public void CircleInAChemicalFormulaIsOxygen() =>
        // H₂O com o "O" lido como zero (o modelo junta o, O e 0).
        Assert.Equal("H_{2}O", Parse(
            Neural("H", 0, 0, 24, 40),
            Neural("2", 26, 26, 36, 48),
            Neural("0", 40, 4, 66, 40)));

    [Fact]
    public void CircleAfterACoefficientIsOxygenAndInsideASubscriptIsZero()
    {
        // "2O₂": o círculo entre o coeficiente e o índice, do tamanho do "2", é o elemento.
        Assert.Equal("H_{2}+2O_{2}", Parse(
            Neural("H", 0, 0, 24, 40),
            Neural("2", 26, 26, 36, 48),
            Neural("+", 44, 10, 64, 30),
            Neural("2", 70, 4, 90, 40),
            Neural("0", 94, 4, 122, 40),
            Neural("2", 125, 26, 135, 48)));

        // "C₁₀": o círculo pequeno depois do "1" do índice é o zero.
        Assert.Equal("C_{10}H", Parse(
            Neural("C", 0, 0, 30, 40),
            Neural("1", 32, 22, 36, 44),
            Neural("0", 39, 22, 50, 44),
            Neural("H", 55, 0, 85, 40)));
    }

    [Fact]
    public void DigitAfterAnElementIsASubscriptEvenWhenWrittenLarge()
    {
        // Fe₂O₃ com o "2" quase do tamanho do "F", apoiado na linha.
        Assert.Equal("Fe_{2}O_{3}", Parse(
            Neural("F", 0, 0, 25, 40),
            Neural("e", 28, 18, 45, 40),
            Neural("2", 48, 16, 62, 44),
            Neural("0", 66, 2, 94, 40),
            Neural("3", 97, 18, 110, 44)));

        // O coeficiente antes da letra continua na linha.
        Assert.Equal("2H_{2}O", Parse(
            Neural("2", 0, 0, 20, 40),
            Neural("H", 25, 0, 55, 40),
            Neural("2", 58, 20, 70, 45),
            Neural("0", 74, 5, 100, 40)));
    }

    [Fact]
    public void NumberAfterAnElementStaysTogetherInTheSubscript() =>
        Assert.Equal("C_{6}H_{12}O_{6}", Parse(
            Neural("C", 0, 0, 30, 40),
            Neural("6", 32, 22, 44, 42),
            Neural("H", 48, 0, 78, 40),
            Neural("1", 80, 15, 86, 42),
            Neural("2", 89, 15, 104, 42),
            Neural("0", 108, 2, 136, 40),
            Neural("6", 138, 22, 150, 42)));

    [Fact]
    public void UppercaseReadingIsNotTheSecondLetterOfAnElement() =>
        // "NH₃": o "H" alto, lido como maiúsculo, não forma "Nh" com o "N".
        Assert.Equal("NH_{3}", Parse(
            Neural("N", 0, 0, 30, 40),
            Neural("H", 33, 0, 63, 40),
            Neural("3", 66, 20, 80, 45)));

    [Fact]
    public void RaisedSignIsAChargeOnlyInChemistry()
    {
        Assert.Equal("Na^{+}", Parse(
            Neural("N", 0, 0, 24, 40),
            Neural("a", 28, 18, 44, 40),
            Neural("+", 47, 0, 57, 10)));

        // Fora da química, um "−" escrito um pouco alto continua na linha.
        Assert.Equal("3x−7", Parse(
            Neural("3", 0, 0, 20, 40),
            Neural("x", 24, 18, 44, 40),
            Neural("−", 48, 14, 58, 16),
            Neural("7", 62, 0, 82, 40)));
    }

    [Fact]
    public void LimitArrowIsNotChemistry() =>
        Assert.Equal("x→0", Parse(
            Neural("x", 0, 15, 20, 40),
            Neural("→", 25, 20, 50, 30),
            Neural("0", 55, 10, 75, 40)));

    [Fact]
    public void ChemicalLettersSplitIntoElementsWithTheRightCase()
    {
        // "NaCl": o "c" (o modelo junta c e C) começa um elemento e o "1" é o "l" de "Cl".
        Assert.Equal("NaCl", Parse(
            Neural("N", 0, 0, 24, 40),
            Neural("a", 28, 18, 44, 40),
            Neural("c", 48, 2, 70, 40),
            Neural("1", 74, 0, 78, 40)));

        // "CO₂": duas letras da mesma altura são dois elementos.
        Assert.Equal("CO_{2}", Parse(
            Neural("c", 0, 2, 24, 40),
            Neural("0", 28, 2, 54, 40),
            Neural("2", 56, 26, 66, 48)));

        // "Co": o "o" bem menor (menos da metade) é a segunda letra do cobalto.
        Assert.Equal("Co", Parse(
            Neural("c", 0, 0, 24, 40),
            Neural("0", 28, 26, 42, 40)));

        // "CaCO₃": o círculo com 60% da altura do "C" ainda é o oxigênio, e o "3" afastado é índice.
        Assert.Equal("CaCO_{3}", Parse(
            Neural("c", 0, 0, 30, 40),
            Neural("a", 32, 22, 48, 40),
            Neural("c", 52, 0, 76, 40),
            Neural("0", 82, 8, 106, 32),
            Neural("3", 132, 4, 146, 42)));
    }

    [Fact]
    public void ChemicalElementsAreDrawnUpright()
    {
        MathNode root = LayoutParser.Parse([Neural("H", 0, 0, 24, 40), Neural("2", 26, 26, 36, 48), Neural("0", 40, 4, 66, 40)]);
        static IEnumerable<SymbolNode> Leaves(MathNode node) => node switch
        {
            SymbolNode s => [s],
            RowNode r => r.Children.SelectMany(Leaves),
            ScriptNode sc => Leaves(sc.Base).Concat(sc.Subscript is null ? [] : Leaves(sc.Subscript)),
            _ => [],
        };

        Assert.All(Leaves(root).Where(s => char.IsLetter(s.Value[0])), s => Assert.Equal(SymbolRole.Other, s.Role));
    }

    [Fact]
    public void PhysicsFormulaIsNotTreatedAsChemistry() =>
        Assert.Equal("v=s_{0}", Parse(
            Neural("v", 0, 20, 20, 40),
            Neural("=", 26, 24, 40, 36),
            Neural("s", 46, 20, 64, 40),
            Neural("0", 66, 32, 76, 48)));

    [Fact]
    public void LetterAloneStaysLowercase() =>
        Assert.Equal("v=3", Parse(
            Neural("v", 0, 20, 20, 40),
            Neural("=", 26, 24, 40, 36),
            Neural("3", 46, 0, 66, 40)));

    private static string Parse(params SymbolHypothesis[] symbols) => MathText.Format(LayoutParser.Parse(symbols));

    // Símbolo lido pelo modelo neural (rótulo = significado, com probabilidade).
    [Fact]
    public void EqualsWithAShortOrShiftedLineIsCombined()
    {
        // Um traço bem mais curto que o outro.
        Assert.Equal("x=3", Parse(
            Neural("x", 0, 10, 20, 40),
            Neural("−", 30, 18, 60, 20),
            Neural("−", 38, 28, 50, 30),
            Neural("3", 66, 5, 86, 40)));

        // Traços deslocados: só metade do menor fica sobre o outro.
        Assert.Equal("x=3", Parse(
            Neural("x", 0, 10, 20, 40),
            Neural("−", 32, 18, 57, 20),
            Neural("−", 22, 28, 42, 30),
            Neural("3", 66, 5, 86, 40)));
    }

    [Fact]
    public void LessThanOverALineIsLessOrEqual() =>
        Assert.Equal("x≤2", Parse(
            Neural("x", 0, 10, 20, 40),
            Neural("<", 30, 5, 50, 25),
            Neural("−", 28, 32, 52, 34),
            Neural("2", 60, 0, 80, 40)));

    [Fact]
    public void ArrowWithADetachedHeadIsCombined()
    {
        Assert.Equal("a→b", Parse(
            Neural("a", 0, 15, 20, 40),
            Neural("−", 30, 26, 60, 28),
            Neural(">", 66, 16, 80, 38),
            Neural("b", 90, 0, 110, 40)));

        Assert.Equal("a←b", Parse(
            Neural("a", 0, 15, 20, 40),
            Neural("<", 28, 16, 42, 38),
            Neural("−", 46, 26, 76, 28),
            Neural("b", 90, 0, 110, 40)));
    }

    [Fact]
    public void DotRightAboveAStemIsTheLetterI()
    {
        Assert.Equal("2i", Parse(
            Neural("2", 0, 0, 20, 40),
            Sym(ShapeClasses.Dot, 33, 2, 36, 5),
            Neural("1", 33, 12, 36, 40)));

        // O ponto da multiplicação, no meio da altura, continua sendo o ponto.
        Assert.Equal("U·i", Parse(
            Neural("U", 0, 0, 24, 40),
            Sym(ShapeClasses.Dot, 30, 20, 33, 23),
            Sym(ShapeClasses.Dot, 40, 4, 43, 7),
            Neural("1", 40, 14, 43, 40)));
    }

    [Fact]
    public void LettersSpellingAFunctionBecomeItsName()
    {
        // "sen x": s, e, n e o argumento.
        Assert.Equal(@"\sin x", Parse(
            Neural("s", 0, 20, 14, 40), Neural("e", 18, 20, 32, 40), Neural("n", 36, 20, 50, 40), Neural("x", 60, 20, 76, 40)));

        // "cos θ": o "o" chega como "0".
        Assert.Equal(@"\cosθ", Parse(
            Neural("c", 0, 20, 14, 40), Neural("0", 18, 20, 32, 40), Neural("s", 36, 20, 50, 40), Neural("θ", 60, 2, 76, 40)));

        // "P = mg cos θ": não é a fórmula química MgCOS.
        Assert.Equal(@"P=mg\cosθ", Parse(
            Neural("P", 0, 4, 20, 40), Neural("=", 26, 24, 40, 36), Neural("m", 46, 20, 66, 40), Neural("g", 70, 20, 84, 50),
            Neural("c", 92, 20, 106, 40), Neural("0", 110, 20, 124, 40), Neural("s", 128, 20, 142, 40), Neural("θ", 152, 2, 168, 40)));

        // "2 tg x" e "ln 2" (o "l" chega como "1").
        Assert.Equal(@"2\tan x", Parse(
            Neural("2", 0, 0, 20, 40), Neural("t", 26, 4, 38, 40), Neural("g", 42, 20, 56, 50), Neural("x", 64, 20, 80, 40)));
        Assert.Equal(@"\ln2", Parse(
            Neural("1", 0, 0, 4, 40), Neural("n", 8, 20, 22, 40), Neural("2", 30, 0, 50, 40)));
    }

    [Fact]
    public void ScriptsOnTheLastLetterGoToTheFunction()
    {
        // sen²x: o "2" pequeno no alto do "n".
        Assert.Equal(@"\sin^{2}x", Parse(
            Neural("s", 0, 20, 14, 40), Neural("e", 18, 20, 32, 40), Neural("n", 36, 20, 50, 40),
            Neural("2", 53, 6, 61, 18), Neural("x", 68, 20, 84, 40)));
    }

    [Fact]
    public void LettersWithoutAnArgumentStayLetters()
    {
        // "m = 10g": sem nada depois, não é log.
        Assert.Equal("m=10g", Parse(
            Neural("m", 0, 20, 20, 40), Neural("=", 26, 24, 40, 36),
            Neural("1", 46, 0, 50, 40), Neural("0", 56, 0, 74, 40), Neural("g", 80, 20, 94, 50)));

        // Fórmulas químicas continuam: CsCl (as grafias em inglês, como csc, ficam só para a digitação).
        Assert.Equal("CsCl", Parse(
            Neural("C", 0, 0, 20, 40), Neural("s", 24, 20, 36, 40), Neural("C", 40, 0, 60, 40), Neural("1", 64, 0, 68, 40)));

        // "cos" seguido de "=" também não.
        Assert.Equal("c0s=1", Parse(
            Neural("c", 0, 20, 14, 40), Neural("0", 18, 20, 32, 40), Neural("s", 36, 20, 50, 40),
            Neural("=", 56, 24, 70, 36), Neural("1", 76, 0, 80, 40)));
    }

    [Fact]
    public void SmallLowMarkBetweenDigitsIsTheDecimalComma()
    {
        // Lida como ponto ou como um "1" pequeno: entre algarismos e lá embaixo, é a vírgula.
        Assert.Equal("3,14", Parse(
            Neural("3", 0, 0, 20, 40), Neural("·", 23, 34, 27, 40), Neural("1", 30, 0, 33, 40), Neural("4", 38, 0, 58, 40)));
        Assert.Equal("2,5", Parse(
            Neural("2", 0, 0, 20, 40), Neural("1", 23, 32, 25, 46), Neural("5", 30, 0, 50, 40)));

        // O ponto da multiplicação, no meio da altura, continua ponto.
        Assert.Equal("2·5", Parse(
            Neural("2", 0, 0, 20, 40), Neural("·", 24, 18, 28, 22), Neural("5", 32, 0, 52, 40)));
    }

    [Fact]
    public void SmallRoundCircleHighAfterANumberIsTheDegree()
    {
        Assert.Equal("30°", Parse(
            Neural("3", 0, 0, 20, 40), Neural("0", 24, 0, 44, 40), Neural("0", 48, -2, 58, 8)));
        Assert.Equal("25°C", Parse(
            Neural("2", 0, 0, 20, 40), Neural("5", 24, 0, 44, 40), Neural("0", 47, -1, 56, 8), Neural("C", 60, 0, 80, 40)));

        // Ponto de multiplicação alto (a um terço da altura, como na escrita da pessoa) continua multiplicação.
        Assert.Equal("2·3", Parse(
            Neural("2", 0, 10, 30, 52), Neural("·", 43, 20, 48, 26), Neural("3", 65, 0, 82, 42)));

        // Zero de expoente, mais alto que largo: continua expoente (2⁰ = 1).
        Assert.Equal("2^{0}=1", Parse(
            Neural("2", 0, 0, 20, 40), Neural("0", 23, -6, 33, 10),
            Neural("=", 42, 18, 56, 28), Neural("1", 64, 0, 67, 40)));
    }

    [Fact]
    public void TwoThinBarsAroundAnExpressionAreAbsoluteValue()
    {
        Assert.Equal("|x−2|", Parse(
            Neural("1", 0, 0, 3, 44), Neural("x", 10, 18, 26, 40), Neural("−", 32, 28, 44, 30),
            Neural("2", 50, 4, 68, 40), Neural("1", 74, 0, 77, 44)));

        // Só números dentro: as barras precisam ser bem mais altas.
        Assert.Equal("|−3|", Parse(
            Neural("1", 0, -4, 3, 48), Neural("−", 10, 22, 20, 24), Neural("3", 24, 6, 42, 40), Neural("1", 48, -4, 51, 48)));
        Assert.Equal("1−31", Parse(
            Neural("1", 0, 0, 3, 40), Neural("−", 10, 20, 20, 22), Neural("3", 24, 0, 42, 40), Neural("1", 48, 0, 51, 40)));

        // Uns com operador no meio ou no fim continuam uns.
        Assert.Equal("1+1=2", Parse(
            Neural("1", 0, 0, 3, 40), Neural("+", 10, 12, 26, 28), Neural("1", 32, 0, 35, 40),
            Neural("=", 42, 16, 56, 26), Neural("2", 62, 0, 80, 40)));
    }

    [Fact]
    public void ArrowOrBarJustAboveIsAnAccent()
    {
        Assert.Equal(@"\vec{F}", Parse(Neural("→", 0, 0, 22, 6), Neural("F", 2, 10, 20, 40)));
        Assert.Equal(@"\overline{x}", Parse(Neural("−", 2, 8, 18, 10), Neural("x", 2, 18, 18, 40)));
        Assert.Equal(@"\overline{AB}", Parse(Neural("−", 0, 2, 44, 4), Neural("A", 0, 10, 20, 40), Neural("B", 24, 10, 44, 40)));

        // O índice se prende ao vetor, e a vírgula da dízima continua decimal.
        Assert.Equal(@"\vec{F}_{1}=0", Parse(
            Neural("→", 0, 0, 22, 6), Neural("F", 2, 10, 20, 40), Neural("1", 22, 32, 25, 48),
            Neural("=", 32, 20, 46, 30), Neural("0", 52, 10, 70, 40)));
        Assert.Equal(@"0,\overline{3}", Parse(
            Neural("0", 0, 0, 20, 40), Neural("·", 23, 34, 27, 40), Neural("−", 30, -8, 48, -6), Neural("3", 30, 0, 48, 40)));

        // Sinal de menos na linha, entre letras, não é barra.
        Assert.Equal("x−y", Parse(Neural("x", 0, 18, 16, 40), Neural("−", 22, 28, 34, 30), Neural("y", 40, 18, 56, 50)));
    }

    [Fact]
    public void ChargeAfterASubscriptGoesToTheElement()
    {
        Assert.Equal("SO_{4}^{2−}", Parse(
            Neural("S", 0, 0, 20, 40), Neural("0", 24, 0, 44, 40), Neural("4", 47, 30, 55, 46),
            Neural("2", 48, -6, 56, 8), Neural("−", 58, 0, 66, 2)));

        // O mesmo vale fora da química: o expoente logo depois do índice.
        Assert.Equal("x_{1}^{2}", Parse(
            Neural("x", 0, 18, 18, 40), Neural("1", 21, 34, 24, 48), Neural("2", 23, 4, 31, 16)));
    }

    [Fact]
    public void StatesAfterAFormulaAreLetters()
    {
        // O "g" não entra no índice pulando o parêntese, e o "1" entre parênteses é o "l".
        Assert.Equal("CO_{2}(g)", Parse(
            Neural("C", 0, 0, 20, 40), Neural("0", 24, 0, 44, 40), Neural("2", 46, 30, 54, 46),
            Neural("(", 58, 10, 64, 44), Neural("g", 66, 22, 78, 50), Neural(")", 80, 10, 86, 44)));
        Assert.Equal("H_{2}O(l)", Parse(
            Neural("H", 0, 0, 20, 40), Neural("2", 22, 30, 30, 46), Neural("0", 34, 0, 54, 40),
            Neural("(", 58, 10, 64, 44), Neural("1", 67, 12, 70, 40), Neural(")", 73, 10, 79, 44)));
        Assert.Equal("NaCl(aq)", Parse(
            Neural("N", 0, 0, 20, 40), Neural("a", 24, 18, 38, 40), Neural("C", 42, 0, 60, 40), Neural("1", 64, 0, 67, 40),
            Neural("(", 72, 10, 78, 44), Neural("a", 80, 22, 92, 40), Neural("9", 94, 22, 106, 50), Neural(")", 108, 10, 114, 44)));
    }

    [Fact]
    public void HydrateDotKeepsTheFormulaChemical()
    {
        Assert.Equal("CuSO_{4}·5H_{2}O", Parse(
            Neural("C", 0, 0, 20, 40), Neural("u", 24, 18, 38, 40), Neural("S", 42, 0, 62, 40), Neural("0", 66, 0, 86, 40),
            Neural("4", 89, 30, 97, 46), Neural("·", 102, 18, 106, 22), Neural("5", 110, 0, 130, 40), Neural("H", 134, 0, 154, 40),
            Neural("2", 156, 30, 164, 46), Neural("0", 168, 0, 188, 40)));

        // Fora disso, o ponto continua dizendo que não é química: "2·3".
        Assert.Equal("2·3", Parse(Neural("2", 0, 0, 20, 40), Neural("·", 24, 18, 28, 22), Neural("3", 32, 0, 52, 40)));
    }

    [Fact]
    public void GasArrowAfterAFormula() =>
        Assert.Equal("CO_{2}↑", Parse(
            Neural("C", 0, 0, 20, 40), Neural("0", 24, 0, 44, 40), Neural("2", 46, 30, 54, 46), Neural("↑", 60, 0, 68, 40)));

    [Fact]
    public void SmallWritingOverAnArrowIsItsCondition() =>
        Assert.Equal(@"CaCO_{3}\xrightarrow{Δ}CaO", Parse(
            Neural("C", 0, 0, 20, 40), Neural("a", 24, 18, 38, 40), Neural("C", 42, 0, 62, 40), Neural("0", 66, 0, 86, 40),
            Neural("3", 89, 30, 97, 46), Neural("Δ", 112, -2, 124, 10), Neural("→", 104, 18, 134, 24),
            Neural("C", 142, 0, 162, 40), Neural("a", 166, 18, 180, 40), Neural("0", 184, 0, 204, 40)));

    [Fact]
    public void LoneDashNearAnArrowIsNotACondition() =>
        Assert.DoesNotContain(@"\x", Parse(
            Neural("k", 0, 0, 18, 40), Neural("−", 22, 12, 36, 14), Neural("←", 22, 22, 40, 30), Neural("2", 46, 0, 66, 40)));

    [Fact]
    public void SmallDigitsLeftOfAnElementAreIsotopeNumbers()
    {
        Assert.Equal(@"{}^{14}_{6}C", Parse(
            Neural("1", 0, -6, 2, 8), Neural("4", 4, -6, 12, 8), Neural("6", 4, 28, 12, 42), Neural("C", 16, 0, 36, 40)));
        Assert.Equal(@"+{}^{4}_{2}He", Parse(
            Neural("+", 0, 12, 16, 28), Neural("4", 24, -6, 32, 8), Neural("2", 24, 28, 32, 42), Neural("H", 36, 0, 56, 40), Neural("e", 60, 18, 74, 40)));

        // Só o número atômico, sem o de massa, não é isótopo.
        Assert.DoesNotContain("{}", Parse(Neural("+", 0, 12, 16, 28), Neural("2", 24, 28, 32, 42), Neural("0", 36, 0, 56, 40)));

        // O expoente de "x²y" e os índices de "C₆H₁₂O₆" continuam onde estavam.
        Assert.Equal("x^{2}y", Parse(Neural("x", 0, 18, 18, 40), Neural("2", 20, 4, 28, 16), Neural("y", 32, 18, 48, 50)));
        Assert.Equal("C_{6}H_{12}O_{6}", Parse(
            Neural("C", 0, 0, 20, 40), Neural("6", 22, 30, 30, 46), Neural("H", 34, 0, 54, 40), Neural("1", 56, 30, 58, 46),
            Neural("2", 60, 30, 68, 46), Neural("0", 72, 0, 92, 40), Neural("6", 94, 30, 102, 46)));
    }

    [Fact]
    public void GridBetweenTallDelimitersIsAMatrix()
    {
        Assert.Equal(@"\begin{bmatrix}1&2\\3&4\end{bmatrix}", Parse(
            Neural("[", 0, 0, 8, 90), Neural("1", 16, 4, 30, 40), Neural("2", 50, 4, 66, 40),
            Neural("3", 16, 50, 30, 86), Neural("4", 50, 50, 66, 86), Neural("]", 74, 0, 82, 90)));

        // Traços verticais altos (lidos como "1") dos dois lados: determinante.
        Assert.Equal(@"\begin{vmatrix}a&b\\c&d\end{vmatrix}", Parse(
            Neural("1", 0, 0, 3, 90), Neural("a", 12, 18, 28, 40), Neural("b", 48, 4, 62, 40),
            Neural("c", 12, 64, 26, 86), Neural("d", 48, 50, 62, 86), Neural("1", 72, 0, 75, 90)));

        // Matriz coluna depois de "A =" (entre colchetes; entre parênteses, dois empilhados são o binomial).
        Assert.Equal(@"A=\begin{bmatrix}x\\y\end{bmatrix}", Parse(
            Neural("A", 0, 25, 20, 65), Neural("=", 26, 40, 40, 50), Neural("[", 48, 0, 56, 90),
            Neural("x", 64, 18, 80, 40), Neural("y", 64, 60, 80, 90), Neural("]", 88, 0, 96, 90)));
    }

    [Fact]
    public void TallParenthesesAroundAFractionAreNotAMatrix() =>
        Assert.Equal(@"(\frac{1}{2})", Parse(
            Neural("(", 0, 0, 8, 90), Neural("1", 20, 4, 24, 40), Neural("−", 12, 44, 36, 46), Neural("2", 16, 50, 32, 86), Neural(")", 44, 0, 52, 90)));

    [Fact]
    public void SetNotationIsReadWithNumberSetsAndBraces()
    {
        // {x ∈ ℝ | x > 2}
        Assert.Equal(@"\{x∈\mathbb{R}|x>2\}", Parse(
            Neural("{", 0, 0, 12, 44), Neural("x", 18, 18, 34, 40), Neural("∈", 42, 14, 58, 38), Neural("ℝ", 66, 2, 86, 40),
            Neural("1", 94, 0, 97, 44), Neural("x", 104, 18, 120, 40), Neural(">", 128, 14, 144, 36),
            Neural("2", 152, 2, 170, 40), Neural("}", 178, 0, 190, 44)));

        // {1, 2, 3}: o "1" continua número.
        Assert.Equal(@"\{1,2,3\}", Parse(
            Neural("{", 0, 0, 12, 44), Neural("1", 18, 2, 21, 40), Neural("·", 25, 36, 28, 42), Neural("2", 32, 2, 50, 40),
            Neural("·", 54, 36, 57, 42), Neural("3", 61, 2, 79, 40), Neural("}", 86, 0, 98, 44)));

        // A ∩ B = ∅
        Assert.Equal("A∩B=∅", Parse(
            Neural("A", 0, 0, 20, 40), Neural("∩", 28, 12, 46, 40), Neural("B", 54, 0, 74, 40),
            Neural("=", 82, 16, 96, 28), Neural("∅", 104, 0, 124, 40)));
    }

    [Fact]
    public void CountingNotation()
    {
        // 5!: haste fina com um ponto logo embaixo.
        Assert.Equal("5! =120", Parse(
            Neural("5", 0, 0, 20, 40), Neural("1", 26, 0, 29, 30), Neural("·", 26, 35, 29, 40), Neural("=", 36, 16, 50, 26),
            Neural("1", 58, 0, 61, 40), Neural("2", 66, 0, 86, 40), Neural("0", 90, 0, 110, 40)));

        // 1, 2, …: três pontos em fila.
        Assert.Equal("1,2,…", Parse(
            Neural("1", 0, 0, 3, 40), Neural("·", 8, 36, 11, 42), Neural("2", 16, 0, 36, 40), Neural("·", 40, 36, 43, 42),
            Neural("·", 56, 36, 59, 40), Neural("·", 64, 36, 67, 40), Neural("·", 72, 36, 75, 40)));

        // Σ com i = 1 embaixo e n em cima.
        Assert.Equal("Σ_{i=1}^{n}i", Parse(
            Neural("Σ", 0, 0, 40, 50), Neural("n", 14, -22, 26, -8), Neural("i", 2, 56, 8, 70), Neural("=", 12, 60, 24, 66),
            Neural("1", 28, 56, 31, 70), Neural("i", 50, 20, 56, 45)));

        // (n p) entre parênteses altos: número binomial.
        Assert.Equal(@"\binom{n}{p}", Parse(
            Neural("(", 0, 0, 8, 90), Neural("n", 16, 18, 32, 40), Neural("p", 16, 60, 32, 90), Neural(")", 40, 0, 48, 90)));
    }

    [Fact]
    public void IntegralKeepsIntegrandAndDifferentialOnTheLine()
    {
        SymbolHypothesis sign = Neural("∫", 0, 0, 22, 80);
        SymbolHypothesis x = Neural("x", 40, 30, 58, 52);
        SymbolHypothesis d = Neural("d", 68, 20, 86, 52);
        SymbolHypothesis variable = Neural("x", 90, 30, 108, 52);
        Assert.Equal(@"\int xdx", Parse(sign, x, d, variable));
        Assert.Equal(@"\int x^{2}dx", Parse(sign, x, Neural("2", 60, 13, 72, 27), d, variable));
        Assert.Equal(@"\int_{a}^{b}xdx", Parse(sign, Neural("a", 23, 64, 35, 78), Neural("b", 23, 2, 35, 20), x, d, variable));
        Assert.Equal(@"\int_{a}^{b}xdx", Parse(sign, Neural("a", 4, 85, 16, 99), Neural("b", 6, -23, 18, -5), x, d, variable));
        Assert.Equal(@"\int_{0}^{1}xdx", Parse(sign, Neural("0", 23, 64, 35, 80), Neural("1", 27, 0, 30, 16), x, d, variable));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DerivativeIsAFractionWithLetterD(bool withY)
    {
        var symbols = new List<SymbolHypothesis>
        {
            Neural("d", 6, 0, 22, 28),
            Sym(ShapeClasses.HorizontalLine, 0, 40, 54, 41),
            Neural("d", 6, 50, 22, 78),
            Neural("x", 27, 60, 44, 78),
        };
        if (withY)
        {
            symbols.Add(Neural("y", 27, 10, 44, 34));
        }

        FractionNode fraction = Assert.IsType<FractionNode>(LayoutParser.Parse(symbols));
        Assert.Equal(withY ? @"\frac{dy}{dx}" : @"\frac{d}{dx}", MathText.Format(fraction));
        RowNode denominator = Assert.IsType<RowNode>(fraction.Denominator);
        Assert.Equal(SymbolRole.Identifier, Assert.IsType<SymbolNode>(denominator.Children[0]).Role);
        MathNode numerator = fraction.Numerator;
        Assert.Equal(SymbolRole.Identifier, Assert.IsType<SymbolNode>(numerator is RowNode row ? row.Children[0] : numerator).Role);
    }

    [Fact]
    public void GeometryNotation()
    {
        Assert.Equal("∠ABC≅∠DEF", Parse(
            Neural("∠", 0, 10, 20, 40), Neural("A", 24, 0, 44, 40), Neural("B", 48, 0, 66, 40), Neural("C", 70, 0, 88, 40),
            Neural("≅", 96, 12, 114, 32), Neural("∠", 122, 10, 142, 40), Neural("D", 146, 0, 166, 40), Neural("E", 170, 0, 188, 40),
            Neural("F", 192, 0, 210, 40)));

        // Arco raso logo acima de AB.
        Assert.Equal(@"\overarc{AB}", Parse(Neural("⌒", 0, -2, 44, 8), Neural("A", 0, 12, 20, 52), Neural("B", 24, 12, 44, 52)));
    }

    [Fact]
    public void NumeratorWiderThanTheBarStaysInTheFraction()
    {
        // ω = 2π/T com o π passando da ponta da barra; os dois traços do "=" não entram na fração.
        Assert.Equal(@"ω=\frac{2π}{T}", Parse(
            Neural("ω", 0, 30, 20, 50), Neural("−", 28, 36, 44, 37), Neural("−", 28, 43, 44, 44),
            Neural("−", 54, 40, 82, 41), Neural("2", 58, 4, 74, 34), Neural("π", 80, 10, 100, 34),
            Neural("T", 60, 48, 78, 78)));
    }

    [Fact]
    public void DigitAfterALetterIsItsScript()
    {
        // O "l" de Cl chega do modelo como "1"; o "0" de v₀, do tamanho do "v", fica mais baixo que ele.
        Assert.Equal("NaCl_{2}→", Parse(Neural("N", -70, 0, -42, 40), Neural("a", -36, 18, -14, 40), Neural("c", 0, 0, 28, 40), Neural("1", 32, 0, 36, 40), Neural("2", 40, 24, 54, 48), Neural("→", 64, 18, 90, 26)));
        Assert.Equal("v_{0}=a", Parse(Neural("v", 0, 20, 20, 40), Neural("0", 22, 28, 34, 48), Neural("=", 44, 24, 60, 34), Neural("a", 70, 20, 90, 40)));
    }

    private static SymbolHypothesis Neural(string label, double left, double top, double right, double bottom) =>
        new([Stroke(left, top, right, bottom)], [new ShapeCandidate(label, 0.01, false, 0.99)]);

    private static SymbolHypothesis Sym(string shape, double left, double top, double right, double bottom) =>
        new([Stroke(left, top, right, bottom)], [new ShapeCandidate(shape, 0.001, false)]);

    private static Stroke Stroke(double left, double top, double right, double bottom) =>
        MGR.Core.Ink.Stroke.Create([new InkPoint(left, top, 0), new InkPoint(right, bottom, 10)], StrokeKind.Formula);
}
