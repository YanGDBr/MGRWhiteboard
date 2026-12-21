using MGR.Core.Geometry;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

public sealed class HandwritingProfileTests
{
    private static readonly IReadOnlyList<ShapeTemplate> Defaults = DefaultTemplates.Create();

    // Um "x" escrito como um laço único, que os exemplos padrão não conhecem.
    private static readonly (double X, double Y)[] LoopX = [(0, 0), (100, 100), (100, 60), (0, 100), (10, 0)];

    [Fact]
    public void SaveAndLoadKeepTheSamples()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-profile-{Guid.NewGuid():N}.json");
        try
        {
            HandwritingProfile profile = HandwritingProfile.Empty
                .Add(PersonalSample.Create(ShapeClasses.X, Ink(LoopX)))
                .Add(PersonalSample.Create("l", [[new InkPoint(2, 1, 2, 0.15f), new InkPoint(2, 8, 5, 0.9f)]]))
                .Add(PersonalSample.Create(ShapeClasses.Digit(2), Ink([(0, 0), (50, 0), (0, 80), (60, 80)])));

            HandwritingProfileStore.Save(profile, path);
            HandwritingProfile loaded = HandwritingProfileStore.Load(path);

            Assert.Equal(profile.Samples.Select(s => (s.Id, s.ShapeClass)), loaded.Samples.Select(s => (s.Id, s.ShapeClass)));
            Assert.Equal(profile.Samples[0].Strokes[0].Length, loaded.Samples[0].Strokes[0].Length);
            Assert.Equal(0.9f, Assert.Single(loaded.SamplesFor("l")).Strokes[0][1].Pressure);
            Assert.Null(Assert.Single(loaded.SamplesFor(ShapeClasses.X)).Strokes[0][0].Pressure);
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MissingFileIsAnEmptyProfile() =>
        Assert.Empty(HandwritingProfileStore.Load(Path.Combine(Path.GetTempPath(), $"nao-existe-{Guid.NewGuid():N}.json")).Samples);

    [Fact]
    public void PersonalSamplesChangeTheResultComparedToDefaults()
    {
        IReadOnlyList<IReadOnlyList<InkPoint>> newWriting = Ink([(3, 2), (97, 98), (99, 58), (2, 99), (11, 3)]);
        ShapeRecognizer withoutProfile = HandwritingProfile.Empty.CreateRecognizer(Defaults);
        ShapeRecognizer withProfile = HandwritingProfile.Empty
            .Add(PersonalSample.Create(ShapeClasses.X, Ink(LoopX)))
            .CreateRecognizer(Defaults);

        Assert.NotEqual(ShapeClasses.X, withoutProfile.Classify(newWriting)[0].ShapeClass);
        Assert.Equal(ShapeClasses.X, withProfile.Classify(newWriting)[0].ShapeClass);
    }

    [Fact]
    public void TeachingAPlusShapeAsXIsAConflict()
    {
        ShapeRecognizer recognizer = HandwritingProfile.Empty.CreateRecognizer(Defaults);

        SampleCheckResult result = SampleCheck.Check(recognizer, ShapeClasses.X, Ink([(50, 0), (50, 100)], [(0, 50), (100, 50)]));

        Assert.Equal(ShapeClasses.Plus, result.ConflictsWith);
    }

    [Fact]
    public void ClearXHasNoConflict()
    {
        ShapeRecognizer recognizer = HandwritingProfile.Empty.CreateRecognizer(Defaults);

        SampleCheckResult result = SampleCheck.Check(recognizer, ShapeClasses.X, Ink([(0, 0), (100, 100)], [(100, 0), (0, 100)]));

        Assert.Null(result.ConflictsWith);
        Assert.Equal(ShapeClasses.X, result.RecognizedAs);
    }

    [Fact]
    public void NeuralCheckReadsMeaningsAndFlagsAPlusTaughtAsX()
    {
        ISymbolClassifier neural = MGR.Recognition.Neural.NeuralShapeClassifier.CreateDefault()
            ?? throw new InvalidOperationException("O modelo embutido não carregou.");
        IReadOnlyList<IReadOnlyList<InkPoint>> plus = Ink([(50, 0), (50, 100)], [(0, 50), (100, 50)]);

        SampleCheckResult asPlus = SampleCheck.Check(neural, ShapeClasses.Plus, plus);
        SampleCheckResult asX = SampleCheck.Check(neural, ShapeClasses.X, plus);

        Assert.Equal("+", asPlus.RecognizedAs);
        Assert.Null(asPlus.ConflictsWith);
        Assert.Equal("+", asX.ConflictsWith);
    }

    [Fact]
    public void CorrectionsAreKeptUpToTheLimitWithoutTouchingTaughtSamples()
    {
        IReadOnlyList<IReadOnlyList<InkPoint>> four = Ink([(0, 0), (0, 50), (40, 50)], [(30, 20), (30, 80)]);
        HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("4", four));
        for (int i = 0; i < HandwritingProfile.MaxCorrectionsPerShape + 5; i++)
        {
            profile = profile.AddCorrection("4", four);
        }

        Assert.Equal(HandwritingProfile.MaxCorrectionsPerShape, profile.Samples.Count(s => s.Source == SampleSource.Correction));
        Assert.Single(profile.Samples, s => s.Source == SampleSource.Taught);
    }

    [Fact]
    public void SampleSourceSurvivesSaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-profile-{Guid.NewGuid():N}.json");
        try
        {
            IReadOnlyList<IReadOnlyList<InkPoint>> stroke = Ink([(0, 0), (10, 10)]);
            HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("a", stroke)).AddCorrection("4", stroke);

            HandwritingProfileStore.Save(profile, path);
            HandwritingProfile loaded = HandwritingProfileStore.Load(path);

            Assert.Equal([SampleSource.Taught, SampleSource.Correction], loaded.Samples.Select(s => s.Source));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ScribbleReadAsJunkIsNothingRecognized()
    {
        var junkFirst = new FixedClassifier([new ShapeCandidate(ShapeCandidate.Junk, 0.01, false, 0.99), new ShapeCandidate("x", 4.6, false, 0.01)]);

        SampleCheckResult result = SampleCheck.Check(junkFirst, ShapeClasses.X, Ink([(0, 0), (100, 100)]));

        Assert.Null(result.RecognizedAs);
        Assert.Null(result.ConflictsWith);
        Assert.Equal(2, result.Candidates.Length);
    }

    private sealed class FixedClassifier(System.Collections.Immutable.ImmutableArray<ShapeCandidate> candidates) : ISymbolClassifier
    {
        public IReadOnlyList<System.Collections.Immutable.ImmutableArray<ShapeCandidate>> ClassifyBatch(
            IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings) => [.. drawings.Select(_ => candidates)];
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
