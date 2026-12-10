using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Vírgula decimal, grau, porcentagem e módulo escritos à mão, lidos pelo modelo neural como no app.</summary>
public sealed class SignRecognitionTests
{
    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);
    private static readonly ExpressionRecognizer Recognizer =
        new((ISymbolClassifier?)NeuralShapeClassifier.CreateDefault() ?? new ShapeRecognizer(DefaultTemplates.Create()));

    [Fact]
    public void DecimalComma()
    {
        var ink = new Handwriting();
        double x = Right(ink.Write(ShapeClasses.Digit(3), 0, 0, 30));
        Stroke comma = Polyline(5000, (x + 5, 26), (x + 4, 31), (x + 2, 35));
        ink.Write(ShapeClasses.Digit(5), x + 10, 0, 30);

        Assert.Equal(["3,5"], Read([.. ink.Strokes, comma]));
    }

    [Fact]
    public void Degree()
    {
        var ink = new Handwriting();
        ink.Write(ShapeClasses.Digit(3), 0, 0, 30);
        double x = Right(ink.Write(ShapeClasses.Digit(0), 24, 0, 30));

        Assert.Equal(["30°"], Read([.. ink.Strokes, Circle(5000, x + 7, 4, 4)]));
    }

    [Fact]
    public void PercentWithTheCirclesApartFromTheSlash()
    {
        var ink = new Handwriting();
        ink.Write(ShapeClasses.Digit(2), 0, 0, 30);
        double x = Right(ink.Write(ShapeClasses.Digit(5), 24, 0, 30)) + 8;
        List<Stroke> percent =
        [
            Polyline(5000, (x + 20, 0), (x, 30)),
            Circle(5500, x + 4, 5, 4),
            Circle(6000, x + 17, 25, 4),
        ];

        Assert.Equal(["25%"], Read([.. ink.Strokes, .. percent]));
    }

    [Fact]
    public void AbsoluteValue()
    {
        var ink = new Handwriting()
            .Write(ShapeClasses.X, 10, 12, 20)
            .Write(ShapeClasses.HorizontalLine, 38, 9, 14)
            .Write(ShapeClasses.Digit(2), 60, 4, 28);
        double x = Right(ink);
        List<Stroke> bars = [Polyline(5000, (2, 0), (2, 38)), Polyline(6000, (x + 6, 0), (x + 6, 38))];

        Assert.Equal(["|x−2|"], Read([bars[0], .. ink.Strokes, bars[1]]));
    }

    [Fact]
    public void BarOverALetterIsTheMean()
    {
        Handwriting ink = new Handwriting().Write(ShapeClasses.X, 0, 14, 22);

        Assert.Equal([@"\overline{x}"], Read([Polyline(5000, (0, 4), (22, 4)), .. ink.Strokes]));
    }

    [Fact]
    public void ArrowOverALetterIsAVector()
    {
        // Seta em dois traços: o corpo e a ponta.
        Handwriting ink = new Handwriting().Write(ShapeClasses.X, 0, 14, 22);
        List<Stroke> arrow = [Polyline(5000, (0, 4), (24, 4)), Polyline(5500, (18, -1), (24, 4), (18, 9))];

        Assert.Equal([@"\vec{x}"], Read([.. arrow, .. ink.Strokes]));
    }

    [Fact]
    public void SmallTriangleOverAnArrowIsTheHeatCondition()
    {
        // "2 → 3" com um Δ pequeno em cima da seta (a seta em dois traços: corpo e ponta).
        var ink = new Handwriting();
        ink.Write(ShapeClasses.Digit(2), 0, 0, 30);
        ink.Write(ShapeClasses.Digit(3), 90, 0, 30);
        List<Stroke> arrow = [Polyline(5000, (30, 16), (76, 16)), Polyline(5500, (68, 10), (76, 16), (68, 22))];
        Stroke delta = Polyline(6000, (53, -4), (46, 9), (60, 9), (53, -4));

        Assert.Equal([@"2\xrightarrow{Δ}3"], Read([.. ink.Strokes, .. arrow, delta]));
    }

    [Fact]
    public void MatrixBetweenBrackets()
    {
        // [1 2 / 3 4]: colchetes altos, cada um num traço.
        Handwriting ink = new Handwriting()
            .Write(ShapeClasses.Digit(1), 16, 0, 30).Write(ShapeClasses.Digit(2), 54, 0, 30)
            .Write(ShapeClasses.Digit(3), 16, 48, 30).Write(ShapeClasses.Digit(4), 54, 48, 30);
        List<Stroke> brackets = [Polyline(5000, (10, -6), (2, -6), (2, 84), (10, 84)), Polyline(6000, (80, -6), (88, -6), (88, 84), (80, 84))];

        Assert.Equal([@"\begin{bmatrix}1&2\\3&4\end{bmatrix}"], Read([brackets[0], .. ink.Strokes, brackets[1]]));
    }

    private static double Right(Handwriting ink) => ink.Strokes.Max(s => s.Bounds.Right);

    private static Stroke Circle(long start, double centerX, double centerY, double radius) =>
        Stroke.Create([.. Enumerable.Range(0, 25).Select(i =>
        {
            double angle = 2 * Math.PI * i / 24;
            return new InkPoint(centerX + (radius * Math.Cos(angle)), centerY + (radius * Math.Sin(angle)), start + (i * 8));
        })], StrokeKind.Formula);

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
            .OrderBy(e => e.InkBounds.Left)
            .Select(e => MathText.Format(e.Root))];
    }
}
