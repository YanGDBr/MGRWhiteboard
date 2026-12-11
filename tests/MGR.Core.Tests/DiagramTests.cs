using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Desenhos prontos: todos se montam, os rótulos são fórmulas válidas ou textos que existem na interface.</summary>
public sealed partial class DiagramTests
{
    public static TheoryData<Diagram> AllDiagrams => [.. Enum.GetValues<Diagram>()];

    [Theory]
    [MemberData(nameof(AllDiagrams))]
    public void EveryDiagramBuildsWithValidLabels(Diagram diagram)
    {
        DiagramSketch sketch = Diagrams.Build(diagram, (100, 200), StrokeStyle.Default);

        Assert.NotEmpty(sketch.Items);
        Assert.All(sketch.Items, i => Assert.True(double.IsFinite(i.Bounds.Width) && double.IsFinite(i.Bounds.Height)));
        Assert.All(sketch.Items.Select(i => i.Bounds), b => Assert.True(b.Left >= 100 - 80 && b.Top >= 200 - 80, "o desenho começa perto do canto pedido"));
        Assert.All(sketch.Labels.Where(l => l.IsFormula), l => Assert.True(MathTextParser.TryParse(l.Text, out _, out string? error), $"{l.Text}: {error}"));
        HashSet<string> keys = InterfaceKeys();
        Assert.All(sketch.Labels.Where(l => l.Kind == LabelKind.Key), l => Assert.Contains(l.Text, keys));
        Assert.Contains($"Diagram.{diagram}", keys);
    }

    [Fact]
    public void CartesianPlaneHasTicksAndTheIntervalHasAClosedAndAnOpenEnd()
    {
        DiagramSketch plane = Diagrams.Build(Diagram.CartesianPlane, (0, 0), StrokeStyle.Default);
        Assert.Equal(2, plane.Items.Count(i => i is ShapeItem { Kind: ShapeKind.Arrow }));
        Assert.Equal(20, plane.Items.Count(i => i is ShapeItem { Kind: ShapeKind.Line }));
        Assert.Contains(plane.Labels, l => l.Text == "x");

        DiagramSketch interval = Diagrams.Build(Diagram.Interval, (0, 0), StrokeStyle.Default);
        ShapeItem[] ends = [.. interval.Items.OfType<ShapeItem>().Where(s => s.Kind == ShapeKind.Ellipse)];
        Assert.Equal(2, ends.Length);
        Assert.Contains(ends, e => e.Fill == FillStyle.Solid);
        Assert.Contains(ends, e => e.Fill == FillStyle.None);
    }

    [Fact]
    public void OpenCurveSurvivesTheFileAndRaisesTheFormatVersion()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var curve = new ShapeItem(ItemId.New(), ShapeKind.Curve, [(0, 0), (10, 5), (20, 0), (30, 5)], StrokeStyle.Default);
        history.Execute(DocumentCommands.AddItem(curve));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
        using (var reader = new StreamReader(zip.GetEntry("manifest.json")!.Open()))
        {
            Assert.Equal(5, (int)System.Text.Json.Nodes.JsonNode.Parse(reader.ReadToEnd())!["version"]!);
        }

        stream.Position = 0;
        ShapeItem loaded = Assert.IsType<ShapeItem>(Assert.Single(BoardFile.Read(stream).Items));
        Assert.Equal(ShapeKind.Curve, loaded.Kind);
        Assert.Equal(curve.Points, loaded.Points);
        Assert.Equal(FillStyle.None, loaded.Fill);
    }

    [Fact]
    public void EverySubjectToMarkHasItsText()
    {
        string catalog = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "MGR.App", "MainWindow.Subjects.cs"));
        string[] subjects = [.. SubjectPattern().Matches(catalog[catalog.IndexOf("SubjectCatalog", StringComparison.Ordinal)..]).Select(m => m.Groups[1].Value)];

        Assert.True(subjects.Length >= 30, "o catálogo tem os assuntos das três matérias");
        HashSet<string> keys = InterfaceKeys();
        Assert.All(subjects.Where(s => s is not ("Mathematics" or "Physics" or "Chemistry")), s => Assert.Contains($"Subject.{s}", keys));
    }

    [GeneratedRegex("\"([A-Za-z]+)\"")]
    private static partial Regex SubjectPattern();

    /// <summary>Chaves dos textos da interface, lidas do arquivo de recursos do app.</summary>
    private static HashSet<string> InterfaceKeys()
    {
        string strings = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "MGR.App", "Assets", "Strings.axaml"));
        return [.. KeyPattern().Matches(strings).Select(m => m.Groups[1].Value)];
    }

    /// <summary>Raiz do repositório, a partir do caminho deste arquivo de teste (os testes rodam fora dele).</summary>
    private static string RepositoryRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [GeneratedRegex("x:Key=\"([^\"]+)\"")]
    private static partial Regex KeyPattern();
}
