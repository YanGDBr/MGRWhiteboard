using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;

namespace MGR.Recognition.Tests;

/// <summary>O que as correções ensinam além do desenho: tamanho (P10) e agrupamento (P9).</summary>
public sealed class PersonalLearningTests
{
    [Fact]
    public void ACorrectedCaseMovesTheThresholdPastTheMistake()
    {
        HandwritingProfile small = HandwritingProfile.Empty.AddCase('V', true, 0.7);
        Assert.True(CaseSizes.Thresholds(small.Cases)['v'] < 0.7);

        double both = CaseSizes.Thresholds(small.AddCase('v', false, 0.5).Cases)['v'];
        Assert.InRange(both, 0.5, 0.7);
        // Um "p" que quase não desce da linha, corrigido para minúscula, passa a valer como minúscula.
        Assert.True(CaseSizes.Thresholds(HandwritingProfile.Empty.AddCase('p', false, CaseSizes.Rise(44, 40, 40)).Cases)['p'] > 0.9);
        Assert.True(CaseSizes.IsCaseOnly("v", "V"));
        Assert.False(CaseSizes.IsCaseOnly("a", "A"));
    }

    [Fact]
    public void SizesAndGroupingSurviveSavingTheProfile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"perfil-{Guid.NewGuid():N}.json");
        try
        {
            HandwritingProfileStore.Save(HandwritingProfile.Empty.AddCase('c', false, 0.6).AddPair([0.1, 0.2], true), path);
            HandwritingProfile loaded = HandwritingProfileStore.Load(path);
            Assert.True(Assert.Single(loaded.Cases) is { Letter: 'c', Upper: false, Ratio: 0.6 });
            PairExample pair = Assert.Single(loaded.Pairs);
            Assert.True(pair.Same);
            Assert.Equal<double>([0.1, 0.2], pair.Features);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SeparatedStrokesStaySeparateNextTimeAndOthersDoNotChange()
    {
        if (NeuralShapeClassifier.CreateDefault() is not { } neural)
        {
            return;
        }

        Stroke[] plus = [Line(0, 20, 40, 20, 0), Line(20, 0, 20, 40, 400)];
        var grouper = new StrokeGrouper(neural);
        Assert.Single(grouper.Group(plus, []));
        double[] features = Assert.Single(grouper.NeighborPairs(plus)).Features;
        HandwritingProfile profile = HandwritingProfile.Empty.AddPair(features, false).AddPair(features, false);
        var personal = new StrokeGrouper(neural, RecognitionOptions.Default with { PersonalPairs = profile.Pairs });

        // O mesmo desenho segue a correção; um "x", que é outro encontro de traços, continua inteiro.
        Assert.Equal(2, personal.Group(plus, []).Count);
        Assert.Single(personal.Group([Line(0, 0, 30, 60, 0), Line(34, 4, 2, 52, 400)], []));
    }

    [Fact]
    public void AStraightUprightStrokeIsAOneAndNotADot()
    {
        if (NeuralShapeClassifier.CreateDefault() is { } neural)
        {
            Assert.Equal("1", Assert.Single(new StrokeGrouper(neural).Group([Line(0, 0, 0, 40, 0)], [])).BestShape);
        }
    }

    private static Stroke Line(double x1, double y1, double x2, double y2, long time) =>
        Stroke.Create([.. Enumerable.Range(0, 21).Select(i => new InkPoint(x1 + ((x2 - x1) * i / 20), y1 + ((y2 - y1) * i / 20), time + (i * 8)))], StrokeKind.Formula);
}
