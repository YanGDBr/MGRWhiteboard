using System.IO.Compression;
using System.Text;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Persistence;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

public sealed class BoardFileTests
{
    [Fact]
    public void RoundTripKeepsStrokesDecisionsAndExpressionTrees()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke x1 = Line(0, 0, 10, 10);
        Stroke x2 = Line(0, 10, 10, 0);
        Stroke two = Line(12, -8, 16, -4);
        Stroke bar = Line(30, 5, 50, 5);
        Stroke one = Line(40, -5, 40, 2);
        Stroke four = Line(38, 8, 42, 14);
        Stroke free = Line(100, 100, 150, 120, StrokeKind.Free).WithStyle(new StrokeStyle(0xFFE8A33D, 4));
        Stroke kept = Line(200, 0, 210, 10);
        foreach (Stroke s in new[] { x1, x2, two, bar, one, four, free, kept })
        {
            history.Execute(DocumentCommands.AddStroke(s));
        }

        history.Execute(DocumentCommands.ChooseReading(document, [x1.Id, x2.Id], "x"));
        history.Execute(DocumentCommands.Decide(document, [new SymbolDecision([kept.Id], SymbolDecisionKind.KeepInk)], "Manter"));
        var root = new RowNode(
        [
            new ScriptNode(
                new SymbolNode("x", SymbolRole.Identifier, [x1.Id, x2.Id]),
                new SymbolNode("2", SymbolRole.Digit, [two.Id]),
                null),
            new FractionNode(
                new SymbolNode("1", SymbolRole.Digit, [one.Id]),
                new SymbolNode("4", SymbolRole.Digit, [four.Id]),
                [bar.Id]),
        ]);
        history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, -8, 50, 14))]));

        BoardDocument loaded = RoundTrip(document);

        Assert.Equal(document.Strokes.Select(s => (s.Id, s.Version, s.Kind, s.Style, s.Points.Length)),
            loaded.Strokes.Select(s => (s.Id, s.Version, s.Kind, s.Style, s.Points.Length)));
        Assert.Equal(document.Decisions.Select(d => (d.Id, d.Kind, d.Label)).Order(), loaded.Decisions.Select(d => (d.Id, d.Kind, d.Label)).Order());
        ConvertedExpression original = Assert.Single(document.Expressions);
        ConvertedExpression restored = Assert.Single(loaded.Expressions);
        Assert.Equal(original.Id, restored.Id);
        Assert.Equal(MathText.Format(original.Root), MathText.Format(restored.Root));
        Assert.Equal(original.InkBounds, restored.InkBounds);
        Assert.Same(restored, loaded.ExpressionFor(two.Id));
        Assert.Equal(SymbolDecisionKind.KeepInk, loaded.DecisionFor(kept.Id)?.Kind);
    }

    [Fact]
    public void BoardPreservesMeasuredPressureAlongsideMouseInput()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var pen = Stroke.Create([new(10, 20, 1, 0.1f), new(20, 25, 2, 0.95f)], StrokeKind.Formula);
        var mouse = Line(0, 0, 10, 10);
        history.Execute(DocumentCommands.AddStroke(pen));
        history.Execute(DocumentCommands.AddStroke(mouse));
        var restored = RoundTrip(document);
        Assert.Equal(pen.Points.ToArray(), restored.FindStroke(pen.Id)!.Points.ToArray());
        Assert.All(restored.FindStroke(mouse.Id)!.Points, p => Assert.Null(p.Pressure));
    }

    [Fact]
    public void EmptyBoardRoundTrips() => Assert.Empty(RoundTrip(new BoardDocument()).Strokes);

    [Fact]
    public void SaveIsAtomicAndLeavesNoTemporaryFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-board-{Guid.NewGuid():N}{BoardFile.Extension}");
        try
        {
            var document = new BoardDocument();
            new CommandHistory(document).Execute(DocumentCommands.AddStroke(Line(0, 0, 5, 5)));

            BoardFile.Save(document, path);
            BoardFile.Save(document, path);

            Assert.False(File.Exists(path + ".tmp"));
            Assert.Single(BoardFile.Load(path).Strokes);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NewerFormatIsRejectedWithAClearError()
    {
        using MemoryStream stream = Zip(("manifest.json", """{"format":"mgrwb","version":99}"""), ("board.json", """{"strokes":[],"decisions":[],"expressions":[]}"""));

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => BoardFile.Read(stream));

        Assert.Contains("versão mais nova", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"strokes":[{"id":"nao-e-guid"}],"decisions":[],"expressions":[]}""")]
    [InlineData("""{"strokes":[],"decisions":[],"expressions":[{"id":"6f2d0c1e-1111-4a4a-9999-000000000001","inkBounds":[0,0,1,1],"root":{"type":"symbol","value":"x","role":"Identifier","strokes":["6f2d0c1e-1111-4a4a-9999-000000000002"]}}]}""")]
    [InlineData("""{"strokes":[]}""")]
    public void CorruptedBoardsThrowInvalidData(string board)
    {
        using MemoryStream stream = Zip(("manifest.json", """{"format":"mgrwb","version":1}"""), ("board.json", board));

        Assert.Throws<InvalidDataException>(() => BoardFile.Read(stream));
    }

    [Fact]
    public void NonBoardFileIsRejected()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("isto não é um zip"));

        Assert.ThrowsAny<InvalidDataException>(() => BoardFile.Read(stream));
    }

    private static BoardDocument RoundTrip(BoardDocument document)
    {
        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        return BoardFile.Read(stream);
    }

    private static MemoryStream Zip(params (string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string content) in entries)
            {
                using StreamWriter writer = new(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
