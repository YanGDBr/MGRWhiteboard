using System.Text.RegularExpressions;

using MGR.Core.Expressions;

namespace MGR.Recognition.SecondOpinion;

/// <summary>
/// Converte o LaTeX dos leitores externos na árvore do app, pelo mesmo analisador das fórmulas digitadas. Antes tira
/// o que só muda a aparência (\left, \mathrm, espaços) e troca os comandos que o analisador não conhece.
/// </summary>
public static partial class LatexReading
{
    private static readonly (string From, string To)[] Commands =
    [
        (@"\rightleftharpoons", "⇌"), (@"\leftrightharpoons", "⇌"), (@"\rightarrow", "→"), (@"\longrightarrow", "→"), (@"\to", "→"),
        (@"\leftarrow", "←"), (@"\Rightarrow", "⇒"), (@"\uparrow", "↑"), (@"\downarrow", "↓"), (@"\div", "÷"), (@"\le", "≤"),
        (@"\ge", "≥"), (@"\ne", "≠"), (@"\prime", "'"), (@"\lbrack", "["), (@"\rbrack", "]"), (@"\vert", "|"), (@"\mid", "|"),
    ];

    public static MathNode? TryParse(string? latex)
    {
        if (string.IsNullOrWhiteSpace(latex))
        {
            return null;
        }

        string text = Clean(latex);
        return MathTextParser.TryParse(text, out MathNode? node, out string? _) ? node : null;
    }

    /// <summary>Texto canônico de uma leitura, para comparar leitores que escrevem o mesmo LaTeX de jeitos diferentes.</summary>
    public static string? Canonical(string? latex) => TryParse(latex) is { } node ? MathText.Format(node) : null;

    internal static string Clean(string latex)
    {
        string text = Styling().Replace(latex, "$1");
        text = Sizing().Replace(text, "");
        text = Spacing().Replace(text, " ");
        foreach ((string from, string to) in Commands)
        {
            text = Regex.Replace(text, Regex.Escape(from) + @"(?![a-zA-Z])", to);
        }

        return text.Trim();
    }

    // \mathrm{d}, \mathit{x}, \text{mol}, \operatorname{sen}: fica só o conteúdo.
    [GeneratedRegex(@"\\(?:mathrm|mathit|mathbf|text|textrm|operatorname|boldsymbol|mathnormal)\s*\{([^{}]*)\}")]
    private static partial Regex Styling();

    [GeneratedRegex(@"\\(?:left|right|big|Big|bigg|Bigg)(?![a-zA-Z])|\\displaystyle|\\limits")]
    private static partial Regex Sizing();

    [GeneratedRegex(@"\\[,;:! ]|~|\\quad|\\qquad")]
    private static partial Regex Spacing();
}
