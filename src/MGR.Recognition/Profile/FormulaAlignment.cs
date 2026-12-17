using System.Collections.Immutable;
using System.Numerics;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>Traços atribuídos a um símbolo da fórmula mostrada na calibração.</summary>
public sealed record AlignedFormulaSymbol(SymbolNode Expected, ImmutableArray<Stroke> Strokes, double Confidence);

/// <summary>Alinhamento na ordem de leitura da expressão, com a confiança geral.</summary>
public sealed record FormulaAlignmentResult(ImmutableArray<AlignedFormulaSymbol> Symbols, double Confidence);

/// <summary>Alinha os traços a uma fórmula conhecida, preservando todos os traços originais.</summary>
public static class FormulaAlignment
{
    private const int MaxStrokes = 40;
    private const int MaxStrokesPerSymbol = 4;
    private const int MaxClassifiedGroups = 96;
    private const int BeamWidth = 96;
    private const double ProbabilityFloor = 0.04;
    private const double ScriptScale = 0.7;

    /// <summary>
    /// Alinha símbolos, linhas, índices, expoentes e frações. Devolve nulo se a fórmula ou o número de traços
    /// estiver fora desses limites, ou se a busca não encontrar uma partição completa.
    /// </summary>
    public static FormulaAlignmentResult? Align(MathNode expected, IReadOnlyList<Stroke> strokes, ISymbolClassifier classifier)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(strokes);
        ArgumentNullException.ThrowIfNull(classifier);
        if (strokes.Count is 0 or > MaxStrokes)
        {
            return null;
        }

        var widths = new Dictionary<MathNode, double>(ReferenceEqualityComparer.Instance);
        double width = Measure(expected, widths);
        if (width <= 0)
        {
            return null;
        }

        var slots = new List<Slot>();
        var displayOrder = new List<int>();
        BuildLayout(expected, 0, 1, widths, slots, displayOrder);

        var minRemaining = new int[slots.Count + 1];
        var maxRemaining = new int[slots.Count + 1];
        var groupSizes = new bool[MaxStrokesPerSymbol + 1];
        for (int i = slots.Count - 1; i >= 0; i--)
        {
            (int min, int max) = StrokeCounts(slots[i].Kind);
            minRemaining[i] = minRemaining[i + 1] + min;
            maxRemaining[i] = maxRemaining[i + 1] + max;
        }

        if (strokes.Count < minRemaining[0] || strokes.Count > maxRemaining[0])
        {
            return null;
        }

        foreach (Slot slot in slots)
        {
            (int min, int max) = StrokeCounts(slot.Kind);
            for (int count = min; count <= max; count++)
            {
                int otherStrokes = strokes.Count - count;
                groupSizes[count] |= otherStrokes >= minRemaining[0] - min && otherStrokes <= maxRemaining[0] - max;
            }
        }

        Stroke[] ordered = [.. strokes.OrderBy(s => s.Bounds.CenterX).ThenBy(s => s.Bounds.CenterY).ThenBy(s => s.StartTimeMs)];
        Bounds inkBounds = ordered.Aggregate(Bounds.Empty, (bounds, stroke) => bounds.Union(stroke.Bounds));
        double[] sizes = [.. ordered.Select(s => Size(s.Bounds)).Where(size => size > 0).Order()];
        double scale = sizes.Length == 0 ? 1 : Math.Max(1e-6, sizes[(3 * sizes.Length) / 5]);
        Group[] groups = CandidateGroups(ordered, groupSizes, scale);
        if (groups.Length == 0)
        {
            return null;
        }

        // Só os grupos mais plausíveis chegam à inferência. Os outros continuam na busca com o piso de leitura.
        Group[] toClassify = [.. groups.OrderBy(g => g.Geometry).ThenBy(g => g.Strokes.Length).Take(MaxClassifiedGroups)];
        IReadOnlyList<ImmutableArray<ShapeCandidate>> readings = classifier.ClassifyBatch(
            [.. toClassify.Select(g => (IReadOnlyList<IReadOnlyList<InkPoint>>)[.. g.Strokes.Select(s => (IReadOnlyList<InkPoint>)s.Points)])]);
        var probabilities = new Dictionary<ulong, Dictionary<string, double>>();
        for (int i = 0; i < toClassify.Length; i++)
        {
            probabilities.Add(toClassify[i].Mask, Probabilities(readings[i]));
        }

        var options = new Option[slots.Count][];
        for (int rank = 0; rank < displayOrder.Count; rank++)
        {
            int index = displayOrder[rank];
            Slot slot = slots[index];
            double x = inkBounds.Left + (inkBounds.Width * slot.Column / width);
            double time = rank * (strokes.Count - 1.0) / Math.Max(1, slots.Count - 1);
            options[index] = [.. groups.Select(group => MakeOption(slot, group, probabilities.GetValueOrDefault(group.Mask), x, time, scale, strokes.Count == 1))
                .OfType<Option>()];
        }

        Path[] beam = [new Path(0, 0, 0, [])];
        for (int i = 0; i < slots.Count; i++)
        {
            var next = new PriorityQueue<Transition, (double Cost, double Time, int Order)>();
            int order = 0;
            foreach (Path path in beam)
            {
                int left = strokes.Count - BitOperations.PopCount(path.Covered);
                foreach (Option option in options[i])
                {
                    Group group = option.Group;
                    int remaining = left - group.Strokes.Length;
                    if (remaining < minRemaining[i + 1] || remaining > maxRemaining[i + 1] || (group.Mask & path.Covered) != 0)
                    {
                        continue;
                    }

                    double geometry = option.Geometry;
                    foreach (Relation relation in slots[i].Relations)
                    {
                        geometry += RelationCost(relation.Kind, path.Choices[relation.Anchor].Option.Group.Bounds, group.Bounds, scale);
                    }

                    double localCost = option.ReadingCost + geometry;
                    double cost = path.Cost + localCost;
                    double time = path.Time + option.Time;
                    var priority = (-cost, -time, -order++);
                    if (next.Count == BeamWidth && next.TryPeek(out _, out var worst) && priority.CompareTo(worst) <= 0)
                    {
                        continue;
                    }

                    var transition = new Transition(path, new Choice(option, geometry), cost, time);
                    if (next.Count == BeamWidth)
                    {
                        next.DequeueEnqueue(transition, priority);
                    }
                    else
                    {
                        next.Enqueue(transition, priority);
                    }
                }
            }

            if (next.Count == 0)
            {
                return null;
            }

            beam = new Path[next.Count];
            for (int j = beam.Length - 1; j >= 0; j--)
            {
                Transition step = next.Dequeue();
                beam[j] = new Path(step.Parent.Covered | step.Choice.Option.Group.Mask, step.Cost, step.Time,
                    [.. step.Parent.Choices, step.Choice]);
            }
        }

        Path best = beam[0];
        var aligned = ImmutableArray.CreateBuilder<AlignedFormulaSymbol>(slots.Count);
        double totalLogConfidence = 0;
        foreach (int index in displayOrder)
        {
            Choice choice = best.Choices[index];
            Path? alternative = beam.FirstOrDefault(path => path.Choices[index].Option.Group.Mask != choice.Option.Group.Mask);
            // A confiança cai com a geometria ruim ou quando outra partição completa quase empata.
            double ambiguity = alternative is null ? 1 : 1 - (0.5 * Math.Exp(best.Cost - alternative.Cost));
            double confidence = Math.Sqrt(choice.Option.Probability) * Math.Exp(-choice.Geometry / 2) * ambiguity;
            totalLogConfidence += Math.Log(confidence);
            aligned.Add(new AlignedFormulaSymbol(slots[index].Expected, choice.Option.Group.Strokes, confidence));
        }

        return new FormulaAlignmentResult(aligned.MoveToImmutable(), Math.Exp(totalLogConfidence / slots.Count));
    }

    private enum SlotKind { Regular, EqualsSign, Dot, FractionBar }

    private enum RelationKind { Row, Superscript, Subscript, Numerator, Denominator }

    private sealed record Slot(SymbolNode Expected, SlotKind Kind, string Label, double Column)
    {
        public List<Relation> Relations { get; } = [];
    }

    private readonly record struct Relation(int Anchor, RelationKind Kind);

    private sealed record Group(ulong Mask, ImmutableArray<Stroke> Strokes, Bounds Bounds, double Geometry, int FirstTime);

    private sealed record Option(Group Group, double Probability, double ReadingCost, double Geometry, double Time);

    private readonly record struct Choice(Option Option, double Geometry);

    private sealed record Path(ulong Covered, double Cost, double Time, Choice[] Choices);

    private readonly record struct Transition(Path Parent, Choice Choice, double Cost, double Time);

    // A largura aproximada orienta o feixe antes de todos os vizinhos terem sido atribuídos.
    private static double Measure(MathNode? node, Dictionary<MathNode, double> widths)
    {
        if (node is null)
        {
            return 0;
        }

        if (widths.TryGetValue(node, out double width))
        {
            return width;
        }

        width = node switch
        {
            SymbolNode => 1,
            RowNode row when !row.Children.IsDefaultOrEmpty => MeasureRow(row),
            ScriptNode script => MeasureScript(script),
            FractionNode fraction => MeasureFraction(fraction),
            _ => 0,
        };
        widths.Add(node, width);
        return width;

        double MeasureRow(RowNode row)
        {
            double sum = 0;
            foreach (MathNode child in row.Children)
            {
                double childWidth = Measure(child, widths);
                if (childWidth <= 0)
                {
                    return 0;
                }

                sum += childWidth;
            }

            return sum;
        }

        double MeasureScript(ScriptNode script)
        {
            double basis = Measure(script.Base, widths);
            double above = Measure(script.Superscript, widths);
            double below = Measure(script.Subscript, widths);
            return basis <= 0 || (script.Superscript is not null && above <= 0) || (script.Subscript is not null && below <= 0)
                ? 0 : basis + (ScriptScale * Math.Max(above, below));
        }

        double MeasureFraction(FractionNode fraction)
        {
            double above = Measure(fraction.Numerator, widths);
            double below = Measure(fraction.Denominator, widths);
            return above <= 0 || below <= 0 ? 0 : Math.Max(above, below) + 0.2;
        }
    }

    // Devolve os símbolos da linha de base da subexpressão. O expoente pode ser outra linha ou fração.
    private static int[] BuildLayout(MathNode node, double left, double scale, Dictionary<MathNode, double> widths,
        List<Slot> slots, List<int> displayOrder)
    {
        switch (node)
        {
            case SymbolNode symbol:
                string label = CanonicalLabel(symbol.Value);
                SlotKind kind = label switch { "=" => SlotKind.EqualsSign, "·" => SlotKind.Dot, _ => SlotKind.Regular };
                displayOrder.Add(slots.Count);
                slots.Add(new Slot(symbol, kind, label, left + (scale / 2)));
                return [slots.Count - 1];

            case RowNode row:
                var baseline = new List<int>();
                foreach (MathNode child in row.Children)
                {
                    int[] part = BuildLayout(child, left, scale, widths, slots, displayOrder);
                    if (baseline.Count > 0)
                    {
                        slots[part[0]].Relations.Add(new Relation(baseline[^1], RelationKind.Row));
                    }

                    baseline.AddRange(part);
                    left += scale * widths[child];
                }

                return [.. baseline];

            case ScriptNode script:
                int[] baseLine = BuildLayout(script.Base, left, scale, widths, slots, displayOrder);
                double scriptLeft = left + (scale * widths[script.Base]);
                AddScript(script.Superscript, RelationKind.Superscript);
                AddScript(script.Subscript, RelationKind.Subscript);
                return baseLine;

                void AddScript(MathNode? part, RelationKind relation)
                {
                    if (part is not null)
                    {
                        int[] members = BuildLayout(part, scriptLeft, scale * ScriptScale, widths, slots, displayOrder);
                        slots[members[0]].Relations.Add(new Relation(baseLine[^1], relation));
                    }
                }

            case FractionNode fraction:
                // A barra ancora a busca. Na saída ela vem entre o numerador e o denominador, como no avaliador.
                int bar = slots.Count;
                double center = left + (scale * widths[fraction] / 2);
                slots.Add(new Slot(new SymbolNode("−", SymbolRole.Operator, fraction.BarStrokes), SlotKind.FractionBar, "−", center));
                AddFractionPart(fraction.Numerator, RelationKind.Numerator);
                displayOrder.Add(bar);
                AddFractionPart(fraction.Denominator, RelationKind.Denominator);
                return [bar];

                void AddFractionPart(MathNode part, RelationKind relation)
                {
                    double partLeft = center - (scale * widths[part] / 2);
                    foreach (int member in BuildLayout(part, partLeft, scale, widths, slots, displayOrder))
                    {
                        slots[member].Relations.Add(new Relation(bar, relation));
                    }
                }

            default:
                throw new ArgumentException("Estrutura de fórmula fora do escopo da calibração.", nameof(node));
        }
    }

    private static (int Min, int Max) StrokeCounts(SlotKind kind) => kind switch
    {
        SlotKind.EqualsSign => (2, 2),
        SlotKind.Dot or SlotKind.FractionBar => (1, 1),
        _ => (1, MaxStrokesPerSymbol),
    };

    private static Group[] CandidateGroups(Stroke[] strokes, bool[] groupSizes, double scale)
    {
        int count = strokes.Length;
        var distances = new double[count, count];
        var crossings = new double[count, count];
        for (int a = 0; a < count; a++)
        {
            for (int b = a + 1; b < count; b++)
            {
                Bounds first = strokes[a].Bounds;
                Bounds second = strokes[b].Bounds;
                distances[a, b] = distances[b, a] = (first.DistanceTo(second) + (0.2 * Math.Abs(first.CenterY - second.CenterY))
                    + (0.4 * Math.Abs(first.CenterX - second.CenterX))) / scale;
                crossings[a, b] = crossings[b, a] = StrokeGrouper.CrossThroughMiddle(strokes[a], strokes[b]) ? 3
                    : StrokeGrouper.Cross(strokes[a], strokes[b]) ? 1 : 0;
            }
        }

        var masks = new HashSet<ulong>();
        for (int anchor = 0; anchor < count; anchor++)
        {
            // As combinações incluem vizinhos no espaço mesmo quando o traço foi feito bem depois.
            int[] neighbors = [.. Enumerable.Range(0, count).Where(i => i != anchor)
                .OrderBy(i => distances[anchor, i]).Take(5)];
            var candidates = new List<(ulong Mask, int Size, double Cost)>();
            for (int subset = 1; subset < (1 << neighbors.Length); subset++)
            {
                int size = 1 + BitOperations.PopCount((uint)subset);
                if (size > MaxStrokesPerSymbol || !groupSizes[size])
                {
                    continue;
                }

                ulong mask = 1UL << anchor;
                double cost = 0;
                for (uint rest = (uint)subset; rest != 0; rest &= rest - 1)
                {
                    int member = neighbors[BitOperations.TrailingZeroCount(rest)];
                    mask |= 1UL << member;
                    cost += distances[anchor, member];
                }

                candidates.Add((mask, size, cost));
            }

            foreach (var group in candidates.GroupBy(c => c.Size).SelectMany(set => set.OrderBy(c => c.Cost).Take(2)))
            {
                masks.Add(group.Mask);
            }

            // Guarda também as partições consecutivas em X para quando os traços de uma letra ficam soltos.
            for (int size = 1; size <= MaxStrokesPerSymbol && anchor + size <= count; size++)
            {
                if (groupSizes[size])
                {
                    masks.Add(((1UL << size) - 1) << anchor);
                }
            }
        }

        int[] timeRanks = new int[count];
        int rank = 0;
        foreach (int index in Enumerable.Range(0, count).OrderBy(i => strokes[i].StartTimeMs))
        {
            timeRanks[index] = rank++;
        }

        return [.. masks.Order().Select(CreateGroup)];

        Group CreateGroup(ulong mask)
        {
            var members = ImmutableArray.CreateBuilder<Stroke>(BitOperations.PopCount(mask));
            Bounds bounds = Bounds.Empty;
            double geometry = 0;
            double widest = 0;
            int firstTime = count;
            for (ulong rest = mask; rest != 0; rest &= rest - 1)
            {
                int a = BitOperations.TrailingZeroCount(rest);
                Stroke stroke = strokes[a];
                members.Add(stroke);
                bounds = bounds.Union(stroke.Bounds);
                widest = Math.Max(widest, stroke.Bounds.Width);
                firstTime = Math.Min(firstTime, timeRanks[a]);
                double nearest = double.PositiveInfinity;
                for (int b = 0; b < count; b++)
                {
                    if ((mask & (1UL << b)) == 0)
                    {
                        // Cada par separado paga metade do custo em cada grupo.
                        geometry += crossings[a, b] / 2;
                    }
                    else if (a != b)
                    {
                        nearest = Math.Min(nearest, distances[a, b]);
                    }
                }

                geometry += double.IsFinite(nearest) ? 0.6 * Positive(nearest - 0.18) : 0;
            }

            geometry += 1.8 * Positive(((bounds.Width - widest) / scale) - 0.45);
            return new Group(mask, members.MoveToImmutable(), bounds, geometry, firstTime);
        }
    }

    private static Dictionary<string, double> Probabilities(ImmutableArray<ShapeCandidate> candidates)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (ShapeCandidate candidate in candidates)
        {
            if (candidate.IsJunk)
            {
                continue;
            }

            string label = CanonicalLabel(candidate.ShapeClass);
            if (candidate.HasProbability)
            {
                result[label] = Math.Clamp(result.GetValueOrDefault(label) + candidate.Probability, 0, 1);
            }
            else if (candidate.Distance >= 0)
            {
                // O $Q devolve distância, sem uma distribuição de probabilidades.
                result[label] = Math.Max(result.GetValueOrDefault(label), Math.Exp(-candidate.Distance / RecognitionOptions.Default.AcceptDistance));
            }
        }

        return result;
    }

    private static string CanonicalLabel(string label) =>
        label == "-" ? "−" : NeuralShapeClassifier.Canonical(NeuralShapeClassifier.LabelOf(label));

    private static Option? MakeOption(Slot slot, Group group, Dictionary<string, double>? probabilities, double x, double time,
        double scale, bool onlyStroke)
    {
        (int min, int max) = StrokeCounts(slot.Kind);
        Bounds bounds = group.Bounds;
        if (group.Strokes.Length < min || group.Strokes.Length > max
            || (slot.Kind == SlotKind.FractionBar && bounds.Width <= 2 * bounds.Height))
        {
            return null;
        }

        double probability = probabilities?.GetValueOrDefault(slot.Label) ?? 0;
        double geometry = group.Geometry + (0.45 * Math.Abs(bounds.CenterX - x) / scale);
        if (slot.Kind == SlotKind.Dot)
        {
            // O modelo pode não ter a classe do ponto, que o reconhecedor também identifica pelo tamanho.
            double sizeCost = onlyStroke ? 0 : 12 * Positive((Size(bounds) / scale) - 0.18);
            probability = Math.Max(probability, 0.95 * Math.Exp(-sizeCost));
            geometry += sizeCost;
        }
        else if (slot.Kind == SlotKind.EqualsSign)
        {
            if (StrokeGrouper.Cross(group.Strokes[0], group.Strokes[1]))
            {
                return null;
            }

            Bounds a = group.Strokes[0].Bounds;
            Bounds b = group.Strokes[1].Bounds;
            geometry += (4 * (a.Height + b.Height + Math.Abs(a.CenterX - b.CenterX)) / scale)
                + (3 * Positive((0.08 * scale) - Math.Abs(a.CenterY - b.CenterY)) / scale);
        }
        else if (slot.Kind == SlotKind.FractionBar)
        {
            geometry += 3 * bounds.Height / bounds.Width;
        }

        // Abaixo do piso, o classificador já perdeu a leitura; a geometria escolhe o agrupamento.
        return new Option(group, probability, -Math.Log(Math.Max(ProbabilityFloor, probability)), geometry, Math.Abs(group.FirstTime - time));
    }

    private static double RelationCost(RelationKind relation, Bounds anchor, Bounds current, double scale)
    {
        double dx = (current.CenterX - anchor.CenterX) / scale;
        double dy = (current.CenterY - anchor.CenterY) / scale;
        if (relation == RelationKind.Row)
        {
            double vertical = Math.Min(Math.Abs(dy), Math.Abs(current.Bottom - anchor.Bottom) / scale);
            return (7 * Positive(0.12 - dx)) + (3 * Positive(vertical - 0.22))
                + (0.8 * Positive(((current.Left - anchor.Right) / scale) - 1));
        }

        double verticalOffset = relation is RelationKind.Superscript or RelationKind.Numerator ? -dy : dy;
        if (relation is RelationKind.Superscript or RelationKind.Subscript)
        {
            double right = (current.CenterX - anchor.Right) / scale;
            return (6 * Positive(0.22 - verticalOffset)) + (5 * Positive(0.05 - right))
                + (1.5 * Positive(right - 0.9)) + Positive(verticalOffset - 1.25);
        }

        double outside = Math.Max(anchor.Left - current.CenterX, current.CenterX - anchor.Right) / scale;
        double overlap = relation == RelationKind.Numerator ? current.Bottom - anchor.CenterY : anchor.CenterY - current.Top;
        return (7 * Positive(0.18 - verticalOffset)) + (5 * Positive(outside)) + (3 * Positive(overlap / scale));
    }

    private static double Positive(double value) => Math.Max(0, value);

    private static double Size(Bounds bounds) => Math.Max(bounds.Width, bounds.Height);
}