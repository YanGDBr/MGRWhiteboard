using System.Text.Json;

using MGR.Core.Geometry;
using MGR.Recognition.Neural;

namespace MGR.Recognition.Tests.Neural;

public sealed class SymbolFeaturesTests
{
    private const double Tolerance = 1e-6;

    private static readonly JsonSerializerOptions s_jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly GoldenFile s_golden = ReadGoldenFile();

    public static TheoryData<string> GoldenCases => new(s_golden.Cases.Select(testCase => testCase.Name));

    [Theory]
    [MemberData(nameof(GoldenCases))]
    public void MatchesPythonPreprocessing(string caseName)
    {
        GoldenCase testCase = s_golden.Cases.Single(candidate => candidate.Name == caseName);
        InkPoint[][] strokes = [.. testCase.Strokes.Select(stroke =>
            stroke.Select((point, index) => new InkPoint(point[0], point[1], index)).ToArray())];

        int size = s_golden.ImageSize;
        float[] image = SymbolFeatures.Image(strokes);
        Assert.Equal(size * size, image.Length);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float expected = testCase.Image[y][x] - '0';
                Assert.True(image[(y * size) + x] == expected, $"Pixel ({x}, {y}): esperado {expected}.");
            }
        }

        float[] trajectory = SymbolFeatures.Trajectory(strokes);
        Assert.Equal(s_golden.TrajectoryPoints * 5, trajectory.Length);
        AssertNear(testCase.Trajectory.SelectMany(sample => sample), trajectory);
        AssertNear(testCase.Extras, SymbolFeatures.Extras(strokes));
    }

    [Fact]
    public void EmptyStrokesProduceZeroTensors()
    {
        InkPoint[][] strokes = [[], []];

        Assert.All(SymbolFeatures.Image(strokes), value => Assert.Equal(0f, value));
        Assert.All(SymbolFeatures.Trajectory(strokes), value => Assert.Equal(0f, value));
        Assert.All(SymbolFeatures.Extras(strokes), value => Assert.Equal(0f, value));
    }

    [Fact]
    public void GivesTheFirstEqualLengthStrokeTheLeftoverSample()
    {
        InkPoint[][] strokes = [
            [new(0, 0, 0), new(1, 0, 1)],
            [new(0, 1, 2), new(1, 1, 3)],
            [new(0, 2, 4), new(1, 2, 5)]
        ];

        float[] trajectory = SymbolFeatures.Trajectory(strokes);
        IEnumerable<int> starts = Enumerable.Range(0, 64).Where(i => trajectory[(i * 5) + 4] == 1f);

        Assert.Equal([0, 22, 43], starts);
    }

    private static GoldenFile ReadGoldenFile()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Neural", "preprocess-golden.json");
        using FileStream stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<GoldenFile>(stream, s_jsonOptions)
            ?? throw new InvalidDataException("Arquivo de referência do pré-processamento vazio.");
    }

    private static void AssertNear(IEnumerable<double> reference, float[] actual)
    {
        double[] expected = reference.ToArray();
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < actual.Length; i++)
        {
            Assert.True(Math.Abs(actual[i] - expected[i]) <= Tolerance,
                $"Valor {i}: esperado {expected[i]}, obtido {actual[i]}.");
        }
    }

    private sealed record GoldenFile(int ImageSize, int TrajectoryPoints, GoldenCase[] Cases);

    private sealed record GoldenCase(string Name, double[][][] Strokes, string[] Image, double[][] Trajectory, double[] Extras);
}