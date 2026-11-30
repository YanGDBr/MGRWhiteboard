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

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void ReturnsOneCandidatePerClassSortedByDistance(int maxCandidates)
    {
        PointCloud line = PointCloud.FromStrokes(Ink([(0, 0), (100, 0)]));
        ShapeTemplate[] bestTemplates =
        [
            LineTemplate(ShapeClasses.HorizontalLine, 0),
            LineTemplate("rising", 10),
            LineTemplate("falling", -20),
            LineTemplate("steep", 30, TemplateSource.Personal),
            LineTemplate("steeper", -40),
            LineTemplate(ShapeClasses.Digit(1), 250),
        ];
        ShapeTemplate[] templates =
        [
            bestTemplates[5], LineTemplate("rising", 70), bestTemplates[4],
            LineTemplate(ShapeClasses.HorizontalLine, 60), bestTemplates[2], bestTemplates[0],
            LineTemplate("steep", 50), bestTemplates[3], bestTemplates[1],
        ];

        foreach (IEnumerable<ShapeTemplate> order in new[] { templates.AsEnumerable(), templates.Reverse() })
        {
            var recognizer = new ShapeRecognizer(order);
            ShapeCandidate[] expected = [.. bestTemplates.Take(maxCandidates).Select(t => ExhaustiveCandidate(line, t, recognizer.PersonalWeight))];

            Assert.Equal<ShapeCandidate>(expected, recognizer.Classify(line, maxCandidates));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void PrunedCandidatesAgreeWithExhaustiveSearchInDifferentTemplateOrders(int maxCandidates)
    {
        ShapeTemplate[] templates =
        [
            .. Enumerable.Range(1, 5).Select(i => LineTemplate($"tilted-{i}", i * 0.1)),
            LineTemplate(ShapeClasses.HorizontalLine, 0),
        ];
        IEnumerable<ShapeTemplate>[] orders = [templates, templates.Reverse(), templates.Skip(2).Concat(templates.Take(2))];

        foreach (double rise in new[] { 0.0, -0.07, 0.56 })
        {
            PointCloud line = PointCloud.FromStrokes(Ink([(0, 0), (100, rise)]));
            foreach (IEnumerable<ShapeTemplate> order in orders)
            {
                var recognizer = new ShapeRecognizer(order);
                ShapeCandidate[] expected =
                [
                    .. templates.Select(t => ExhaustiveCandidate(line, t, recognizer.PersonalWeight))
                        .OrderBy(c => c.Distance).Take(maxCandidates),
                ];

                if (rise == 0)
                {
                    Assert.Equal(new ShapeCandidate(ShapeClasses.HorizontalLine, 0, false), expected[0]);
                }

                Assert.Equal<ShapeCandidate>(expected, recognizer.Classify(line, maxCandidates));
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZeroLengthStrokesDoNotChangeALine(bool repeatClickPoint)
    {
        var line = new[] { (0.0, 0.0), (100.0, 0.0) };
        (double, double)[] click = repeatClickPoint ? [(50, 80), (50, 80)] : [(50, 80)];
        ImmutableArray<ShapeCandidate> expected = Recognizer.Classify(Ink(line));

        Assert.Equal<ShapeCandidate>(expected, Recognizer.Classify(Ink(click, line)));
        Assert.Equal<ShapeCandidate>(expected, Recognizer.Classify(Ink(line, click)));
    }

    [Fact]
    public void DrawingsMadeOnlyOfClicksNormalizeToOnePoint()
    {
        var first = new[] { (10.0, 20.0) };
        var second = new[] { (50.0, 80.0) };
        PointCloud expected = PointCloud.FromStrokes(Ink(first));

        Assert.Equal<CloudPoint>(expected.Points, PointCloud.FromStrokes(Ink(first, second)).Points);
        Assert.Equal<CloudPoint>(expected.Points, PointCloud.FromStrokes(Ink(second, first)).Points);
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

    private static ShapeTemplate LineTemplate(string shapeClass, double rise, TemplateSource source = TemplateSource.Default) =>
        new(shapeClass, Ink([(0, 0), (100, rise)]), source);

    private static ShapeCandidate ExhaustiveCandidate(PointCloud cloud, ShapeTemplate template, double personalWeight)
    {
        int count = cloud.Points.Length;
        int step = (int)Math.Sqrt(count);
        double best = double.PositiveInfinity;
        for (int start = 0; start < count; start += step)
        {
            best = Math.Min(best, FullMatch(cloud.Points, template.Cloud.Points, start));
            best = Math.Min(best, FullMatch(template.Cloud.Points, cloud.Points, start));
        }

        bool personal = template.Source == TemplateSource.Personal;
        double distance = best / (count * (count + 1) / 2.0);
        return new ShapeCandidate(template.ShapeClass, distance * (personal ? personalWeight : 1), personal);
    }

    private static double FullMatch(CloudPoint[] from, CloudPoint[] to, int start)
    {
        var matched = new bool[to.Length];
        double sum = 0;
        for (int offset = 0; offset < from.Length; offset++)
        {
            CloudPoint point = from[(start + offset) % from.Length];
            int nearest = -1;
            double best = double.PositiveInfinity;
            for (int i = 0; i < to.Length; i++)
            {
                if (matched[i])
                {
                    continue;
                }

                double dx = point.X - to[i].X;
                double dy = point.Y - to[i].Y;
                double distance = (dx * dx) + (dy * dy);
                if (distance < best)
                {
                    nearest = i;
                    best = distance;
                }
            }

            matched[nearest] = true;
            sum += (from.Length - offset) * best;
        }

        return sum;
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
