using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>
/// Repete as demonstrações com várias sementes de variação e mede precisão (o que foi convertido
/// estava certo) e cobertura (quanto foi convertido). Com exemplos sintéticos, é só um piso:
/// a medida que vale virá das escritas reais gravadas.
/// </summary>
public sealed class RobustnessTests
{
    private const int Seeds = 30;
    private static readonly ExpressionRecognizer Recognizer = new(new ShapeRecognizer(DefaultTemplates.Create()));
    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);

    private readonly ITestOutputHelper _output;

    public RobustnessTests(ITestOutputHelper output) => _output = output;

    public static TheoryData<string> Scenarios => ["algebra", "fraction", "times", "equilibrium"];

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void ConvertedResultsAreCorrectAcrossSeeds(string scenario)
    {
        int converted = 0;
        int correct = 0;
        var wrong = new List<string>();
        for (int seed = 1; seed <= Seeds; seed++)
        {
            (Handwriting ink, string expected) = Build(scenario, seed);
            RecognizedExpression result = Recognize(ink);
            string text = MathText.Format(result.Root);
            if (result.Status != ExpressionStatus.Confident)
            {
                continue;
            }

            converted++;
            if (text == expected)
            {
                correct++;
            }
            else
            {
                wrong.Add($"semente {seed}: {text}");
            }
        }

        double precision = converted == 0 ? 1 : correct / (double)converted;
        double coverage = converted / (double)Seeds;
        _output.WriteLine($"{scenario}: precisão {precision:P0}, cobertura {coverage:P0}");
        wrong.ForEach(_output.WriteLine);

        Assert.True(precision >= 0.95, $"Precisão {precision:P0}: {string.Join("; ", wrong)}");
        Assert.True(coverage >= 0.7, $"Cobertura {coverage:P0}");
    }

    private static (Handwriting Ink, string Expected) Build(string scenario, int seed) => scenario switch
    {
        "algebra" => (new Handwriting(seed)
            .Write(ShapeClasses.X, 0, 20, 24)
            .Write(ShapeClasses.Digit(2), 28, 4, 16)
            .Write(ShapeClasses.Plus, 46, 22, 20)
            .Write(ShapeClasses.Digit(2), 74, 12, 32)
            .Write(ShapeClasses.X, 98, 22, 22, variant: seed)
            .Write(ShapeClasses.EqualsSign, 128, 22, 24)
            .Write(ShapeClasses.Digit(3), 160, 12, 32), "x^{2}+2x=3"),
        "fraction" => (new Handwriting(seed)
            .Write(ShapeClasses.Digit(1), 14, -6, 30, variant: seed)
            .Write(ShapeClasses.HorizontalLine, 0, 10, 40)
            .Write(ShapeClasses.Digit(2), 10, 36, 30), @"\frac{1}{2}"),
        "times" => (new Handwriting(seed)
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.X, 26, 8, 16)
            .Write(ShapeClasses.Digit(3), 48, 0, 30), "2×3"),
        "equilibrium" => (new Handwriting(seed)
            .Write(ShapeClasses.Digit(2), 0, 0, 30)
            .Write(ShapeClasses.HarpoonRight, 28, -6, 32, variant: seed)
            .Write(ShapeClasses.HarpoonLeft, 28, 10, 32, variant: seed)
            .Write(ShapeClasses.Digit(3), 66, 0, 30), "2⇌3"),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static RecognizedExpression Recognize(Handwriting ink)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach (Stroke stroke in ink.Strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        return Recognizer.Recognize(RegionSnapshot.Capture(document, Everything)).Expressions.Single();
    }
}
