using System.Text;

namespace MGR.Core.Expressions;

/// <summary>
/// Converte a árvore em texto linear, no estilo do LaTeX (ex.: <c>x^{2}+2x=3</c>).
/// Serve para testes, depuração e comparação de estruturas; não é formato de exportação.
/// </summary>
public static class MathText
{
    /// <summary>Marca provisória do fim do nome de uma função; vira espaço ou some no texto final.</summary>
    private const char FunctionEnd = '\u0001';

    public static string Format(MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var builder = new StringBuilder();
        Append(builder, node);

        // Depois do nome de uma função vai um espaço só quando vem uma letra (\sin x, mas \sin(x) e \log_{2}).
        // Entre dois caracteres que juntos seriam um atalho da digitação ("!=" é ≠), também: "3! = 6".
        var text = new StringBuilder(builder.Length);
        for (int i = 0; i < builder.Length; i++)
        {
            if (builder[i] != FunctionEnd)
            {
                if (text.Length > 0 && IsShortcut(text[^1], builder[i]))
                {
                    text.Append(' ');
                }

                text.Append(builder[i]);
            }
            else if (i + 1 < builder.Length && char.IsAsciiLetter(builder[i + 1]))
            {
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    private static void Append(StringBuilder builder, MathNode node)
    {
        switch (node)
        {
            case SymbolNode { Role: SymbolRole.Function } function:
                builder.Append('\\').Append(function.Value).Append(FunctionEnd);
                break;
            case SymbolNode { Role: SymbolRole.NumberSet } set:
                builder.Append(@"\mathbb{").Append(set.Value).Append('}');
                break;
            case SymbolNode { Value: "{" or "}" } brace:
                // Chave de conjunto: sem a barra, seria um grupo.
                builder.Append('\\').Append(brace.Value);
                break;
            case SymbolNode { Value: "∫" }:
                builder.Append(@"\int").Append(FunctionEnd);
                break;
            case SymbolNode symbol:
                builder.Append(symbol.Value);
                break;
            case RowNode row:
                foreach (MathNode child in row.Children)
                {
                    Append(builder, child);
                }

                break;
            case ScriptNode script:
                AppendGrouped(builder, script.Base, alwaysBrace: false);
                if (script.Subscript is not null)
                {
                    builder.Append('_');
                    AppendGrouped(builder, script.Subscript, alwaysBrace: true);
                }

                if (script.Superscript is not null)
                {
                    builder.Append('^');
                    AppendGrouped(builder, script.Superscript, alwaysBrace: true);
                }

                break;
            case BinomialNode binomial:
                builder.Append(@"\binom");
                AppendGrouped(builder, binomial.Top, alwaysBrace: true);
                AppendGrouped(builder, binomial.Bottom, alwaysBrace: true);
                break;
            case MatrixNode matrix:
                string environment = EnvironmentOf(matrix.Delimiter);
                builder.Append(@"\begin{").Append(environment).Append('}');
                for (int r = 0; r < matrix.Rows.Length; r++)
                {
                    if (r > 0)
                    {
                        builder.Append(@"\\");
                    }

                    for (int c = 0; c < matrix.Rows[r].Length; c++)
                    {
                        if (c > 0)
                        {
                            builder.Append('&');
                        }

                        Append(builder, matrix.Rows[r][c]);
                    }
                }

                builder.Append(@"\end{").Append(environment).Append('}');
                break;
            case PrescriptNode prescript:
                builder.Append("{}");
                if (prescript.Superscript is not null)
                {
                    builder.Append('^');
                    AppendGrouped(builder, prescript.Superscript, alwaysBrace: true);
                }

                if (prescript.Subscript is not null)
                {
                    builder.Append('_');
                    AppendGrouped(builder, prescript.Subscript, alwaysBrace: true);
                }

                AppendGrouped(builder, prescript.Base, alwaysBrace: false);
                break;
            case StackNode { Base: SymbolNode { Value: "→" or "←" or "⇌" } arrow } stack:
                builder.Append(arrow.Value switch
                {
                    "→" => @"\xrightarrow",
                    "←" => @"\xleftarrow",
                    _ => @"\xrightleftharpoons",
                });
                if (stack.Under is not null)
                {
                    builder.Append('[');
                    Append(builder, stack.Under);
                    builder.Append(']');
                }

                builder.Append('{');
                if (stack.Over is not null)
                {
                    Append(builder, stack.Over);
                }

                builder.Append('}');
                break;
            case StackNode stack:
                if (stack.Under is not null)
                {
                    builder.Append(@"\underset");
                    AppendGrouped(builder, stack.Under, alwaysBrace: true);
                    builder.Append('{');
                }

                if (stack.Over is not null)
                {
                    builder.Append(@"\overset");
                    AppendGrouped(builder, stack.Over, alwaysBrace: true);
                    AppendGrouped(builder, stack.Base, alwaysBrace: true);
                }
                else
                {
                    Append(builder, stack.Base);
                }

                if (stack.Under is not null)
                {
                    builder.Append('}');
                }

                break;
            case AccentNode accent:
                builder.Append(accent.Kind switch
                {
                    AccentKind.Arrow => @"\vec",
                    AccentKind.Arc => @"\overarc",
                    _ => @"\overline",
                });
                AppendGrouped(builder, accent.Base, alwaysBrace: true);
                break;
            case RootNode root:
                builder.Append(@"\sqrt");
                if (root.Index is not null)
                {
                    builder.Append('[');
                    Append(builder, root.Index);
                    builder.Append(']');
                }

                AppendGrouped(builder, root.Radicand, alwaysBrace: true);
                break;
            case SystemNode system:
                builder.Append(@"\begin{cases}");
                for (int i = 0; i < system.Lines.Length; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(@"\\");
                    }

                    Append(builder, system.Lines[i]);
                }

                builder.Append(@"\end{cases}");
                break;
            case FractionNode fraction:
                builder.Append(@"\frac");
                AppendGrouped(builder, fraction.Numerator, alwaysBrace: true);
                AppendGrouped(builder, fraction.Denominator, alwaysBrace: true);
                break;
            default:
                throw new NotSupportedException($"Nó desconhecido: {node.GetType().Name}");
        }
    }

    /// <summary>Par de caracteres que a digitação junta num símbolo só (ver o leitor de fórmulas).</summary>
    private static bool IsShortcut(char first, char second) => (first, second) is
        ('!', '=') or ('<', '=') or ('>', '=') or ('-', '>') or ('<', '-') or ('=', '>') or ('+', '-');

    /// <summary>Ambiente do LaTeX de cada delimitador de matriz.</summary>
    public static string EnvironmentOf(MatrixDelimiter delimiter) => delimiter switch
    {
        MatrixDelimiter.Parentheses => "pmatrix",
        MatrixDelimiter.Brackets => "bmatrix",
        MatrixDelimiter.Bars => "vmatrix",
        _ => "matrix",
    };

    private static void AppendGrouped(StringBuilder builder, MathNode node, bool alwaysBrace)
    {
        // Operador, relação ou seta com expoente vai entre chaves: sem elas, "≤^{2}" seria lido como índice à
        // esquerda do símbolo seguinte.
        bool brace = alwaysBrace || node is RowNode or FractionNode or RootNode
            or SymbolNode { Role: SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow };
        if (brace)
        {
            builder.Append('{');
        }

        Append(builder, node);
        if (brace)
        {
            builder.Append('}');
        }
    }
}
