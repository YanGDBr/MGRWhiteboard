using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Recognition.Tests;

public sealed class RegionExpansionTests
{
    private readonly BoardDocument _document = new();
    private readonly CommandHistory _history;

    public RegionExpansionTests() => _history = new CommandHistory(_document);

    [Fact]
    public void SecondDashOfAnEqualsReachesTheFirstOneAfterAPause()
    {
        Stroke first = Add(Line(0, 0, 40, 0));
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("−", first)]));
        Stroke second = Add(Line(0, 16, 40, 16));

        Bounds area = RegionExpansion.Expand(_document, second.Bounds);

        Assert.True(area.Intersects(first.Bounds));
    }

    [Fact]
    public void ManualDecisionIsIncludedWhole()
    {
        Stroke a = Add(Line(0, 0, 20, 0));
        Stroke b = Add(Line(0, 400, 20, 400));
        _history.Execute(DocumentCommands.MergeStrokes(_document, [a.Id, b.Id]));

        Bounds area = RegionExpansion.Expand(_document, a.Bounds);

        Assert.True(area.Intersects(b.Bounds));
    }

    [Fact]
    public void DistantWritingStaysOut()
    {
        Stroke here = Add(Line(0, 0, 20, 20));
        Stroke far = Add(Line(600, 600, 620, 620));

        Bounds area = RegionExpansion.Expand(_document, here.Bounds);

        Assert.False(area.Intersects(far.Bounds));
    }

    private Stroke Add(Stroke stroke)
    {
        _history.Execute(DocumentCommands.AddStroke(stroke));
        return stroke;
    }

    private static Stroke Line(double x1, double y1, double x2, double y2) =>
        Stroke.Create([new InkPoint(x1, y1, 0), new InkPoint((x1 + x2) / 2, (y1 + y2) / 2, 5), new InkPoint(x2, y2, 10)], StrokeKind.Formula);

    private static ConvertedExpression Expression(string value, Stroke stroke) =>
        new(new SymbolNode(value, SymbolRole.Operator, [stroke.Id]), stroke.Bounds);
}
