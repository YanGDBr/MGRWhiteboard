using System.Collections.Immutable;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition;
using MGR.Recognition.Evaluation;

namespace MGR.InkRecorder;

internal sealed record StrokeGroup(ImmutableArray<int> Indices, string? Label);

/// <summary>Cada traço pertence a exatamente um grupo, que pode ainda estar sem rótulo.</summary>
internal sealed class InkAnnotation(List<StrokeGroup> groups)
{
    private readonly List<StrokeGroup> _groups = groups;

    public IReadOnlyList<StrokeGroup> Groups => _groups;

    public bool IsComplete => _groups.Count > 0 && _groups.All(group => group.Label is not null);

    public static InkAnnotation PreAnnotate(IReadOnlyList<SampleStroke> strokes, ExpressionRecognizer recognizer)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var indices = new Dictionary<StrokeId, int>();
        Bounds area = Bounds.Empty;
        for (int index = 0; index < strokes.Count; index++)
        {
            Stroke stroke = Stroke.Create(strokes[index].Points, StrokeKind.Formula);
            history.Execute(DocumentCommands.AddStroke(stroke));
            indices.Add(stroke.Id, index);
            area = area.Union(stroke.Bounds);
        }

        RegionRecognition result = recognizer.Recognize(RegionSnapshot.Capture(document, area));
        List<StrokeGroup> groups = [];
        var assigned = new HashSet<int>();
        foreach (SymbolNode symbol in result.Expressions.SelectMany(expression => Symbols(expression.Root)))
        {
            ImmutableArray<int> members = [.. symbol.Strokes.Select(id => indices[id]).Distinct().Order()];
            if (!members.IsEmpty && !members.Any(assigned.Contains))
            {
                string? label = symbol.Value == SampleSymbol.ScribbleLabel ? null : symbol.Value;
                groups.Add(new StrokeGroup(members, label));
                assigned.UnionWith(members);
            }
        }

        groups.AddRange(Enumerable.Range(0, strokes.Count).Where(index => !assigned.Contains(index))
            .Select(index => new StrokeGroup([index], null)));
        return new InkAnnotation([.. groups.OrderBy(group => group.Indices[0])]);
    }

    public static InkAnnotation ForScribble(int count) =>
        new([new StrokeGroup([.. Enumerable.Range(0, count)], SampleSymbol.ScribbleLabel)]);

    public StrokeGroup? SelectedGroup(IReadOnlySet<int> selected)
    {
        return selected.Count == 0 ? null : _groups.Find(group => selected.All(group.Indices.Contains));
    }

    public void GroupSelection(IReadOnlySet<int> selected)
    {
        for (int index = _groups.Count - 1; index >= 0; index--)
        {
            StrokeGroup group = _groups[index];
            ImmutableArray<int> remainder = [.. group.Indices.Where(stroke => !selected.Contains(stroke))];
            if (remainder.Length == group.Indices.Length)
            {
                continue;
            }

            if (remainder.IsEmpty)
            {
                _groups.RemoveAt(index);
            }
            else
            {
                _groups[index] = new StrokeGroup(remainder, null);
            }
        }

        _groups.Add(new StrokeGroup([.. selected.Order()], null));
        _groups.Sort((left, right) => left.Indices[0].CompareTo(right.Indices[0]));
    }

    public void Separate(StrokeGroup group)
    {
        int index = _groups.IndexOf(group);
        _groups.RemoveAt(index);
        _groups.InsertRange(index, group.Indices.Select(stroke => new StrokeGroup([stroke], null)));
    }

    public void SetLabel(StrokeGroup group, string? label) =>
        _groups[_groups.IndexOf(group)] = group with { Label = label };

    public ImmutableArray<SampleSymbol> ToSampleSymbols(IReadOnlyList<SampleStroke> strokes) =>
        [.. _groups.Select(group => new SampleSymbol(
            [.. group.Indices.Select(index => strokes[index].Id)],
            group.Label ?? throw new InvalidOperationException()))];

    private static IEnumerable<SymbolNode> Symbols(MathNode? node) => node switch
    {
        SymbolNode symbol => [symbol],
        RowNode row => row.Children.SelectMany(Symbols),
        ScriptNode script => Symbols(script.Base).Concat(Symbols(script.Superscript)).Concat(Symbols(script.Subscript)),
        FractionNode fraction => Symbols(fraction.Numerator)
            .Append(new SymbolNode("−", SymbolRole.Operator, fraction.BarStrokes))
            .Concat(Symbols(fraction.Denominator)),
        _ => [],
    };
}