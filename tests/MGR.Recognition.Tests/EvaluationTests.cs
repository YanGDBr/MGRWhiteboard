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

    /// <summary>Com esta variável de ambiente igual a 1, o teste das gravações reais cobra as metas da etapa 4.</summary>
    public const string EnforceTargetsVariable = "MGR_COBRAR_METAS";

    /// <summary>
    /// Mede as escritas reais de data/samples/test quando existirem e mostra os números. Até a etapa 4 do
    /// plano ele só informa, para o <c>dotnet test</c> ficar verde e uma regressão de verdade aparecer;
    /// com <see cref="EnforceTargetsVariable"/>=1 (e pelo menos 30 amostras), cobra as metas.
    /// </summary>
    [Fact]
    public void RecordedTestSamplesMeetTheTargets()
    {
        string? root = FindRepositoryRoot();
        string folder = root is null ? "data/samples/test" : Path.Combine(root, "data", "samples", "test");
        List<InkSample> samples = root is null || !Directory.Exists(folder) ? [] : [.. InkSampleStore.LoadAll(folder)];
        if (samples.Count == 0)
        {
            // Sem as gravações (elas não vão para o repositório), não há o que medir: diz onde procurou.
            _output.WriteLine($"Nenhuma amostra gravada em {folder}.");
            return;
        }

        EvaluationReport report = RecognitionEvaluator.Evaluate(samples, AppRecognizer);
        _output.WriteLine(report.ToString());
        report.Failures.Take(30).ToList().ForEach(_output.WriteLine);
        bool enforce = Environment.GetEnvironmentVariable(EnforceTargetsVariable) == "1";
        _output.WriteLine(enforce
            ? "Metas cobradas (MGR_COBRAR_METAS=1)."
            : "Só informativo; para cobrar as metas da etapa 4, rode com MGR_COBRAR_METAS=1.");
        if (enforce && samples.Count >= 30)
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

    /// <summary>Pasta do repositório: subindo a partir da saída do build ou, se ela estiver fora (outra pasta de artefatos), a gravada no assembly.</summary>
    private static string? FindRepositoryRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MGRWhiteboard.slnx")))
            {
                return dir.FullName;
            }
        }

        string? recorded = typeof(EvaluationTests).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "RepositoryRoot")?.Value;
        return recorded is not null && File.Exists(Path.Combine(recorded, "MGRWhiteboard.slnx")) ? recorded : null;
    }
}
