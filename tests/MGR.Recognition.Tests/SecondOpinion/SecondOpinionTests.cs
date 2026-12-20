using System.Text.Json;

using MGR.Core.Geometry;
using MGR.Recognition.SecondOpinion;

namespace MGR.Recognition.Tests.SecondOpinion;

public sealed class SecondOpinionTests(ITestOutputHelper output)
{
    private static readonly string s_modelFolder = Path.Combine(AppContext.BaseDirectory, "assets", "models", "second-opinion");

    [Fact]
    public void R3FeaturesMatchReference()
    {
        using JsonDocument golden = OpenGolden();
        foreach (JsonElement sample in golden.RootElement.GetProperty("cases").EnumerateArray())
        {
            JsonElement expected = sample.GetProperty("r3");
            float[] features = Ink2LatexFeatures.Create(ReadStrokes(sample));
            Assert.Equal(expected.GetProperty("featureCount").GetInt32() * Ink2LatexFeatures.Channels, features.Length);
            int index = 0;
            foreach (JsonElement row in expected.GetProperty("firstFeatures").EnumerateArray())
            {
                foreach (JsonElement value in row.EnumerateArray())
                {
                    Assert.Equal(value.GetSingle(), features[index++], 1e-4f);
                }
            }
        }
    }

    [Fact]
    public void R3CapsRowsAfterCalculatingFeatures()
    {
        // Os percentis de Y coincidem. A parte curta da trajetória na escala normalizada
        // ainda gera milhões de pontos antes do limite.
        IReadOnlyList<InkPoint> stroke = [.. Enumerable.Repeat(new InkPoint(0, 0, 0), 30), new(1, 0, 1)];
        float[] features = Ink2LatexFeatures.Create([[], stroke, [new InkPoint(0, 0, 2)]]);
        Assert.Equal(Ink2LatexFeatures.MaxPoints * Ink2LatexFeatures.Channels, features.Length);
        Assert.Equal(0.05f, features[2]);
        Assert.Equal(1, features[4]);
        Assert.Equal(0, features[5]);
        Assert.Equal(500000f, features[6], 0.1f);
        Assert.Equal(new float[] { 0, 0, 0, 0, 1, 1, 0, 0 }, features[^Ink2LatexFeatures.Channels..]);
    }

    [Fact]
    public void R3TokensMatchReferenceForBothBeamWidths()
    {
        using Ink2LatexReader? reader = Ink2LatexReader.TryCreate(Path.Combine(s_modelFolder, "ink2latex-r3"));
        if (reader is null)
        {
            return;
        }

        Assert.Equal(SecondOpinionResult.Empty, reader.Read([[]]));
        using JsonDocument golden = OpenGolden();
        foreach (JsonElement sample in golden.RootElement.GetProperty("cases").EnumerateArray())
        {
            JsonElement expected = sample.GetProperty("r3");
            IReadOnlyList<InkPoint>[] strokes = ReadStrokes(sample);
            SecondOpinionResult greedy = reader.Read(strokes);
            SecondOpinionResult beam = reader.Read(strokes, beamWidth: 5);
            Assert.Equal(ReadTokens(expected.GetProperty("beam1")), greedy.Tokens);
            Assert.Equal(ReadTokens(expected.GetProperty("beam5")), beam.Tokens);
            Assert.True(double.IsFinite(greedy.Score) && greedy.Score <= 0);
            Assert.True(double.IsFinite(beam.Score) && beam.Score >= greedy.Score - 1e-8 && beam.Score <= 0);
        }
    }

    [Fact]
    public void GuidedDecoderScoresAProposalOutsideTheBeamWithoutChangingRegularReads()
    {
        using Ink2LatexReader? reader = Ink2LatexReader.TryCreate(Path.Combine(s_modelFolder, "ink2latex-r3"));
        if (reader is null)
        {
            return;
        }

        using JsonDocument golden = OpenGolden();
        var strokes = ReadStrokes(golden.RootElement.GetProperty("cases")[0]);
        var root = LatexReading.TryParse("123456")!;
        var proposal = new RecognizedExpression(ExpressionStatus.Uncertain, root, [], Bounds.Empty);
        Assert.NotEmpty(reader.TokensFor(root));
        var results = reader.ReadGuided(strokes, proposal);
        var forced = Assert.Single(results, r => r.Latex == "123456");
        Assert.True(double.IsFinite(forced.Score) && forced.Score < 0);
        Assert.DoesNotContain(reader.ReadAll(strokes, 5), r => r.Latex == "123456");
    }

    [Fact]
    public void Screen2TexImageShapeAndLatexMatchReference()
    {
        using Screen2TexReader? reader = Screen2TexReader.TryCreate(Path.Combine(s_modelFolder, "screen2tex"));
        if (reader is null)
        {
            return;
        }

        Assert.Equal(SecondOpinionResult.Empty, reader.Read([[]]));
        using JsonDocument golden = OpenGolden();
        var mismatches = new List<string>();
        foreach (JsonElement sample in golden.RootElement.GetProperty("cases").EnumerateArray())
        {
            JsonElement expected = sample.GetProperty("s2t");
            IReadOnlyList<InkPoint>[] strokes = ReadStrokes(sample);
            Screen2TexImage? image = Screen2TexImage.Create(strokes);
            Assert.NotNull(image);
            JsonElement shape = expected.GetProperty("imageShape");
            Assert.Equal(0, image.Height % 16);
            Assert.Equal(0, image.Width % 16);
            Assert.InRange(image.Height - shape[2].GetInt32(), -16, 16);
            Assert.InRange(image.Width - shape[3].GetInt32(), -16, 16);
            Assert.Equal(image.Height * image.Width, image.Pixels.Length);

            SecondOpinionResult seen = reader.Read(strokes);
            Assert.True(double.IsFinite(seen.Score) && seen.Score <= 0);
            string latex = expected.GetProperty("latex").GetString()!;
            if (!string.Equals(latex, seen.Latex, StringComparison.Ordinal))
            {
                mismatches.Add($"Esperado '{latex}', obtido '{seen.Latex}'");
            }
        }

        output.WriteLine(mismatches.Count == 0
            ? "Todos os LaTeX coincidiram com a referência."
            : $"Divergências do screen2tex: {string.Join(" | ", mismatches)}");
        Assert.True(mismatches.Count <= 1, string.Join(Environment.NewLine, mismatches));
    }

    [Fact]
    public void MissingModelsReturnNullAndEmptyStrokesNeedNoImage()
    {
        string missing = Path.Combine(s_modelFolder, "missing");
        Assert.Null(Ink2LatexReader.TryCreate(missing));
        Assert.Null(Screen2TexReader.TryCreate(missing));
        Assert.Empty(Ink2LatexFeatures.Create([[]]));
        Assert.Null(Screen2TexImage.Create([[]]));
    }

    [Fact]
    public void LatexJoinsControlWordsAndUtf8Tokens()
    {
        Assert.Equal(@"F=m\cdot g", SecondOpinionModel.JoinLatex(["F", "=", "m", @"\cdot", "g"]));
        Assert.Equal(@"\alpha é Ω", SecondOpinionModel.JoinLatex(
            [@"\alpha", "<0xC3>", "<0xA9>", "<sp>", "<0xCE>", "<0xA9>"], decodeBytes: true));
        Assert.Equal(@"\\abc", SecondOpinionModel.JoinLatex([@"\\", "a", "b", "c"]));
    }

    private static JsonDocument OpenGolden() => JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Neural", "second-opinion-golden.json")));

    private static string[] ReadTokens(JsonElement sequence) =>
        [.. sequence.EnumerateArray().Select(token => token.GetString()!)];

    private static IReadOnlyList<InkPoint>[] ReadStrokes(JsonElement sample) =>
        [.. sample.GetProperty("strokes").EnumerateArray().Select(ReadStroke)];

    private static InkPoint[] ReadStroke(JsonElement stroke) =>
        [.. stroke.EnumerateArray().Select(point => new InkPoint(point[0].GetDouble(), point[1].GetDouble(), 0))];
}
