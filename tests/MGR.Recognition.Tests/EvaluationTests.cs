using System.Collections.Immutable;

using MGR.Recognition.Evaluation;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class EvaluationTests
{
    private static readonly ExpressionRecognizer Recognizer = new(new ShapeRecognizer(DefaultTemplates.Create()));

    // As escritas gravadas são medidas com o classificador do app (sem o perfil pessoal, que não fica no repositório).
    private static readonly ExpressionRecognizer AppRecognizer =
        new((ISymbolClassifier?)NeuralShapeClassifier.CreateDefault() ?? new ShapeRecognizer(DefaultTemplates.Create()));

    private readonly ITestOutputHelper _output;

    public EvaluationTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void SampleSurvivesSaveAndLoad()
    {
        InkSample sample = Sample(Algebra(), "x^{2}+2x=3");
        string path = Path.Combine(Path.GetTempPath(), $"mgr-sample-{Guid.NewGuid():N}.json");
        try
        {
            InkSampleStore.Save(sample, path);
            InkSample loaded = InkSampleStore.Load(path);

            Assert.Equal(sample.Expected, loaded.Expected);
            Assert.Equal(sample.Split, loaded.Split);
            Assert.Equal(sample.Strokes.Select(s => s.Id), loaded.Strokes.Select(s => s.Id));
            Assert.Equal(sample.Symbols.Select(s => s.Label), loaded.Symbols.Select(s => s.Label));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorrectlyAnnotatedAlgebraScoresFull()
    {
        EvaluationReport report = RecognitionEvaluator.Evaluate([Sample(Algebra(), "x^{2}+2x=3")], Recognizer);
        _output.WriteLine(report.ToString());

        Assert.Equal(1, report.Precision);
        Assert.Equal(1, report.Coverage);
        Assert.Equal(1, report.StructureAccuracy);
    }

    [Fact]
    public void ScribbleIsCountedAsKeptWhenItStaysInk()
    {
        Handwriting ink = new Handwriting().Write(ShapeClasses.Digit(2), 0, 0, 30).Scribble(300, 0, 40);

        EvaluationReport report = RecognitionEvaluator.Evaluate([Sample(ink, "")], Recognizer);

        Assert.Equal(1, report.Scribbles);
        Assert.Equal(1, report.ScribbleRejection);
    }

    [Fact]
    public void WrongReadingLowersPrecisionAndIsListed()
    {
        // A anotação diz que o primeiro símbolo era "y"; o reconhecedor converte "x".
        Handwriting ink = new Handwriting().Write(ShapeClasses.X, 0, 0, 24, label: "y");

        EvaluationReport report = RecognitionEvaluator.Evaluate([Sample(ink, "y")], Recognizer);

        Assert.Equal(0, report.Precision);
        Assert.Contains(report.Failures, f => f.Contains("esperado \"y\"", StringComparison.Ordinal));
    }

    [Fact]
    public void HyphenAnnotationMatchesTheMinusSign()
    {
        // O gravador anota o menos como "-" (hífen); o app produz "−".
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.HorizontalLine, 40, 14, 20, label: "-")
            .Write(ShapeClasses.Digit(3), 70, 0, 30);

        EvaluationReport report = RecognitionEvaluator.Evaluate([Sample(ink, "2-3")], Recognizer);

        Assert.Equal(3, report.ConvertedSymbols);
        Assert.Equal(1, report.Precision);
    }

    [Theory]
    [InlineData("x^{2}+2x=3", "x 2 + 2 x = 3")]
    [InlineData(@"x=\frac{3}{4}", "x = − 3 4")]
    [InlineData("2⇌3", "2 ⇌ 3")]
    [InlineData("N_{2}", "N 2")]
    public void ExpectedSymbolsFollowTheLinearText(string expected, string symbols) =>
        Assert.Equal(symbols.Split(' ').Order(StringComparer.Ordinal), ExpectedSymbols.From(expected).Order(StringComparer.Ordinal));

    [Fact]
    public void MismatchedLabelsAreReported()
    {
        // Como nas primeiras gravações reais: x lido como 6 e + como 1 e −.
        (ImmutableArray<string> missing, ImmutableArray<string> extra) =
            ExpectedSymbols.Compare("x^{2}+2x=3", ["6", "2", "1", "−", "2", "x", "=", "3"]);

        Assert.Equal(["+", "x"], missing.Order(StringComparer.Ordinal));
        Assert.Equal(["1", "6", "−"], extra.Order(StringComparer.Ordinal));
        Assert.Empty(ExpectedSymbols.Compare("x^{2}", ["2", "x", "?"]).Missing);
    }

    /// <summary>
    /// Mede as escritas reais de data/samples/test quando existirem. Com poucas amostras, só informa;
    /// a partir de 30, cobra as metas da etapa 4 do plano.
    /// </summary>
    [Fact]
    public void RecordedTestSamplesMeetTheTargets()
    {
        string? root = FindRepositoryRoot();
        List<InkSample> samples = root is null ? [] : [.. InkSampleStore.LoadAll(Path.Combine(root, "data", "samples", "test"))];
        if (samples.Count == 0)
        {
            _output.WriteLine("Nenhuma amostra gravada em data/samples/test ainda.");
            return;
        }

        EvaluationReport report = RecognitionEvaluator.Evaluate(samples, AppRecognizer);
        _output.WriteLine(report.ToString());
        report.Failures.Take(30).ToList().ForEach(_output.WriteLine);
        if (samples.Count >= 30)
        {
            Assert.True(report.Precision >= 0.98, $"Precisão {report.Precision:P1}");
            Assert.True(report.Coverage >= 0.70, $"Cobertura {report.Coverage:P1}");
        }
    }

    private static Handwriting Algebra() => new Handwriting()
        .Write(ShapeClasses.X, 0, 20, 24)
        .Write(ShapeClasses.Digit(2), 28, 4, 16)
        .Write(ShapeClasses.Plus, 46, 22, 20, label: "+")
        .Write(ShapeClasses.Digit(2), 74, 12, 32)
        .Write(ShapeClasses.X, 98, 22, 22)
        .Write(ShapeClasses.EqualsSign, 128, 22, 24, label: "=")
        .Write(ShapeClasses.Digit(3), 160, 12, 32);

    private static InkSample Sample(Handwriting ink, string expected)
    {
        ImmutableArray<SampleStroke> strokes = [.. ink.Strokes.Select((s, i) => new SampleStroke($"s{i}", s.Points))];
        ImmutableArray<SampleSymbol> symbols = [.. ink.Symbols.Select(s => new SampleSymbol([.. s.StrokeIndexes.Select(i => $"s{i}")], s.Label))];
        return new InkSample("sintetico", SampleSplit.Test, expected, strokes, symbols, DateTimeOffset.Now);
    }

    private static string? FindRepositoryRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MGRWhiteboard.slnx")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}
