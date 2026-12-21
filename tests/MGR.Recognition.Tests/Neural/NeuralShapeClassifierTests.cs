using System.Collections.Immutable;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests.Neural;

public sealed class NeuralShapeClassifierTests
{
    // Modelo sintético dos testes: classes "x", "×", "→" e lixo; o vetor é o próprio logit normalizado.
    private static readonly NeuralSymbolClassifier s_tiny = new(
        Path.Combine(AppContext.BaseDirectory, "Neural", "tiny-symbol-classifier.onnx"),
        Path.Combine(AppContext.BaseDirectory, "Neural", "tiny-symbol-classifier.json"));

    private static readonly IReadOnlyList<IReadOnlyList<InkPoint>> s_horizontal = [Line(0, 5, 40, 5)];
    private static readonly IReadOnlyList<IReadOnlyList<InkPoint>> s_vertical = [Line(3, 0, 3, 40)];

    [Fact]
    public void DrawnTimesIsMergedIntoTheVariableX()
    {
        var classifier = new NeuralShapeClassifier(s_tiny);

        ImmutableArray<ShapeCandidate> candidates = classifier.ClassifyBatch([s_horizontal])[0];
        IReadOnlyList<SymbolProbability> raw = s_tiny.Classify([new SymbolInput(s_horizontal)])[0].Probabilities;

        Assert.DoesNotContain(candidates, c => c.ShapeClass == "×");
        double expected = raw.Where(p => p.Label is "x" or "×").Sum(p => p.Probability);
        Assert.Equal(expected, candidates.Single(c => c.ShapeClass == "x").Probability, 9);
        Assert.Contains(candidates, c => c.IsJunk);
    }

    [Fact]
    public void CandidatesAreSortedProbabilitiesThatSumToOne()
    {
        var classifier = new NeuralShapeClassifier(s_tiny);

        ImmutableArray<ShapeCandidate> candidates = classifier.ClassifyBatch([s_vertical])[0];

        Assert.Equal(1.0, candidates.Sum(c => c.Probability), 9);
        Assert.Equal(candidates.OrderByDescending(c => c.Probability), candidates);
        Assert.All(candidates, c => Assert.Equal(-Math.Log(c.Probability), c.Distance, 9));
        Assert.All(candidates, c => Assert.False(c.FromPersonalTemplate));
    }

    // O modelo sintético não informa a escala; com 100, um exemplo idêntico supera as leituras dele.
    private static readonly PersonalizationOptions s_strong = new() { Scale = 100 };

    [Fact]
    public void PersonalSampleTeachesALabelTheModelDoesNotKnow()
    {
        HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("7", s_vertical));
        NeuralShapeClassifier classifier = new NeuralShapeClassifier(s_tiny, s_strong).WithProfile(profile);

        ShapeCandidate best = classifier.ClassifyBatch([s_vertical])[0][0];

        Assert.Equal(1, classifier.PrototypeCount);
        Assert.Equal("7", best.ShapeClass);
        Assert.True(best.FromPersonalTemplate);
        Assert.True(best.Probability > 0.6);
    }

    [Fact]
    public void PersonalSampleLosesWhenItIsLessSimilarThanTheModelPrototypes()
    {
        // Com bônus −1 a semelhança pessoal fica ≤ 0: o exemplo não supera nenhuma leitura do modelo.
        var weak = new PersonalizationOptions { Scale = 100, Bonus = -1 };
        HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("7", s_vertical));
        NeuralShapeClassifier classifier = new NeuralShapeClassifier(s_tiny, weak).WithProfile(profile);
        NeuralShapeClassifier plain = new(s_tiny, weak);

        ImmutableArray<ShapeCandidate> different = classifier.ClassifyBatch([s_horizontal])[0];
        ImmutableArray<ShapeCandidate> withoutProfile = plain.ClassifyBatch([s_horizontal])[0];

        Assert.NotEqual("7", different[0].ShapeClass);
        Assert.Equal(withoutProfile[0].ShapeClass, different[0].ShapeClass);
        Assert.Equal(withoutProfile[0].Probability, different[0].Probability, 3);
    }

    [Fact]
    public void OnlyTheClosestSampleOfASymbolCounts()
    {
        HandwritingProfile one = HandwritingProfile.Empty.Add(PersonalSample.Create("7", s_vertical));
        HandwritingProfile two = one.Add(PersonalSample.Create("7", s_horizontal));

        double withOne = new NeuralShapeClassifier(s_tiny, s_strong).WithProfile(one).ClassifyBatch([s_vertical])[0][0].Probability;
        double withTwo = new NeuralShapeClassifier(s_tiny, s_strong).WithProfile(two).ClassifyBatch([s_vertical])[0][0].Probability;

        Assert.Equal(withOne, withTwo, 9);
    }

    [Fact]
    public void DrawingWithoutPointsHasNoReading()
    {
        var classifier = new NeuralShapeClassifier(s_tiny);

        IReadOnlyList<ImmutableArray<ShapeCandidate>> results = classifier.ClassifyBatch([[], [[]], s_vertical]);

        Assert.Empty(results[0]);
        Assert.Empty(results[1]);
        Assert.NotEmpty(results[2]);
    }

    [Fact]
    public void CorruptModelLoadsAsNullSoTheAppUsesQ()
    {
        using var model = new MemoryStream([1, 2, 3, 4, 5]);
        using FileStream metadata = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Neural", "tiny-symbol-classifier.json"));

        Assert.Null(NeuralShapeClassifier.TryLoad(model, metadata));
    }

    [Fact]
    public void InvalidOptionsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new NeuralShapeClassifier(s_tiny, new PersonalizationOptions { Bonus = double.NaN }));
        Assert.Throws<ArgumentException>(() => new NeuralShapeClassifier(s_tiny, new PersonalizationOptions { RareSymbolWeight = 0 }));
        Assert.Throws<ArgumentException>(() => new NeuralShapeClassifier(s_tiny, new PersonalizationOptions { RareSymbolWeight = 1.5 }));
    }

    [Fact]
    public void EveryVocabularySymbolIsALabelOfTheBundledModel()
    {
        // Os rótulos do app vêm dos metadados do modelo (as gregas novas trocaram o LaTeX pelo símbolo).
        using Stream metadata = typeof(NeuralShapeClassifier).Assembly.GetManifestResourceStream("MGR.Recognition.symbol-classifier.json")!;
        using var json = System.Text.Json.JsonDocument.Parse(metadata);
        HashSet<string> labels = [.. json.RootElement.GetProperty("classes").EnumerateArray()
            .Select(c => NeuralShapeClassifier.Canonical(c.GetProperty("label").GetString()!))];

        Assert.All(NeuralShapeClassifier.Vocabulary, v => Assert.Contains(v, labels));
        Assert.Subset(NeuralShapeClassifier.Vocabulary.ToHashSet(), NeuralShapeClassifier.RareSymbols.ToHashSet());
    }

    [Fact]
    public void EmptyProfileRemovesPersonalSamples()
    {
        HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("7", s_vertical));
        NeuralShapeClassifier classifier = new NeuralShapeClassifier(s_tiny).WithProfile(profile).WithProfile(HandwritingProfile.Empty);

        Assert.Equal(0, classifier.PrototypeCount);
    }

    [Theory]
    [InlineData(ShapeClasses.Plus, "+")]
    [InlineData(ShapeClasses.HorizontalLine, "−")]
    [InlineData(ShapeClasses.EqualsSign, "=")]
    [InlineData(ShapeClasses.X, "x")]
    [InlineData("7", "7")]
    [InlineData("a", "a")]
    [InlineData("O", "O")]
    [InlineData("C", "C")]
    [InlineData("V", "V")]
    [InlineData(@"\triangle", "Δ")]
    public void ProfileShapesBecomeMeanings(string shapeClass, string label) =>
        Assert.Equal(label, NeuralShapeClassifier.LabelOf(shapeClass));

    [Theory]
    [InlineData("l", "1")]
    [InlineData("I", "1")]
    [InlineData("o", "0")]
    [InlineData("O", "0")]
    public void TaughtLettersHaveTheirOwnReadingWithoutChangingTheDefault(string letter, string digit)
    {
        Assert.Equal(digit, NeuralShapeClassifier.Canonical(letter));
        var model = NeuralShapeClassifier.CreateDefault()!;
        IReadOnlyList<IReadOnlyList<InkPoint>> drawing = digit == "0" ? [Ellipse(20, 30, 14, 26)] : s_vertical;
        var profile = HandwritingProfile.Empty.Add(PersonalSample.Create(letter, drawing));
        var personal = model.WithProfile(profile);
        var readings = personal.ClassifyBatch([drawing])[0];
        Assert.Contains(readings, c => c.ShapeClass == letter && c.FromPersonalTemplate);
        Assert.Contains(readings, c => c.ShapeClass == digit && !c.FromPersonalTemplate);
        Assert.DoesNotContain(model.ClassifyBatch([drawing])[0], c => c.ShapeClass == letter);
    }

    [Fact]
    public void BundledModelReadsAPlusAndAZero()
    {
        NeuralShapeClassifier classifier = NeuralShapeClassifier.CreateDefault()
            ?? throw new InvalidOperationException("O modelo embutido não carregou.");
        IReadOnlyList<IReadOnlyList<InkPoint>> plus = [Line(0, 20, 40, 20), Line(20, 0, 20, 40)];
        IReadOnlyList<IReadOnlyList<InkPoint>> zero = [Ellipse(20, 30, 14, 26)];

        IReadOnlyList<ImmutableArray<ShapeCandidate>> results = classifier.ClassifyBatch([plus, zero]);

        Assert.Equal("+", results[0][0].ShapeClass);
        Assert.Equal("0", results[1][0].ShapeClass);
    }

    [Fact]
    public void BundledModelReadsTaughtIntegralWithoutTakingSimilarShapes()
    {
        static InkPoint[] Trace(params (double X, double Y)[] points) =>
            [.. points.Select((p, i) => new InkPoint(p.X, p.Y, i * 10))];

        InkPoint[] integral = Trace((40, 10), (38, 4), (34, 1), (29, 2), (26, 8), (24, 20),
            (16, 80), (14, 92), (11, 98), (6, 99), (2, 96), (0, 90));
        InkPoint[] s = Trace((30, 6), (20, 0), (8, 1), (1, 8), (2, 15), (10, 21),
            (24, 27), (30, 34), (29, 42), (21, 49), (8, 50), (0, 44));
        InkPoint[] left = Trace((15, 0), (6, 12), (1, 24), (0, 36), (3, 50), (8, 62), (15, 70));
        InkPoint[] right = [.. left.Select(p => p with { X = -p.X })];
        InkPoint[] stem = [.. integral[..6], new InkPoint(16, 85, 60)];
        // Sem ensinar, a integral nem aparece: ligada para todos, o "s" da pessoa virava "∫".
        Assert.DoesNotContain(NeuralShapeClassifier.CreateDefault()!.ClassifyBatch([[integral]])[0], c => c.ShapeClass == "∫");

        // Ensinada (com um desenho parecido, um pouco mais largo), o app lê a integral e não a confunde com os parecidos.
        InkPoint[] taught = [.. integral.Select(p => p with { X = p.X * 1.2 })];
        HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("∫", [taught]));
        NeuralShapeClassifier classifier = NeuralShapeClassifier.CreateDefault()!.WithProfile(profile);
        var results = classifier.ClassifyBatch([
            [integral], [s], [left], [right], [stem, Line(10, 34, 36, 34, 100)],
            [Line(0, 0, 0, 60)], [Trace((0, 14), (12, 0), (12, 55))],
        ]);

        Assert.Equal("∫", results[0][0].ShapeClass);
        Assert.All(results.Skip(1), readings => Assert.NotEqual("∫", readings[0].ShapeClass));
    }

    [Fact]
    public void NewGreekLettersAreReadOnlyAfterBeingTaught()
    {
        // Ω desenhado à mão: arco aberto embaixo com os dois pés.
        IReadOnlyList<InkPoint> omega =
        [
            .. Line(0, 70, 18, 70),
            .. Enumerable.Range(0, 30).Select(i =>
            {
                double angle = (115 + (310.0 * i / 29)) * Math.PI / 180;
                return new InkPoint(30 + (22 * Math.Cos(angle)), 40 + (30 * Math.Sin(angle)), 200 + (i * 10));
            }),
            .. Line(42, 70, 60, 70, 600),
        ];

        // Sem ensinar, o Ω nem aparece entre as leituras.
        NeuralShapeClassifier untaught = NeuralShapeClassifier.CreateDefault()!;
        Assert.DoesNotContain(untaught.ClassifyBatch([[omega]])[0], c => c.ShapeClass == "Ω");

        // Ensinado (aqui com um traço bem diferente, para o termo do modelo decidir), o modelo o lê; com o peso
        // das letras raras, com menos certeza.
        HandwritingProfile profile = HandwritingProfile.Empty.Add(PersonalSample.Create("Ω", s_vertical));
        NeuralShapeClassifier full = NeuralShapeClassifier.CreateDefault(new PersonalizationOptions { RareSymbolWeight = 1 })!.WithProfile(profile);
        NeuralShapeClassifier weighted = NeuralShapeClassifier.CreateDefault()!.WithProfile(profile);

        ImmutableArray<ShapeCandidate> fromFull = full.ClassifyBatch([[omega]])[0];
        ImmutableArray<ShapeCandidate> fromWeighted = weighted.ClassifyBatch([[omega]])[0];

        Assert.Equal("Ω", fromFull[0].ShapeClass);
        Assert.False(fromFull[0].FromPersonalTemplate);
        Assert.True(fromWeighted.First(c => c.ShapeClass == "Ω").Probability < fromFull[0].Probability);
    }

    [Fact]
    public void BundledModelKeepsCrossingStrokesTogether()
    {
        NeuralShapeClassifier classifier = NeuralShapeClassifier.CreateDefault()
            ?? throw new InvalidOperationException("O modelo embutido não carregou.");
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        history.Execute(DocumentCommands.AddStroke(Stroke.Create(Line(0, 20, 40, 20, start: 0), StrokeKind.Formula)));
        history.Execute(DocumentCommands.AddStroke(Stroke.Create(Line(20, 0, 20, 40, start: 500), StrokeKind.Formula)));

        RegionRecognition result = new ExpressionRecognizer(classifier)
            .Recognize(RegionSnapshot.Capture(document, new Bounds(-1000, -1000, 1000, 1000)));

        RecognizedExpression expression = Assert.Single(result.Expressions);
        Assert.Single(expression.Symbols);
        Assert.Equal("+", MathText.Format(expression.Root));
    }

    private static IReadOnlyList<InkPoint> Line(double x1, double y1, double x2, double y2, long start = 0) =>
        [.. Enumerable.Range(0, 20).Select(i => new InkPoint(x1 + ((x2 - x1) * i / 19.0), y1 + ((y2 - y1) * i / 19.0), start + (i * 10)))];

    private static IReadOnlyList<InkPoint> Ellipse(double cx, double cy, double rx, double ry) =>
        [.. Enumerable.Range(0, 40).Select(i =>
        {
            double angle = -Math.PI / 2 - (2 * Math.PI * i / 39.0);
            return new InkPoint(cx + (rx * Math.Cos(angle)), cy + (ry * Math.Sin(angle)), i * 10);
        })];
}
