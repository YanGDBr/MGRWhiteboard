using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Tests;

/// <summary>Cálculo das expressões para desenhar gráficos.</summary>
public sealed class MathEvaluatorTests
{
    [Theory]
    [InlineData("2+3·4", 0, 14)]
    [InlineData("x^2 - 2", 3, 7)]
    [InlineData("2x^2", 3, 18)]
    [InlineData("-x^2", 3, -9)]
    [InlineData("(x+1)^2", 2, 9)]
    [InlineData("3(x+1)", 2, 9)]
    [InlineData(@"\frac{1}{2}x", 4, 2)]
    [InlineData("sqrt(x+7)", 2, 3)]
    [InlineData("∛(-8)", 0, -2)]
    [InlineData("|x-5|", 2, 3)]
    [InlineData("3,5·2", 0, 7)]
    [InlineData("10^2", 0, 100)]
    [InlineData("log_2 8", 0, 3)]
    [InlineData("log 1000", 0, 3)]
    [InlineData("ln e", 0, 1)]
    [InlineData("sen^2 x + cos^2 x", 0.7, 1)]
    [InlineData("2 sen x", 0, 0)]
    [InlineData("4!", 0, 24)]
    [InlineData("π", 0, Math.PI)]
    public void EvaluatesCommonExpressions(string formula, double x, double expected)
    {
        double? value = MathEvaluator.Evaluate(MathTextParser.Parse(formula), new Dictionary<string, double> { ["x"] = x });
        Assert.NotNull(value);
        Assert.Equal(expected, value.Value, 9);
    }

    [Theory]
    [InlineData("1/x", 0)]
    [InlineData("sqrt(x)", -1)]
    [InlineData("ln x", 0)]
    [InlineData("2y", 1)]
    [InlineData(@"\vec{F}", 1)]
    [InlineData(@"\int x", 1)]
    [InlineData(@"\int_0^1 x dx", 1)]
    public void UndefinedOrUnknownHasNoValue(string formula, double x) =>
        Assert.Null(MathEvaluator.Evaluate(MathTextParser.Parse(formula), new Dictionary<string, double> { ["x"] = x }));

    [Theory]
    [InlineData("y = x^2 - 2", 3, 7)]
    [InlineData("f(x) = 2x + 1", 3, 7)]
    [InlineData("2x + 1 = y", 3, 7)]
    [InlineData("sen x", 0, 0)]
    public void FunctionOfXComesFromTheEquationOrTheExpression(string formula, double x, double expected)
    {
        Func<double, double?> function = MathEvaluator.FunctionOfX(MathTextParser.Parse(formula))!;
        Assert.NotNull(function);
        Assert.Equal(expected, function(x)!.Value, 9);
    }

    [Theory]
    [InlineData("x + y = 2")]
    [InlineData("2 + 3")]
    [InlineData("y = 2a")]
    public void NotAFunctionOfX(string formula) =>
        Assert.Null(MathEvaluator.FunctionOfX(MathTextParser.Parse(formula)));

    [Fact]
    public void GraphOfOneOverXHasTwoSeparateBranches()
    {
        Func<double, double?> function = MathEvaluator.FunctionOfX(MathTextParser.Parse("y = 1/x"))!;
        DiagramSketch graph = Diagrams.FunctionGraph(function, (0, 0), StrokeStyle.Default);

        ShapeItem[] curves = [.. graph.Items.OfType<ShapeItem>().Where(s => s.Kind == ShapeKind.Curve)];
        Assert.Equal(2, curves.Length);
        double size = 2 * Diagrams.CartesianHalf * Diagrams.CartesianUnit;
        Assert.All(curves.SelectMany(c => c.Points), p => Assert.InRange(p.Y, -20, size + 20));
    }
}
