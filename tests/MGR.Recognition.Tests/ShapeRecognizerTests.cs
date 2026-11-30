using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class ShapeRecognizerTests
{
    private static readonly ShapeRecognizer Recognizer = new(DefaultTemplates.Create());

    private readonly ITestOutputHelper _output;

    public ShapeRecognizerTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void RecognizesUnseenVariationsOfEveryBaseShape()
    {
        var random = new Random(987);
        int total = 0;
        int correct = 0;
        var errors = new List<string>();
        foreach ((string shapeClass, var shape) in DefaultTemplates.BaseShapes())
        {
            for (int i = 0; i < 10; i++)
            {
                ImmutableArray<ShapeCandidate> candidates = Recognizer.Classify(DefaultTemplates.ToInk(DefaultTemplates.Vary(shape, random)));
                total++;
                if (candidates[0].ShapeClass == shapeClass)
                {
                    correct++;
                }
                else
                {
                    errors.Add($"{shapeClass} lido como {candidates[0].ShapeClass}");
                }
            }
        }

        double accuracy = correct / (double)total;
        _output.WriteLine($"Acerto: {accuracy:P1} ({correct}/{total})");
        foreach (IGrouping<string, string> group in errors.GroupBy(e => e))
        {
            _output.WriteLine($"  {group.Key}: {group.Count()}x");
        }

        Assert.True(accuracy >= 0.95, $"Acerto de {accuracy:P1} abaixo de 95%.");
    }

    [Fact]
    public void ReturnsOneCandidatePerClassSortedByDistance()
    {
        ImmutableArray<ShapeCandidate> candidates = Recognizer.Classify(Ink([(0, 0), (100, 100)], [(100, 0), (0, 100)]));

        Assert.Equal(ShapeClasses.X, candidates[0].ShapeClass);
        Assert.Equal(candidates.Length, candidates.Select(c => c.ShapeClass).Distinct().Count());
        Assert.Equal(candidates.OrderBy(c => c.Distance).Select(c => c.ShapeClass), candidates.Select(c => c.ShapeClass));
    }

    [Fact]
    public void IgnoresStrokeOrderAndDirection()
    {
        ImmutableArray<ShapeCandidate> reversed = Recognizer.Classify(Ink([(0, 100), (100, 0)], [(100, 100), (0, 0)]));

        Assert.Equal(ShapeClasses.X, reversed[0].ShapeClass);
    }

    [Fact]
    public void DistinguishesHorizontalLineFromOneByOrientation()
    {
        Assert.Equal(ShapeClasses.HorizontalLine, Recognizer.Classify(Ink([(0, 50), (100, 52)]))[0].ShapeClass);
        Assert.Equal(ShapeClasses.Digit(1), Recognizer.Classify(Ink([(50, 0), (52, 100)]))[0].ShapeClass);
    }

    [Fact]
    public void PersonalTemplateTeachesAnUnusualHandwriting()
    {
        // Um "x" escrito como um laço único, que os exemplos padrão não conhecem.
        IReadOnlyList<IReadOnlyList<InkPoint>> loopX = Ink([(0, 0), (100, 100), (100, 60), (0, 100), (10, 0)]);
        ShapeRecognizer personal = Recognizer.WithTemplates(
            [.. Recognizer.Templates, new ShapeTemplate(ShapeClasses.X, loopX, TemplateSource.Personal)]);

        ShapeCandidate best = personal.Classify(Ink([(2, 0), (98, 100), (100, 62), (0, 98), (12, 2)]))[0];

        Assert.Equal(ShapeClasses.X, best.ShapeClass);
        Assert.True(best.FromPersonalTemplate);
    }

    private static IReadOnlyList<IReadOnlyList<InkPoint>> Ink(params (double X, double Y)[][] strokes)
    {
        long t = 0;
        return
        [
            .. strokes.Select(stroke => (IReadOnlyList<InkPoint>)[.. Densify(stroke).Select(p => new InkPoint(p.X, p.Y, t += 8))]),
        ];
    }

    private static IEnumerable<(double X, double Y)> Densify((double X, double Y)[] stroke)
    {
        for (int i = 1; i < stroke.Length; i++)
        {
            for (int s = 0; s < 10; s++)
            {
                double k = s / 10.0;
                yield return (stroke[i - 1].X + ((stroke[i].X - stroke[i - 1].X) * k), stroke[i - 1].Y + ((stroke[i].Y - stroke[i - 1].Y) * k));
            }
        }

        yield return stroke[^1];
    }
}
