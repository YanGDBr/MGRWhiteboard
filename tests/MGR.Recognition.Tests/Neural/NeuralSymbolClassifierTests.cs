using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

using MGR.Recognition.Neural;
using Xunit;

namespace MGR.Recognition.Tests.Neural;

public sealed class NeuralSymbolClassifierTests(ITestOutputHelper output)
{
    private const string ModelFile = "tiny-symbol-classifier.onnx";
    private const string MetadataFile = "tiny-symbol-classifier.json";

    private static readonly string s_fixtureDirectory = CopyFixtureToOutput();

    private static SymbolInput Empty => new([]);
    private static SymbolInput Dot => new([[new(7, 7, 0)]]);
    private static SymbolInput Horizontal => new([[new(0, 5, 0), new(40, 5, 1)]]);
    private static SymbolInput Vertical => new([[new(3, 0, 0), new(3, 40, 1)]]);

    [Fact]
    public void ReturnsCalibratedProbabilitiesAndNormalizedEmbeddingsInBatchOrder()
    {
        using var classifier = OpenClassifier();

        IReadOnlyList<SymbolClassification> results = classifier.Classify([Empty, Dot, Horizontal, Vertical]);

        Assert.Equal(4, results.Count);
        AssertClassification(results[0], [0, 0, 0, -2], [0, 1, 2, 3]);
        AssertClassification(results[1], [1, 2, 2, -2], [1, 2, 0, 3]);
        AssertClassification(results[2], [21, 2, 0, -2], [0, 1, 2, 3]);
        AssertClassification(results[3], [21, 2, 4, -2], [0, 2, 1, 3]);
        SymbolProbability multiplication = results[1].Probabilities[0];
        Assert.Equal("×", multiplication.Label);
        Assert.Equal(@"\times", multiplication.Latex);
        Assert.False(multiplication.IsJunk);
        Assert.True(results[1].Probabilities[^1].IsJunk);
    }

    [Fact]
    public void MasksByMeaningBeforeSoftmaxAndAlwaysIncludesJunk()
    {
        using var classifier = OpenClassifier();
        var allowed = new HashSet<string>(StringComparer.Ordinal) { "→", @"\times" };

        SymbolClassification result = Assert.Single(classifier.Classify([Vertical], allowed));

        AssertClassification(result, [21, 2, 4, -2], [2, 3]);
        Assert.Equal("→", result.Probabilities[0].Label);
        Assert.Equal(@"\to", result.Probabilities[0].Latex);

        SymbolClassification onlyJunk = Assert.Single(classifier.Classify([Vertical], new HashSet<string>()));
        Assert.Equal(new SymbolProbability(3, "junk", "", true, 1.0), Assert.Single(onlyJunk.Probabilities));
        Assert.Equal(result.Embedding, onlyJunk.Embedding);
    }

    [Fact]
    public void SupportsBytesAndStreamsAndLeavesStreamsOpen()
    {
        byte[] model = File.ReadAllBytes(Path.Combine(s_fixtureDirectory, ModelFile));
        byte[] metadata = File.ReadAllBytes(Path.Combine(s_fixtureDirectory, MetadataFile));
        using var fromBytes = new NeuralSymbolClassifier(model, metadata);
        using var modelStream = new MemoryStream([0, .. model]) { Position = 1 };
        using var metadataStream = new MemoryStream([0, .. metadata]) { Position = 1 };
        using var fromStreams = new NeuralSymbolClassifier(modelStream, metadataStream);

        Assert.True(modelStream.CanRead);
        Assert.True(metadataStream.CanRead);
        SymbolClassification bytesResult = Assert.Single(fromBytes.Classify([Dot]));
        SymbolClassification streamResult = Assert.Single(fromStreams.Classify([Dot]));
        Assert.Equal(bytesResult.Probabilities, streamResult.Probabilities);
        Assert.Equal(bytesResult.Embedding, streamResult.Embedding);
        Assert.Empty(fromStreams.Classify([]));
    }

    [Fact]
    public void RejectsMetadataWithADifferentNumberOfClasses()
    {
        byte[] model = File.ReadAllBytes(Path.Combine(s_fixtureDirectory, ModelFile));
        JsonNode metadata = JsonNode.Parse(File.ReadAllText(Path.Combine(s_fixtureDirectory, MetadataFile)))!;
        metadata["classes"]!.AsArray().Add(new JsonObject { ["latex"] = "2", ["label"] = "2" });

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
        {
            using var classifier = new NeuralSymbolClassifier(model, Encoding.UTF8.GetBytes(metadata.ToJsonString()));
        });
        Assert.Contains("logits", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AllowsConcurrentBatchesOnTheSameSession()
    {
        using var classifier = OpenClassifier();

        Parallel.For(0, 12, i =>
        {
            if (i % 2 == 0)
            {
                AssertClassification(Assert.Single(classifier.Classify([Horizontal])), [21, 2, 0, -2], [0, 1, 2, 3]);
            }
            else
            {
                AssertClassification(Assert.Single(classifier.Classify([Dot])), [1, 2, 2, -2], [1, 2, 0, 3]);
            }
        });
    }

    [Fact]
    public void DisposedClassifierRejectsNewBatches()
    {
        using var classifier = OpenClassifier();
        classifier.Dispose();

        Assert.Throws<ObjectDisposedException>(() => classifier.Classify([Dot]));
    }

    [Fact]
    public void ClassifiesBatchOfFifty()
    {
        using var classifier = OpenClassifier();
        SymbolInput[] symbols = [Dot, Horizontal, Vertical];
        SymbolInput[] batch = [.. Enumerable.Range(0, 50).Select(i => symbols[i % symbols.Length])];
        for (int i = 0; i < 5; i++)
        {
            classifier.Classify(batch);
        }

        var samples = new double[21];
        for (int i = 0; i < samples.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            IReadOnlyList<SymbolClassification> results = classifier.Classify(batch);
            samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.Equal(batch.Length, results.Count);
        }
        Array.Sort(samples);
        output.WriteLine($"Classify(50): mediana de {samples[samples.Length / 2]:F3} ms em {samples.Length} execuções após aquecimento.");
    }

    private static void AssertClassification(SymbolClassification result, double[] logits, int[] orderedClasses)
    {
        Assert.Equal(orderedClasses, result.Probabilities.Select(candidate => candidate.ClassIndex));
        double sum = orderedClasses.Sum(index => Math.Exp(logits[index] / 2.0));
        foreach (SymbolProbability candidate in result.Probabilities)
        {
            Assert.Equal(Math.Exp(logits[candidate.ClassIndex] / 2.0) / sum, candidate.Probability, 12);
        }

        Assert.Equal(128, result.Embedding.Count);
        double norm = Math.Sqrt(logits.Sum(value => value * value));
        for (int i = 0; i < logits.Length; i++)
        {
            Assert.InRange(Math.Abs(result.Embedding[i] - (logits[i] / norm)), 0, 1e-6);
        }
        Assert.All(result.Embedding.Skip(logits.Length), value => Assert.Equal(0f, value));
    }

    private static NeuralSymbolClassifier OpenClassifier() => new(
        Path.Combine(s_fixtureDirectory, ModelFile), Path.Combine(s_fixtureDirectory, MetadataFile));

    private static string CopyFixtureToOutput([CallerFilePath] string testSource = "")
    {
        // A lista de arquivos copiados pelo projeto só inclui o golden de pré-processamento.
        string destination = Path.Combine(AppContext.BaseDirectory, "Neural");
        string source = Path.GetDirectoryName(testSource)!;
        if (Directory.Exists(source) && !string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(destination);
            File.Copy(Path.Combine(source, ModelFile), Path.Combine(destination, ModelFile), overwrite: true);
            File.Copy(Path.Combine(source, MetadataFile), Path.Combine(destination, MetadataFile), overwrite: true);
        }
        return destination;
    }
}