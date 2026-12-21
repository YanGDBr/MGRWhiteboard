using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Ink;

namespace MGR.Rendering;

/// <summary>
/// Layout próprio, limitado ao repertório da etapa 1 (linhas, expoentes, índices, frações simples
/// e setas). Variáveis saem em itálico, por estilo, sem mudar
/// o símbolo guardado na árvore.
/// </summary>
public sealed class MathLayoutEngine(IGlyphMeasurer measurer, LetterStyle? letters = null, bool brazilianNames = true, string? decimalSeparator = null)
{
    private const double ScriptScale = 0.7;
    private const double SuperscriptRise = 0.45;
    private const double SubscriptDrop = 0.22;
    private const double AxisHeight = 0.27;
    private const double FractionGap = 0.14;
    private const double RuleThickness = 0.06;
    private const double IndexScale = 0.55;

    private readonly IGlyphMeasurer _measurer = measurer ?? throw new ArgumentNullException(nameof(measurer));
    private readonly LetterStyle _letters = letters ?? LetterStyle.Italic;

    public MathLayout Layout(MathNode root, double fontSize)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSize);
        Box box = LayoutNode(root, fontSize);
        return new MathLayout([.. box.Glyphs], [.. box.Rules], box.Width, box.Ascent, box.Descent, [.. box.Paths]);
    }

    private Box LayoutNode(MathNode node, double size) => node switch
    {
        SymbolNode { Value: "∫" } integral => LayoutBigOperator(null, integral, size),
        SymbolNode symbol => LayoutSymbol(symbol, size),
        RowNode row => LayoutRow(row, size),
        ScriptNode script => LayoutScript(script, size),
        FractionNode fraction => LayoutFraction(fraction, size),
        SystemNode system => LayoutSystem(system, size),
        RootNode root => LayoutRoot(root, size),
        AccentNode accent => LayoutAccent(accent, size),
        StackNode stack => LayoutStack(stack, size),
        PrescriptNode prescript => LayoutPrescript(prescript, size),
        MatrixNode matrix => LayoutMatrix(matrix, size),
        // O binomial se desenha como uma coluna de dois entre parênteses (sem barra de fração).
        BinomialNode binomial => LayoutMatrix(new MatrixNode([[binomial.Top], [binomial.Bottom]], MatrixDelimiter.Parentheses, binomial.LeftStrokes, binomial.RightStrokes), size),
        _ => throw new NotSupportedException($"Nó desconhecido: {node.GetType().Name}"),
    };

    /// <summary>Espaço depois da vírgula que separa (não a decimal) e do ponto e vírgula, em tamanhos de letra.</summary>
    private const double SeparatorSpace = 0.2;

    private static bool IsDigit(ImmutableArray<MathNode> children, int index) =>
        index >= 0 && index < children.Length && IsDigit(children[index]);

    /// <summary>Algarismo, mesmo com expoente ou com barra em cima (a dízima de 0,3̄).</summary>
    private static bool IsDigit(MathNode node) => node switch
    {
        SymbolNode symbol => symbol.Role == SymbolRole.Digit,
        ScriptNode script => IsDigit(script.Base),
        AccentNode accent => IsDigit(accent.Base),
        _ => false,
    };

    /// <summary>Espaço antes e depois do nome de uma função (sen x, 2 cos t), em tamanhos de letra.</summary>
    private const double FunctionSpaceBefore = 0.08;
    private const double FunctionSpaceAfter = 0.17;

    /// <summary>
    /// Nome de função (sen, cos, tg, log, ln): em pé, na grafia brasileira, com um pouco de espaço antes e
    /// depois. Sem o espaço de depois quando o nome leva expoente ou índice (sen²x, log₂8): ele vem depois.
    /// </summary>
    private Box LayoutFunction(SymbolNode function, double size, bool spaceAfter)
    {
        string name = brazilianNames ? MathFunctions.DisplayName(function.Value) : function.Value;
        GlyphExtent metrics = _measurer.Measure(name, size, GlyphStyle.Upright);
        double before = FunctionSpaceBefore * size;
        var box = new Box(before + metrics.Width + (spaceAfter ? FunctionSpaceAfter * size : 0), metrics.Ascent, metrics.Descent);
        box.Glyphs.Add(new PlacedGlyph(name, before, 0, size, GlyphStyle.Upright, metrics, function.Strokes));
        return box;
    }

    private Box LayoutSymbol(SymbolNode symbol, double size)
    {
        if (symbol.Role == SymbolRole.Function)
        {
            return LayoutFunction(symbol, size, spaceAfter: true);
        }

        if (symbol.Role == SymbolRole.NumberSet)
        {
            string set = SymbolRoles.NumberSetSymbol(symbol.Value);
            GlyphExtent extent = _measurer.Measure(set, size, GlyphStyle.Upright);
            var setBox = new Box(extent.Width, extent.Ascent, extent.Descent);
            setBox.Glyphs.Add(new PlacedGlyph(set, 0, 0, size, GlyphStyle.Upright, extent, symbol.Strokes));
            return setBox;
        }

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
        bool inIntegral = false;
        for (int i = 0; i < row.Children.Length; i++)
        {
            MathNode child = row.Children[i];
            if (child is SymbolNode { Value: "∫" } or ScriptNode { Base: SymbolNode { Value: "∫" } })
            {
                inIntegral = true;
            }
            else if (child is SymbolNode { Role: SymbolRole.Relation or SymbolRole.Arrow })
            {
                inIntegral = false;
            }
            else if (inIntegral && child is SymbolNode { Value: "d" } && i + 1 < row.Children.Length
                && row.Children[i + 1] is SymbolNode { Role: SymbolRole.Identifier }
                && (i + 2 == row.Children.Length || row.Children[i + 2] is SymbolNode { Role: not SymbolRole.Identifier }))
            {
                // Espaço fino antes do diferencial, mantendo as duas letras juntas.
                result.Width += size / 6;
                inIntegral = false;
            }

            // Muda só o glifo entre algarismos, preservando os traços associados e o conteúdo da árvore.
            if (decimalSeparator is not null && child is SymbolNode { Value: "," or "." } separator
                && IsDigit(row.Children, i - 1) && IsDigit(row.Children, i + 1))
            {
                child = separator with { Value = decimalSeparator };
            }

            result.Append(LayoutNode(child, size), result.Width, 0);

            // Vírgula: sem espaço entre algarismos (3,14, a vírgula decimal); depois dela, espaço quando separa
            // (P(2, 3), [a, b]). Ponto e vírgula sempre separa.
            if (child is SymbolNode { Value: ";" }
                || (child is SymbolNode { Value: "," } && !(IsDigit(row.Children, i - 1) && IsDigit(row.Children, i + 1))))
            {
                result.Width += SeparatorSpace * size;
            }

            // Nome de função colado ao parêntese: cotg(x), sem o espaço de depois do nome.
            bool function = child is SymbolNode { Role: SymbolRole.Function } or ScriptNode { Base: SymbolNode { Role: SymbolRole.Function } };
            if (function && i + 1 < row.Children.Length && row.Children[i + 1] is SymbolNode { Value: "(" or "[" })
            {
                result.Width -= FunctionSpaceAfter * size;
            }
        }

        return result;
    }

    /// <summary>Operadores grandes, centrados no eixo da expressão.</summary>
    private const double BigOperatorScale = 1.3;

    private Box LayoutBigOperator(ScriptNode? script, SymbolNode sign, double size)
    {
        double signSize = size * BigOperatorScale;
        GlyphExtent extent = _measurer.Measure(sign.Value, signSize, GlyphStyle.Upright);
        var signBox = new Box(extent.Width, extent.Ascent, extent.Descent);
        double axis = -AxisHeight * size;

        // O sinal fica centrado no eixo da expressão.
        double baseline = axis + ((extent.Ascent - extent.Descent) / 2);
        signBox.Glyphs.Add(new PlacedGlyph(sign.Value, 0, 0, signSize, GlyphStyle.Upright, extent, sign.Strokes));
        Box? over = script?.Superscript is null ? null : LayoutNode(script.Superscript, size * ScriptScale);
        Box? under = script?.Subscript is null ? null : LayoutNode(script.Subscript, size * ScriptScale);
        double width = Math.Max(extent.Width, Math.Max(over?.Width ?? 0, under?.Width ?? 0));
        double gap = 0.1 * size;

        var result = new Box(0, 0, 0);
        if (sign.Value == "∫")
        {
            // Os limites ficam à direita, junto às pontas da haste.
            result.Append(signBox, 0, baseline);
            double x = extent.Width + gap;
            if (over is not null)
            {
                result.Append(over, x, baseline - extent.Ascent + (over.Ascent / 2));
            }

            if (under is not null)
            {
                result.Append(under, x, baseline + extent.Descent + (under.Ascent / 2));
            }

            result.Width += 0.15 * size;
            return result;
        }

        result.Append(signBox, (width - extent.Width) / 2, baseline);
        if (over is not null)
        {
            result.Append(over, (width - over.Width) / 2, baseline - extent.Ascent - gap - over.Descent);
        }

        if (under is not null)
        {
            result.Append(under, (width - under.Width) / 2, baseline + extent.Descent + gap + under.Ascent);
        }

        result.Width = width + (0.15 * size);
        return result;
    }

    private Box LayoutScript(ScriptNode script, double size)
    {
        if (script.Base is SymbolNode { Value: "Σ" or "∏" or "∫" } sign)
        {
            return LayoutBigOperator(script, sign, size);
        }

        bool function = script.Base is SymbolNode { Role: SymbolRole.Function };
        Box result = function
            ? LayoutFunction((SymbolNode)script.Base, size, spaceAfter: false)
            : LayoutNode(script.Base, size);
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

        result.Width = width + (function ? FunctionSpaceAfter * size : 0);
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
    /// <summary>
    /// Sistema: as linhas uma embaixo da outra, centradas no eixo da expressão, com o primeiro "=" (ou outra
    /// relação) de cada uma na mesma coluna; linha sem relação fica à esquerda. A chave "{" à esquerda tem a
    /// altura de todas elas.
    /// </summary>
    private Box LayoutSystem(SystemNode system, double size)
    {
        List<Box> lines = [.. system.Lines.Select(l => LayoutNode(l, size))];
        double gap = 0.3 * size;
        double total = lines.Sum(l => l.Ascent + l.Descent) + (gap * Math.Max(0, lines.Count - 1));
        double top = (-AxisHeight * size) - (total / 2);

        // A chave: o glifo "{" esticado pela altura (a fonte do tamanho que cobre todas as linhas).
        GlyphExtent unit = _measurer.Measure("{", size, GlyphStyle.Upright);
        double braceSize = size * total / Math.Max(unit.Ascent + unit.Descent, 1e-9);
        GlyphExtent brace = _measurer.Measure("{", braceSize, GlyphStyle.Upright);
        var result = new Box(0, 0, 0);
        result.Glyphs.Add(new PlacedGlyph("{", 0, top + brace.Ascent, braceSize, GlyphStyle.Upright, brace, system.BraceStrokes));
        double x = brace.Width + (0.15 * size);
        double[] before = [.. system.Lines.Select(l => WidthBeforeRelation(l, size) ?? 0)];
        double column = before.Max();
        double y = top;
        for (int i = 0; i < lines.Count; i++)
        {
            double shift = WidthBeforeRelation(system.Lines[i], size) is null ? 0 : column - before[i];
            result.Append(lines[i], x + shift, y + lines[i].Ascent);
            y += lines[i].Ascent + lines[i].Descent + gap;
        }

        result.Append(new Box(brace.Width, -top, top + total), 0, 0);
        return result;
    }

    /// <summary>
    /// Acento: barra ou seta sobre a base, da largura dela (no mínimo a de uma letra, para "i" e "1"). Sobre
    /// letra sem haste (x, v, a) a marca fica logo acima da altura do x; sobre maiúsculas, algarismos e letras
    /// com haste, acima deles. Em letra inclinada, a marca vai um pouco para a direita, como a letra.
    /// </summary>
    private Box LayoutAccent(AccentNode accent, double size)
    {
        Box content = LayoutNode(accent.Base, size);
        double thickness = RuleThickness * size;
        bool letter = accent.Base is SymbolNode { Role: SymbolRole.Identifier };
        double inkTop = accent.Base is SymbolNode { Role: SymbolRole.Identifier, Value: [char c] } && ShortLetters.Contains(c)
            ? 0.5 * size
            : content.Ascent;
        double y = -(inkTop + (0.14 * size));
        double width = Math.Max(content.Width - (0.08 * size), 0.45 * size);
        double center = (content.Width / 2) + (letter ? 0.06 * size : 0);
        double offset = Math.Max(0, (width / 2) - center);
        double left = offset + center - (width / 2), right = offset + center + (width / 2);

        var result = new Box(0, 0, 0);
        result.Append(content, offset, 0);
        double head = 0;
        if (accent.Kind == AccentKind.Arrow)
        {
            head = 0.09 * size;
            result.Paths.Add(new PlacedPath([(left, y), (right, y)], thickness, accent.AccentStrokes, "→"));
            result.Paths.Add(new PlacedPath(
                [(right - (0.16 * size), y - head), (right, y), (right - (0.16 * size), y + head)], thickness, accent.AccentStrokes, "→"));
        }
        else if (accent.Kind == AccentKind.Arc)
        {
            // Arco raso sobre a base, com as pontas um pouco abaixo do meio.
            head = 0.06 * size;
            const int Steps = 16;
            result.Paths.Add(new PlacedPath(
                [.. Enumerable.Range(0, Steps + 1).Select(i =>
                {
                    double t = (double)i / Steps;
                    return (left + ((right - left) * t), y + head - (2 * head * Math.Sin(Math.PI * t)));
                })],
                thickness, accent.AccentStrokes, "⌒"));
        }
        else
        {
            result.Rules.Add(new PlacedRule(left, y - (thickness / 2), right - left, thickness, accent.AccentStrokes));
        }

        result.Append(new Box(right + (0.04 * size), -y + head + thickness, 0), 0, 0);
        return result;
    }

    /// <summary>
    /// Matriz: cada coluna com a largura da célula mais larga, células centradas, o bloco centrado no eixo da
    /// expressão e os delimitadores desenhados em traços, esticados até a altura do bloco.
    /// </summary>
    private Box LayoutMatrix(MatrixNode matrix, double size)
    {
        Box[][] cells = [.. matrix.Rows.Select(r => r.Select(c => LayoutNode(c, size)).ToArray())];
        int columns = matrix.Columns;
        double[] widths = [.. Enumerable.Range(0, columns).Select(c => cells.Max(r => r[c].Width))];
        double[] ascents = [.. cells.Select(r => r.Max(c => c.Ascent))];
        double[] descents = [.. cells.Select(r => r.Max(c => c.Descent))];
        double columnGap = 0.8 * size, rowGap = 0.3 * size, pad = 0.12 * size;
        double total = ascents.Sum() + descents.Sum() + (rowGap * Math.Max(0, cells.Length - 1));
        double top = (-AxisHeight * size) - (total / 2);
        double delimiter = matrix.Delimiter switch
        {
            MatrixDelimiter.None => 0,
            MatrixDelimiter.Bars => 0.12 * size,
            _ => 0.24 * size,
        };

        var result = new Box(0, 0, 0);
        double x0 = delimiter + pad;
        double y = top;
        for (int r = 0; r < cells.Length; r++)
        {
            double x = x0;
            for (int c = 0; c < columns; c++)
            {
                result.Append(cells[r][c], x + ((widths[c] - cells[r][c].Width) / 2), y + ascents[r]);
                x += widths[c] + columnGap;
            }

            y += ascents[r] + descents[r] + rowGap;
        }

        double right = x0 + widths.Sum() + (columnGap * Math.Max(0, columns - 1)) + pad;
        double low = top + total + (0.05 * size);
        double high = top - (0.05 * size);
        AddDelimiter(result, matrix.Delimiter, left: true, 0.04 * size, delimiter, high, low, size, matrix.LeftStrokes);
        AddDelimiter(result, matrix.Delimiter, left: false, right, delimiter, high, low, size, matrix.RightStrokes);
        result.Append(new Box(right + delimiter + (0.04 * size), -high, low), 0, 0);
        return result;
    }

    /// <summary>Delimitador esticado entre <paramref name="top"/> e <paramref name="bottom"/>, na faixa que começa em <paramref name="x"/>.</summary>
    private static void AddDelimiter(Box box, MatrixDelimiter kind, bool left, double x, double width, double top, double bottom, double size, ImmutableArray<StrokeId> strokes)
    {
        double thickness = RuleThickness * size;
        switch (kind)
        {
            case MatrixDelimiter.Brackets:
                double inner = left ? x + width : x, outer = left ? x + (0.06 * size) : x + width - (0.06 * size);
                box.Paths.Add(new PlacedPath([(inner, top), (outer, top), (outer, bottom), (inner, bottom)], thickness, strokes, left ? "[" : "]"));
                break;
            case MatrixDelimiter.Parentheses:
                const int Steps = 24;
                box.Paths.Add(new PlacedPath(
                    [.. Enumerable.Range(0, Steps + 1).Select(i =>
                    {
                        double t = (double)i / Steps;
                        double bulge = (width - (0.06 * size)) * Math.Sin(Math.PI * t);
                        return (left ? x + width - bulge : x + bulge, top + ((bottom - top) * t));
                    })],
                    thickness, strokes, left ? "(" : ")"));
                break;
            case MatrixDelimiter.Bars:
                double bar = x + (width / 2);
                box.Paths.Add(new PlacedPath([(bar, top), (bar, bottom)], thickness, strokes, "|"));
                break;
        }
    }

    /// <summary>Índices à esquerda, menores e alinhados à direita, colados à base (¹⁴₆C).</summary>
    private Box LayoutPrescript(PrescriptNode prescript, double size)
    {
        Box? sup = prescript.Superscript is null ? null : LayoutNode(prescript.Superscript, size * ScriptScale);
        Box? sub = prescript.Subscript is null ? null : LayoutNode(prescript.Subscript, size * ScriptScale);
        double width = Math.Max(sup?.Width ?? 0, sub?.Width ?? 0);
        var result = new Box(0, 0, 0);
        if (sup is not null)
        {
            result.Append(sup, width - sup.Width, -SuperscriptRise * size);
        }

        if (sub is not null)
        {
            result.Append(sub, width - sub.Width, SubscriptDrop * size);
        }

        result.Append(LayoutNode(prescript.Base, size), width + (0.04 * size), 0);
        return result;
    }

    /// <summary>
    /// Base com condições em cima e embaixo, menores e centradas. Uma seta (→, ←, ⇌) estica até cobrir a
    /// condição mais larga; ela é desenhada em traços, nos dois estilos.
    /// </summary>
    private Box LayoutStack(StackNode stack, double size)
    {
        Box? over = stack.Over is null ? null : LayoutNode(stack.Over, size * ScriptScale);
        Box? under = stack.Under is null ? null : LayoutNode(stack.Under, size * ScriptScale);
        double content = Math.Max(over?.Width ?? 0, under?.Width ?? 0);
        double gap = 0.08 * size;

        Box baseBox;
        double top, bottom;
        if (stack.Base is SymbolNode { Value: "→" or "←" or "⇌" } arrow)
        {
            baseBox = LayoutArrow(arrow, size, Math.Max(0.9 * size, content + (0.3 * size)));
            double axis = -AxisHeight * size;
            (top, bottom) = (axis - (0.2 * size), axis + (0.2 * size));
        }
        else
        {
            baseBox = LayoutNode(stack.Base, size);
            (top, bottom) = (-baseBox.Ascent, baseBox.Descent);
        }

        double width = Math.Max(baseBox.Width, content);
        var result = new Box(0, 0, 0);
        result.Append(baseBox, (width - baseBox.Width) / 2, 0);
        if (over is not null)
        {
            result.Append(over, (width - over.Width) / 2, top - gap - over.Descent);
        }

        if (under is not null)
        {
            result.Append(under, (width - under.Width) / 2, bottom + gap + under.Ascent);
        }

        result.Width = width;
        return result;
    }

    /// <summary>Seta de reação desenhada em traços, com o corpo de <paramref name="length"/> e o espaço de seta dos lados.</summary>
    private static Box LayoutArrow(SymbolNode arrow, double size, double length)
    {
        double space = 0.3 * size, thickness = RuleThickness * size;
        double y = -AxisHeight * size, head = 0.16 * size, barb = 0.09 * size;
        double x0 = space, x1 = space + length;
        var box = new Box(length + (2 * space), -(y - (0.2 * size)), 0);
        ImmutableArray<StrokeId> strokes = arrow.Strokes;
        switch (arrow.Value)
        {
            case "→":
                box.Paths.Add(new PlacedPath([(x0, y), (x1, y)], thickness, strokes, arrow.Value));
                box.Paths.Add(new PlacedPath([(x1 - head, y - barb), (x1, y), (x1 - head, y + barb)], thickness, strokes, arrow.Value));
                break;
            case "←":
                box.Paths.Add(new PlacedPath([(x1, y), (x0, y)], thickness, strokes, arrow.Value));
                box.Paths.Add(new PlacedPath([(x0 + head, y - barb), (x0, y), (x0 + head, y + barb)], thickness, strokes, arrow.Value));
                break;
            default:
                double upper = y - (0.07 * size), lower = y + (0.07 * size);
                box.Paths.Add(new PlacedPath([(x0, upper), (x1, upper), (x1 - head, upper - barb)], thickness, strokes, arrow.Value));
                box.Paths.Add(new PlacedPath([(x1, lower), (x0, lower), (x0 + head, lower + barb)], thickness, strokes, arrow.Value));
                break;
        }

        return box;
    }

    /// <summary>Letras sem haste, cujo alto fica na altura do x.</summary>
    private const string ShortLetters = "acemnorsuvwxzαγεηικμνπρστυω";

    /// <summary>
    /// Raiz: o sinal (ponta curta, descida até embaixo e subida até o traço de cima) cresce com o radicando, e
    /// o traço de cima o cobre inteiro. O índice, menor, fica no canto acima da ponta; se for largo, empurra o
    /// sinal para a direita.
    /// </summary>
    private Box LayoutRoot(RootNode root, double size)
    {
        Box radicand = LayoutNode(root.Radicand, size);
        double thickness = RuleThickness * size;
        double top = -(radicand.Ascent + (0.12 * size) + (thickness / 2));
        // A descida de um símbolo comum vale 0,22; a raiz desce só um pouco abaixo da linha de base dele.
        double bottom = Math.Max(0.05 * size, radicand.Descent - (0.17 * size));
        double height = bottom - top;
        double tickY = top + (0.62 * height);
        double hookX = 0.30 * size;
        double riseX = hookX + (0.12 * size) + (0.10 * height);
        double contentX = riseX + (0.08 * size);

        var result = new Box(0, 0, 0);
        double shift = 0;
        if (root.Index is not null)
        {
            Box index = LayoutNode(root.Index, size * IndexScale);
            double room = hookX - (0.04 * size);
            shift = Math.Max(0, index.Width - room);
            result.Append(index, shift + room - index.Width, tickY - (0.12 * size) - index.Descent);
        }

        result.Append(radicand, shift + contentX, 0);
        double barEnd = shift + contentX + radicand.Width + (0.04 * size);
        result.Paths.Add(new PlacedPath(
        [
            (shift, tickY),
            (shift + (0.10 * size), tickY - (0.06 * size)),
            (shift + hookX, bottom),
            (shift + riseX, top),
            (barEnd, top),
        ], thickness, root.RadicalStrokes, "√"));
        result.Append(new Box(barEnd + (0.06 * size), -top + thickness, bottom + (thickness / 2)), 0, 0);
        return result;
    }

    /// <summary>Largura do que vem antes da primeira relação da linha, ou nulo se ela não tem relação.</summary>
    private double? WidthBeforeRelation(MathNode line, double size)
    {
        ImmutableArray<MathNode> children = line is RowNode row ? row.Children : [line];
        int index = children.IndexOf(children.FirstOrDefault(c => c is SymbolNode { Role: SymbolRole.Relation })!);
        return index < 0 ? null : LayoutRow(new RowNode(children[..index]), size).Width;
    }

    private sealed class Box(double width, double ascent, double descent)
    {
        public double Width { get; set; } = width;

        public double Ascent { get; private set; } = ascent;

        public double Descent { get; private set; } = descent;

        public List<PlacedGlyph> Glyphs { get; } = [];

        public List<PlacedRule> Rules { get; } = [];

        public List<PlacedPath> Paths { get; } = [];

        public void Append(Box child, double dx, double dy)
        {
            Glyphs.AddRange(child.Glyphs.Select(g => g with { X = g.X + dx, BaselineY = g.BaselineY + dy }));
            Rules.AddRange(child.Rules.Select(r => r with { X = r.X + dx, Y = r.Y + dy }));
            Paths.AddRange(child.Paths.Select(p => p with { Points = [.. p.Points.Select(q => (q.X + dx, q.Y + dy))] }));
            Ascent = Math.Max(Ascent, child.Ascent - dy);
            Descent = Math.Max(Descent, child.Descent + dy);
            Width = Math.Max(Width, dx + child.Width);
        }
    }
}
