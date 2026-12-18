using System.Text.Json;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;

namespace MGR.Recognition.Tests.Neural;

/// <summary>O modelo de grupo no C# dá as mesmas notas do treino em Python, em qualquer tamanho de letra.</summary>
public sealed class GroupModelTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(0.1)]
    [InlineData(10)]
    public void CostsMatchThePythonTraining(double scale)
    {
        GroupModel model = GroupModel.Default!;
        Assert.NotNull(model);
        using JsonDocument golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Neural", "group-model-golden.json")));
        Stroke[] strokes = [.. golden.RootElement.GetProperty("strokes").EnumerateArray().Select(s => new Stroke(StrokeId.New(),
            [.. s.EnumerateArray().Select(p => new InkPoint(p[0].GetDouble() * scale, p[1].GetDouble() * scale, (long)p[2].GetDouble()))], StrokeStyle.Default, StrokeKind.Formula))];
        JsonElement[] groups = [.. golden.RootElement.GetProperty("groups").EnumerateArray()];
        int[][] members = [.. groups.Select(g => g.GetProperty("members").EnumerateArray().Select(i => i.GetInt32()).ToArray())];

        var region = new GroupRegion(strokes);
        double[] costs = model.Costs(region, members);

        for (int i = 0; i < groups.Length; i++)
        {
            var image = new float[GroupModel.Channels * GroupModel.Size * GroupModel.Size];
            var scalars = new float[GroupModel.Scalars];
            region.Write(members[i], image, scalars);
            double[] expected = [.. groups[i].GetProperty("scalars").EnumerateArray().Select(v => v.GetDouble())];
            Assert.All(expected.Zip(scalars), p => Assert.Equal(p.First, p.Second, 0.001));
            Assert.Equal(groups[i].GetProperty("cost").GetDouble(), costs[i], 0.02);
        }
    }
}
