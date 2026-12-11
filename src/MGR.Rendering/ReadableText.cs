using System.Globalization;
using System.Text;

using MGR.Core.Expressions;

namespace MGR.Rendering;

/// <summary>
/// Texto linear legível de uma expressão, para mensagens da interface (ex.: "x² + 2x = 3",
/// "x = 3/4", "H₂"). Diferente de <see cref="MathText"/>, que é o formato interno de comparação.
/// </summary>
public static class ReadableText
{
    private const string Superscripts = "⁰¹²³⁴⁵⁶⁷⁸⁹";
    private const string Subscripts = "₀₁₂₃₄₅₆₇₈₉";

    public static string Format(MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var text = new StringBuilder();
        Append(text, node);
        return text.ToString().Trim();
    }

    private static void Append(StringBuilder text, MathNode node)
    {
        switch (node)
        {
            case SymbolNode { Role: SymbolRole.NumberSet } set:
                text.Append(SymbolRoles.NumberSetSymbol(set.Value));
                break;
            case SymbolNode { Role: SymbolRole.Function } function:
                text.Append(MathFunctions.DisplayName(function.Value)).Append(' ');
                break;
            case ScriptNode { Base: SymbolNode { Role: SymbolRole.Function } function } script:
                text.Append(MathFunctions.DisplayName(function.Value));
                AppendScript(text, script.Subscript, Subscripts, "_");
                AppendScript(text, script.Superscript, Superscripts, "^");
                text.Append(' ');
                break;
            case SymbolNode { Role: SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow } op:
                text.Append(' ').Append(op.Value).Append(' ');
                break;
            case SymbolNode symbol:
                text.Append(symbol.Value);
                break;
            case RowNode row:
                foreach (MathNode child in row.Children)
                {
                    Append(text, child);
                }

                break;
            case ScriptNode script:
                Append(text, script.Base);
                AppendScript(text, script.Subscript, Subscripts, "_");
                AppendScript(text, script.Superscript, Superscripts, "^");
                break;
            case BinomialNode binomial:
                text.Append("C(").Append(Format(binomial.Top)).Append(", ").Append(Format(binomial.Bottom)).Append(')');
                break;
            case MatrixNode matrix:
                // [1 2; 3 4], com o delimitador da matriz (barras no determinante).
                (string open, string close) = matrix.Delimiter switch
                {
                    MatrixDelimiter.Parentheses => ("(", ")"),
                    MatrixDelimiter.Brackets => ("[", "]"),
                    MatrixDelimiter.Bars => ("|", "|"),
                    _ => ("", ""),
                };
                text.Append(open).Append(string.Join("; ", matrix.Rows.Select(r => string.Join(" ", r.Select(c => Format(c).Replace(" ", string.Empty, StringComparison.Ordinal))))))
                    .Append(close);
                break;
            case PrescriptNode prescript:
                AppendScript(text, prescript.Superscript, Superscripts, "^");
                AppendScript(text, prescript.Subscript, Subscripts, "_");
                Append(text, prescript.Base);
                break;
            case StackNode stack:
                Append(text, stack.Base);
                if (stack.Over is not null)
                {
                    text.Append("^(").Append(Format(stack.Over)).Append(')');
                }

                if (stack.Under is not null)
                {
                    text.Append("_(").Append(Format(stack.Under)).Append(')');
                }

                text.Append(' ');
                break;
            case AccentNode accent:
                // Cada caractere da base com a marca combinante: F⃗, x̄, A̅B̅.
                string mark = accent.Kind switch { AccentKind.Arrow => "\u20D7", AccentKind.Arc => "\u0311", _ => "\u0305" };
                string inner = Format(accent.Base).Replace(" ", string.Empty, StringComparison.Ordinal);
                foreach (string character in Elements(StringInfo.GetTextElementEnumerator(inner)))
                {
                    text.Append(character).Append(mark);
                }

                break;
            case RootNode root:
                string index = root.Index is null ? string.Empty : Format(root.Index).Replace(" ", string.Empty, StringComparison.Ordinal);
                text.Append(index switch
                {
                    "" => "√",
                    "3" => "∛",
                    "4" => "∜",
                    _ when index.All(char.IsAsciiDigit) => string.Concat(index.Select(c => Superscripts[c - '0'])) + "√",
                    _ => $"^({index})√",
                });
                AppendGrouped(text, root.Radicand);
                break;
            case SystemNode system:
                text.Append("{ ");
                for (int i = 0; i < system.Lines.Length; i++)
                {
                    if (i > 0)
                    {
                        text.Append(" ; ");
                    }

                    Append(text, system.Lines[i]);
                }

                break;
            case FractionNode fraction:
                AppendGrouped(text, fraction.Numerator);
                text.Append('/');
                AppendGrouped(text, fraction.Denominator);
                break;
        }
    }

    private static void AppendScript(StringBuilder text, MathNode? script, string digits, string fallback)
    {
        if (script is null)
        {
            return;
        }

        string inner = Format(script).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (inner.All(char.IsAsciiDigit))
        {
            text.Append(string.Concat(inner.Select(c => digits[c - '0'])));
        }
        else
        {
            text.Append(fallback).Append('(').Append(inner).Append(')');
        }
    }

    private static IEnumerable<string> Elements(TextElementEnumerator elements)
    {
        while (elements.MoveNext())
        {
            yield return elements.GetTextElement();
        }
    }

    private static void AppendGrouped(StringBuilder text, MathNode node)
    {
        string inner = Format(node);
        bool simple = node is SymbolNode or ScriptNode;
        text.Append(simple ? inner : $"({inner})");
    }
}
