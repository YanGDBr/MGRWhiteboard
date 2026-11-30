using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Tests;

/// <summary>Atalhos para montar traços e expressões nos testes.</summary>
internal static class TestInk
{
    public static Stroke Line(double x1, double y1, double x2, double y2, StrokeKind kind = StrokeKind.Formula) =>
        Stroke.Create([new InkPoint(x1, y1, 0), new InkPoint(x2, y2, 10)], kind);

    public static ConvertedExpression Expression(string value, params Stroke[] strokes)
    {
        var node = new SymbolNode(value, SymbolRole.Identifier, [.. strokes.Select(s => s.Id)]);
        Bounds bounds = strokes.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        return new ConvertedExpression(node, bounds);
    }

    public static ImmutableArray<StrokeId> Ids(params Stroke[] strokes) => [.. strokes.Select(s => s.Id)];
}
