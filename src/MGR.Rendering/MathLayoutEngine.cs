using System.Collections.Immutable;

using MGR.Core.Expressions;

namespace MGR.Rendering;

/// <summary>
/// Layout próprio, limitado ao repertório da etapa 1 (linhas, expoentes, índices, frações simples
/// e setas). Variáveis saem em itálico, por estilo, sem mudar
/// o símbolo guardado na árvore.
/// </summary>
public sealed class MathLayoutEngine(IGlyphMeasurer measurer, LetterStyle? letters = null)
{
    private const double ScriptScale = 0.7;
    private const double SuperscriptRise = 0.45;
    private const double SubscriptDrop = 0.22;
    private const double AxisHeight = 0.27;
    private const double FractionGap = 0.14;
    private const double RuleThickness = 0.06;

    private readonly IGlyphMeasurer _measurer = measurer ?? throw new ArgumentNullException(nameof(measurer));
    private readonly LetterStyle _letters = letters ?? LetterStyle.Italic;

    public MathLayout Layout(MathNode root, double fontSize)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSize);
        Box box = LayoutNode(root, fontSize);
        return new MathLayout([.. box.Glyphs], [.. box.Rules], box.Width, box.Ascent, box.Descent);
    }

    private Box LayoutNode(MathNode node, double size) => node switch
    {
        SymbolNode symbol => LayoutSymbol(symbol, size),
        RowNode row => LayoutRow(row, size),
        ScriptNode script => LayoutScript(script, size),
        FractionNode fraction => LayoutFraction(fraction, size),
        _ => throw new NotSupportedException($"Nó desconhecido: {node.GetType().Name}"),
    };

    private Box LayoutSymbol(SymbolNode symbol, double size)
    {
        GlyphStyle style = symbol.Role == SymbolRole.Identifier ? _letters.For(symbol.Value) : GlyphStyle.Upright;
        GlyphExtent metrics = _measurer.Measure(symbol.Value, size, style);
        double space = symbol.Role switch
        {
            SymbolRole.Relation => 0.28 * size,
            SymbolRole.Arrow => 0.3 * size,
            SymbolRole.Operator => 0.22 * size,
            _ => 0,
        };

        var box = new Box(metrics.Width + (2 * space), metrics.Ascent, metrics.Descent);
        box.Glyphs.Add(new PlacedGlyph(symbol.Value, space, 0, size, style, metrics, symbol.Strokes));
        return box;
    }

    private Box LayoutRow(RowNode row, double size)
    {
        var result = new Box(0, 0, 0);
        foreach (MathNode child in row.Children)
        {
            result.Append(LayoutNode(child, size), result.Width, 0);
        }

        return result;
    }

    private Box LayoutScript(ScriptNode script, double size)
    {
        Box result = LayoutNode(script.Base, size);
        double x = result.Width + (0.04 * size);
        double width = result.Width;
        if (script.Superscript is not null)
        {
            Box sup = LayoutNode(script.Superscript, size * ScriptScale);
            result.Append(sup, x, -SuperscriptRise * size);
            width = Math.Max(width, x + sup.Width);
        }

        if (script.Subscript is not null)
        {
            Box sub = LayoutNode(script.Subscript, size * ScriptScale);
            result.Append(sub, x, SubscriptDrop * size);
            width = Math.Max(width, x + sub.Width);
        }

        result.Width = width;
        return result;
    }

    private Box LayoutFraction(FractionNode fraction, double size)
    {
        Box numerator = LayoutNode(fraction.Numerator, size);
        Box denominator = LayoutNode(fraction.Denominator, size);
        double padding = 0.12 * size;
        double width = Math.Max(numerator.Width, denominator.Width) + (2 * padding);
        double thickness = RuleThickness * size;
        double axis = -AxisHeight * size;
        double gap = FractionGap * size;

        double numeratorBaseline = axis - (thickness / 2) - gap - numerator.Descent;
        double denominatorBaseline = axis + (thickness / 2) + gap + denominator.Ascent;

        var result = new Box(width, 0, 0);
        result.Append(numerator, (width - numerator.Width) / 2, numeratorBaseline);
        result.Append(denominator, (width - denominator.Width) / 2, denominatorBaseline);
        result.Rules.Add(new PlacedRule(padding / 2, axis - (thickness / 2), width - padding, thickness, fraction.BarStrokes));
        result.Width = width + (0.08 * size);
        return result;
    }

    /// <summary>Caixa em construção, com a origem no início da linha de base.</summary>
    private sealed class Box(double width, double ascent, double descent)
    {
        public double Width { get; set; } = width;

        public double Ascent { get; private set; } = ascent;

        public double Descent { get; private set; } = descent;

        public List<PlacedGlyph> Glyphs { get; } = [];

        public List<PlacedRule> Rules { get; } = [];

        public void Append(Box child, double dx, double dy)
        {
            Glyphs.AddRange(child.Glyphs.Select(g => g with { X = g.X + dx, BaselineY = g.BaselineY + dy }));
            Rules.AddRange(child.Rules.Select(r => r with { X = r.X + dx, Y = r.Y + dy }));
            Ascent = Math.Max(Ascent, child.Ascent - dy);
            Descent = Math.Max(Descent, child.Descent + dy);
            Width = Math.Max(Width, dx + child.Width);
        }
    }
}
