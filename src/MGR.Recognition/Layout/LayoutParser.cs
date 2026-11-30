using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>
/// Monta a árvore da expressão a partir dos símbolos e de suas posições: combina ⇌ e "=",
/// encontra frações, separa expoentes e índices da linha de base e decide o significado de
/// formas ambíguas pelo contexto (por exemplo, <c>x</c> entre dois números vira <c>×</c>).
/// </summary>
public static class LayoutParser
{
    private const string Equilibrium = "⇌";
    private const string EqualsCombined = "=";

    public static MathNode Parse(IReadOnlyList<SymbolHypothesis> symbols)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        if (symbols.Count == 0)
        {
            throw new ArgumentException("A expressão precisa de pelo menos um símbolo.", nameof(symbols));
        }

        return ParseRow([.. symbols.Select(Unit.FromSymbol)]);
    }

    private static MathNode ParseRow(List<Unit> units)
    {
        units = CombinePairs(units);
        units = ExtractFractions(units);
        units.Sort((a, b) => a.Bounds.Left.CompareTo(b.Bounds.Left));

        var items = new List<RowItem>();
        foreach (Unit unit in units)
        {
            RowItem? last = items.LastOrDefault(i => !i.Unit.IsOperatorShape);
            bool lastIsCurrent = items.Count > 0 && ReferenceEquals(last, items[^1]);
            if (lastIsCurrent && !unit.IsOperatorShape && last!.Unit.CanCarryScripts)
            {
                if (IsSuperscript(unit, last.Unit))
                {
                    last.Superscripts.Add(unit);
                    continue;
                }

                if (IsSubscript(unit, last.Unit))
                {
                    last.Subscripts.Add(unit);
                    continue;
                }
            }

            items.Add(new RowItem(unit));
        }

        var children = new List<MathNode>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            RowItem? previous = i > 0 ? items[i - 1] : null;
            RowItem? next = i + 1 < items.Count ? items[i + 1] : null;
            children.Add(BuildItem(items[i], previous, next));
        }

        return children.Count == 1 ? children[0] : new RowNode([.. children]);
    }

    private static MathNode BuildItem(RowItem item, RowItem? previous, RowItem? next)
    {
        MathNode baseNode = item.Unit.Node ?? SymbolFor(item, previous, next);
        if (item.Superscripts.Count == 0 && item.Subscripts.Count == 0)
        {
            return baseNode;
        }

        return new ScriptNode(
            baseNode,
            item.Superscripts.Count > 0 ? ParseRow(item.Superscripts) : null,
            item.Subscripts.Count > 0 ? ParseRow(item.Subscripts) : null);
    }

    private static SymbolNode SymbolFor(RowItem item, RowItem? previous, RowItem? next)
    {
        Unit unit = item.Unit;
        if (unit.ForcedLabel is { } label)
        {
            return new SymbolNode(label, RoleOf(label), unit.Strokes);
        }

        (string value, SymbolRole role) = unit.Shape switch
        {
            ShapeClasses.X when IsTimesContext(item, previous, next) => ("×", SymbolRole.Operator),
            ShapeClasses.X => ("x", SymbolRole.Identifier),
            ShapeClasses.HorizontalLine => ("−", SymbolRole.Operator),
            ShapeClasses.Plus => ("+", SymbolRole.Operator),
            ShapeClasses.EqualsSign or EqualsCombined => ("=", SymbolRole.Relation),
            ShapeClasses.ArrowRight => ("→", SymbolRole.Arrow),
            ShapeClasses.ArrowLeft => ("←", SymbolRole.Arrow),
            ShapeClasses.HarpoonRight => ("⇀", SymbolRole.Arrow),
            ShapeClasses.HarpoonLeft => ("↽", SymbolRole.Arrow),
            Equilibrium => (Equilibrium, SymbolRole.Arrow),
            { } digit when ShapeClasses.IsDigit(digit) => (digit, SymbolRole.Digit),
            _ => ("?", SymbolRole.Other),
        };

        return new SymbolNode(value, role, unit.Strokes);
    }

    /// <summary>"x" entre dois números, sem expoente nem índice, é o operador de multiplicação.</summary>
    private static bool IsTimesContext(RowItem item, RowItem? previous, RowItem? next) =>
        item.Superscripts.Count == 0 && item.Subscripts.Count == 0
        && previous is not null && next is not null
        && previous.Unit.IsNumberLike && next.Unit.IsNumberLike;

    private static SymbolRole RoleOf(string label) => label switch
    {
        _ when label.All(char.IsAsciiDigit) => SymbolRole.Digit,
        _ when label.All(char.IsLetter) => SymbolRole.Identifier,
        "=" => SymbolRole.Relation,
        "→" or "←" or "⇀" or "↽" or Equilibrium => SymbolRole.Arrow,
        _ => SymbolRole.Operator,
    };

    private static bool IsSuperscript(Unit unit, Unit baseUnit)
    {
        Bounds u = unit.Bounds;
        Bounds b = baseUnit.Bounds;
        return u.Left > b.Left + (0.5 * b.Width)
            && u.CenterY < b.Top + (0.3 * b.Height)
            && u.Bottom < b.CenterY + (0.15 * b.Height)
            && u.Height < 1.1 * b.Height;
    }

    private static bool IsSubscript(Unit unit, Unit baseUnit)
    {
        Bounds u = unit.Bounds;
        Bounds b = baseUnit.Bounds;
        return u.Left > b.Left + (0.5 * b.Width)
            && u.CenterY > b.Bottom - (0.3 * b.Height)
            && u.Top > b.CenterY - (0.15 * b.Height)
            && u.Height < 1.1 * b.Height;
    }

    /// <summary>
    /// Junta pares de símbolos que formam um só: meia-seta para a direita sobre meia-seta para a
    /// esquerda (ou seta sobre seta oposta) vira ⇌; dois traços horizontais empilhados viram "=".
    /// </summary>
    private static List<Unit> CombinePairs(List<Unit> units)
    {
        var result = new List<Unit>(units);
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 0; i < result.Count && !changed; i++)
            {
                for (int j = 0; j < result.Count && !changed; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    Unit top = result[i];
                    Unit bottom = result[j];
                    string? combined = CombinationOf(top, bottom, result);
                    if (combined is null)
                    {
                        continue;
                    }

                    result.Remove(top);
                    result.Remove(bottom);
                    result.Add(Unit.Combine(top, bottom, combined));
                    changed = true;
                }
            }
        }

        return result;
    }

    private static string? CombinationOf(Unit top, Unit bottom, List<Unit> all)
    {
        if (top.ForcedLabel is not null || bottom.ForcedLabel is not null || top.Bounds.CenterY >= bottom.Bounds.CenterY)
        {
            return null;
        }

        Bounds a = top.Bounds;
        Bounds b = bottom.Bounds;
        double width = Math.Max(a.Width, b.Width);
        bool stacked = a.HorizontalOverlapRatio(b) >= 0.6
            && Math.Min(a.Width, b.Width) >= 0.6 * width
            && b.CenterY - a.CenterY <= 0.8 * width;
        if (!stacked)
        {
            return null;
        }

        bool equilibrium =
            (top.Shape is ShapeClasses.HarpoonRight or ShapeClasses.ArrowRight)
            && (bottom.Shape is ShapeClasses.HarpoonLeft or ShapeClasses.ArrowLeft);
        if (equilibrium)
        {
            return Equilibrium;
        }

        bool equals = top.Shape == ShapeClasses.HorizontalLine && bottom.Shape == ShapeClasses.HorizontalLine
            && b.CenterY - a.CenterY <= 0.6 * width
            && !all.Any(u => u != top && u != bottom && u.Bounds.CenterY > a.CenterY && u.Bounds.CenterY < b.CenterY
                && u.Bounds.HorizontalOverlapRatio(a) > 0);
        return equals ? EqualsCombined : null;
    }

    /// <summary>
    /// Traço horizontal com escrita acima e abaixo, dentro da sua largura, vira fração.
    /// As barras mais largas são tratadas primeiro, para que frações dentro de frações funcionem.
    /// </summary>
    private static List<Unit> ExtractFractions(List<Unit> units)
    {
        var remaining = new List<Unit>(units);
        double typicalHeight = TypicalHeight(units);
        foreach (Unit bar in units.Where(u => u.Shape == ShapeClasses.HorizontalLine && u.ForcedLabel is null)
                     .OrderByDescending(u => u.Bounds.Width))
        {
            if (!remaining.Contains(bar))
            {
                continue;
            }

            Bounds b = bar.Bounds;
            double tolerance = 0.1 * b.Width;
            bool WithinBar(Unit u) => u.Bounds.CenterX >= b.Left - tolerance && u.Bounds.CenterX <= b.Right + tolerance;

            List<Unit> above = [.. remaining.Where(u => u != bar && WithinBar(u)
                && u.Bounds.Bottom <= b.CenterY && b.CenterY - u.Bounds.Bottom <= 2 * typicalHeight)];
            List<Unit> below = [.. remaining.Where(u => u != bar && WithinBar(u)
                && u.Bounds.Top >= b.CenterY && u.Bounds.Top - b.CenterY <= 2 * typicalHeight)];

            if (!above.Any(u => !u.IsOperatorShape) || !below.Any(u => !u.IsOperatorShape))
            {
                continue;
            }

            double contentWidth = Math.Max(Span(above).Width, Span(below).Width);
            if (b.Width < 0.6 * contentWidth)
            {
                continue;
            }

            var node = new FractionNode(ParseRow(above), ParseRow(below), bar.Strokes);
            remaining.RemoveAll(u => u == bar || above.Contains(u) || below.Contains(u));
            remaining.Add(Unit.FromFraction(node, Span([.. above, .. below, bar])));
        }

        return remaining;
    }

    private static double TypicalHeight(List<Unit> units)
    {
        double[] heights = [.. units.Where(u => !u.IsOperatorShape).Select(u => u.Bounds.Height).Order()];
        return heights.Length == 0 ? units.Max(u => u.Bounds.Width) / 2 : heights[heights.Length / 2];
    }

    private static Bounds Span(IEnumerable<Unit> units) => units.Aggregate(Bounds.Empty, (s, u) => s.Union(u.Bounds));

    private sealed class RowItem(Unit unit)
    {
        public Unit Unit { get; } = unit;

        public List<Unit> Superscripts { get; } = [];

        public List<Unit> Subscripts { get; } = [];
    }

    private sealed class Unit
    {
        private Unit(Bounds bounds, string? shape, string? forcedLabel, ImmutableArray<StrokeId> strokes, MathNode? node)
        {
            Bounds = bounds;
            Shape = shape;
            ForcedLabel = forcedLabel;
            Strokes = strokes;
            Node = node;
        }

        public Bounds Bounds { get; }

        public string? Shape { get; }

        public string? ForcedLabel { get; }

        public ImmutableArray<StrokeId> Strokes { get; }

        /// <summary>Nó já montado (frações).</summary>
        public MathNode? Node { get; }

        /// <summary>Operadores, relações e setas: ficam sempre na linha e nunca recebem expoente.</summary>
        public bool IsOperatorShape => ForcedLabel is null && Shape is ShapeClasses.HorizontalLine or ShapeClasses.EqualsSign
            or ShapeClasses.Plus or ShapeClasses.ArrowRight or ShapeClasses.ArrowLeft or ShapeClasses.HarpoonRight
            or ShapeClasses.HarpoonLeft or Equilibrium or EqualsCombined;

        public bool CanCarryScripts => Node is null && !IsOperatorShape;

        public bool IsNumberLike => Node is FractionNode
            || (ForcedLabel ?? Shape) is { } s && s.All(char.IsAsciiDigit);

        public static Unit FromSymbol(SymbolHypothesis symbol) =>
            new(symbol.Bounds, symbol.BestShape, symbol.ForcedLabel, symbol.StrokeIds, null);

        public static Unit FromFraction(FractionNode node, Bounds bounds) =>
            new(bounds, null, null, [.. node.SourceStrokes()], node);

        public static Unit Combine(Unit a, Unit b, string shape) =>
            new(a.Bounds.Union(b.Bounds), shape, null, [.. a.Strokes, .. b.Strokes], null);
    }
}
