using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Raiz escrita à mão: o que fica sob o traço vira radicando, o pequeno no canto vira índice.</summary>
public sealed class RootRecognitionTests
{
    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);
    private static readonly ExpressionRecognizer Recognizer =
        new((ISymbolClassifier?)NeuralShapeClassifier.CreateDefault() ?? new ShapeRecognizer(DefaultTemplates.Create()));

    [Fact]
    public void SquareRootOfANumber()
    {
        // √2: sinal num traço só, com o "2" sob o traço de cima.
        Handwriting ink = new Handwriting().Write(ShapeClasses.Digit(2), 30, 0, 30);

        Assert.Equal([@"\sqrt{2}"], Read([Sign(0, -6, 32, 22, 62), .. ink.Strokes]));
    }

    [Fact]
    public void SignDrawnInTwoStrokesAlsoWorks()
    {
        Handwriting ink = new Handwriting().Write(ShapeClasses.Digit(7), 30, 0, 30);
        List<Stroke> sign = SignInTwoStrokes(0, -6, 32, 22, 62);

        Assert.Equal([@"\sqrt{7}"], Read([.. sign, .. ink.Strokes]));
    }

    [Fact]
    public void SmallNumberInTheCornerIsTheIndex()
    {
        // ∛8: o "3" pequeno acima da ponta da esquerda.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(3), -2, -8, 13)
            .Write(ShapeClasses.Digit(8), 30, 0, 30);

        Assert.Equal([@"\sqrt[3]{8}"], Read([Sign(0, -6, 32, 22, 62), .. ink.Strokes]));
    }

    [Fact]
    public void RootOfASumAndACoefficientBeforeIt()
    {
        // 2√(x+1): o "2" na altura normal, à esquerda do sinal, é coeficiente.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), -40, 0, 30)
            .Write(ShapeClasses.X, 30, 8, 22)
            .Write(ShapeClasses.Plus, 60, 6, 20)
            .Write(ShapeClasses.Digit(1), 90, 0, 30);

        Assert.Equal([@"2\sqrt{x+1}"], Read([Sign(0, -6, 32, 22, 118), .. ink.Strokes]));
    }

    [Fact]
    public void RootInTheNumeratorOfAFraction()
    {
        // √2 sobre 2: a raiz inteira fica no numerador.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(2), 30, 0, 30)
            .Write(ShapeClasses.HorizontalLine, -4, 9, 70) // o modelo do traço fica no meio da caixa: barra em y ≈ 44
            .Write(ShapeClasses.Digit(2), 18, 56, 30);

        List<Stroke> all = [Sign(0, -6, 32, 22, 62), .. ink.Strokes];
        Assert.Equal([@"\frac{\sqrt{2}}{2}"], Read(all), StringComparer.Ordinal);
    }

    /// <summary>Sinal de raiz num traço só: ponta, descida até <paramref name="bottom"/>, subida até <paramref name="top"/> e traço de cima até <paramref name="end"/>.</summary>
    private static Stroke Sign(double left, double top, double bottom, double rise, double end) =>
        Polyline(0, (left, top + (0.6 * (bottom - top))), (left + 5, top + (0.53 * (bottom - top))), (left + 13, bottom), (left + rise, top), (end, top));

    private static List<Stroke> SignInTwoStrokes(double left, double top, double bottom, double rise, double end) =>
    [
        Polyline(0, (left, top + (0.6 * (bottom - top))), (left + 5, top + (0.53 * (bottom - top))), (left + 13, bottom), (left + rise, top)),
        Polyline(400, (left + rise, top), (end, top)),
    ];

    private static Stroke Polyline(long start, params (double X, double Y)[] corners)
    {
        var points = new List<InkPoint>();
        long time = start;
        for (int i = 1; i < corners.Length; i++)
        {
            for (int k = 0; k < 10; k++)
            {
                double t = k / 10.0;
                points.Add(new InkPoint(
                    corners[i - 1].X + ((corners[i].X - corners[i - 1].X) * t),
                    corners[i - 1].Y + ((corners[i].Y - corners[i - 1].Y) * t),
                    time += 8));
            }
        }

        points.Add(new InkPoint(corners[^1].X, corners[^1].Y, time + 8));
        return Stroke.Create(points, StrokeKind.Formula);
    }

    private static List<string> Read(IEnumerable<Stroke> strokes)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        return [.. Recognizer.Recognize(RegionSnapshot.Capture(document, Everything)).Expressions
            .OrderBy(e => e.InkBounds.Top)
            .Select(e => MathText.Format(e.Root))];
    }
}
