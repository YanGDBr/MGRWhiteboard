using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Recognition.Neural;
using MGR.Recognition.SecondOpinion;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Segunda opinião: os leitores externos só mudam a leitura quando concordam e a árvore do app confirma.</summary>
public sealed class SecondOpinionJudgeTests
{
    [Theory]
    [InlineData(@"x^{2}+2x=3", "x^{2}+2x=3")]
    [InlineData(@"\frac { a } { b }", @"\frac{a}{b}")]
    [InlineData(@"\left( a + b \right) ^ { 2 }", "(a+b)^{2}")]
    [InlineData(@"2 H _ { 2 } + O _ { 2 } \rightarrow 2 H _ { 2 } O", "2H_{2}+O_{2}→2H_{2}O")]
    [InlineData(@"N_2 + 3H_2 \rightleftharpoons 2NH_3", "N_{2}+3H_{2}⇌2NH_{3}")]
    [InlineData(@"\mathrm{d} x \cdot y", "dx·y")]
    [InlineData(@"\alpha \le \beta", "α≤β")]
    public void LatexFromTheReadersBecomesTheAppTree(string latex, string expected) =>
        Assert.Equal(expected, LatexReading.Canonical(latex));

    [Theory]
    [InlineData("")]
    [InlineData(@"\frac{a}{")]
    public void UnreadableLatexIsIgnored(string latex) => Assert.Null(LatexReading.Canonical(latex));

    [Fact]
    public void ReadersThatAgreeFixASymbolAndKeepItsStrokes()
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);
        RecognizedExpression app = Single(new ExpressionRecognizer(classifier), ink.Strokes);
        Assert.Equal("2+3", MathText.Format(app.Root));

        // Os dois leitores dizem 2+5: o app aceita, com o 5 nos traços do 3 e marcado como dúvida.
        RecognizedExpression revised = Single(new ExpressionRecognizer(classifier, null, [new Fixed("2+5"), new Fixed("2 + 5")]), ink.Strokes);
        Assert.Equal("2+5", MathText.Format(revised.Root));
        Assert.Equal(ExpressionStatus.Uncertain, revised.Status);
        Assert.True(ink.Strokes.Select(s => s.Id).ToHashSet().SetEquals(revised.Symbols.SelectMany(s => s.StrokeIds)));
        Assert.Equal(ink.Strokes.Count, revised.Symbols.Sum(s => s.Strokes.Length));
    }

    [Theory]
    [InlineData("2+5", "2-5")]
    [InlineData("2+5", null)]
    [InlineData("2+3", "2+3")]
    [InlineData("2+35+7", "2+35+7")]
    public void DisagreementMissingReadingsOrImpossibleReadingsKeepTheApp(string first, string? second)
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);

        RecognizedExpression revised = Single(new ExpressionRecognizer(classifier, null, [new Fixed(first), new Fixed(second)]), ink.Strokes);
        Assert.Equal("2+3", MathText.Format(revised.Root));
        Assert.Equal(ExpressionStatus.Confident, revised.Status);
    }

    [Fact]
    public void AReaderThatFailsIsIgnored()
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);

        RecognizedExpression revised = Single(new ExpressionRecognizer(classifier, null, [new Fixed("2+5"), new Broken()]), ink.Strokes);
        Assert.Equal("2+3", MathText.Format(revised.Root));
    }

    [Fact]
    public void APrimaryEngineReadingIsUsedAloneAndKeepsTheStrokes()
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);

        // Um leitor só: vale a leitura dele, sem precisar de outro que concorde, com cada símbolo nos seus traços. O
        // classificador lia "3" com certeza, então o "5" aparece como dúvida, mesmo com o leitor seguro.
        RecognizedExpression sure = Single(new ExpressionRecognizer(classifier, primary: new Fixed("2+5", 0.95)), ink.Strokes);
        Assert.Equal("2+5", MathText.Format(sure.Root));
        Assert.Equal(ExpressionStatus.Uncertain, sure.Status);
        Assert.True(ink.Strokes.Select(s => s.Id).ToHashSet().SetEquals(sure.Symbols.SelectMany(s => s.StrokeIds)));
        Assert.Equal(0.95, sure.Symbols.Single(s => s.BestShape == "5").Candidates[0].Probability, 3);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"rac{a}{")]
    [InlineData("2+35+7")]
    public void WithoutAReadingThatFitsTheStrokesThePrimaryEngineKeepsTheApp(string? latex)
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);

        RecognizedExpression read = Single(new ExpressionRecognizer(classifier, primary: new Fixed(latex)), ink.Strokes);
        Assert.Equal("2+3", MathText.Format(read.Root));
        Assert.Equal(ExpressionStatus.Confident, read.Status);
        Assert.Equal("2+3", MathText.Format(Single(new ExpressionRecognizer(classifier, primary: new Broken()), ink.Strokes).Root));
    }

    [Fact]
    public void TheCombinedModeWeighsTheVotesAgainstHowTheStrokesLook()
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);
        IFormulaReader[] jury = [new Fixed("2+5"), new Fixed("2+5")];

        // Só os votos: os dois leitores ganham do app, com cada símbolo nos seus traços.
        RecognizedExpression votes = Single(new ExpressionRecognizer(classifier, MGR.Recognition.Layout.RecognitionOptions.Default with { CombinedFitWeight = 0 }, jury: jury), ink.Strokes);
        Assert.Equal("2+5", MathText.Format(votes.Root));
        Assert.True(ink.Strokes.Select(s => s.Id).ToHashSet().SetEquals(votes.Symbols.SelectMany(s => s.StrokeIds)));

        // Com a semelhança pesando muito, o "3" bem desenhado vence os votos.
        RecognizedExpression looks = Single(new ExpressionRecognizer(classifier, MGR.Recognition.Layout.RecognitionOptions.Default with { CombinedFitWeight = 20 }, jury: jury), ink.Strokes);
        Assert.Equal("2+3", MathText.Format(looks.Root));
        Assert.Equal(ExpressionStatus.Confident, looks.Status);
    }

    [Theory]
    [InlineData("2+3")]
    [InlineData("2+35+7")]
    [InlineData(null)]
    public void TheCombinedModeKeepsTheAppWhenTheReadersAgreeFailOrDoNotFit(string? latex)
    {
        ISymbolClassifier classifier = Classifier();
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.Plus, 28, 6, 18)
            .Write(ShapeClasses.Digit(3), 56, 0, 30);

        RecognizedExpression read = Single(new ExpressionRecognizer(classifier, jury: [new Fixed(latex), new Broken()]), ink.Strokes);
        Assert.Equal("2+3", MathText.Format(read.Root));
        Assert.Equal(ExpressionStatus.Confident, read.Status);
    }

    private static ISymbolClassifier Classifier() =>
        (ISymbolClassifier?)NeuralShapeClassifier.CreateDefault() ?? new ShapeRecognizer(DefaultTemplates.Create());

    private static RecognizedExpression Single(ExpressionRecognizer recognizer, IReadOnlyList<Stroke> strokes)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        return Assert.Single(recognizer.Recognize(RegionSnapshot.Capture(document, new Bounds(-10_000, -10_000, 10_000, 10_000))).Expressions);
    }

    private sealed class Fixed(string? latex, double confidence = 1) : IFormulaReader
    {
        public string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) => latex;

        public FormulaReading? ReadFormula(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) =>
            latex is null ? null : new FormulaReading(latex, confidence);
    }

    private sealed class Broken : IFormulaReader
    {
        public string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) => throw new InvalidOperationException("modelo ausente");
    }
}
