using System.Text;
using System.Text.RegularExpressions;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.Core.Search;

/// <summary>O que foi achado: uma fórmula convertida, um texto, um rótulo ou um lugar marcado.</summary>
public enum SearchHitKind
{
    Expression,
    Text,
    Label,
    Place,
}

/// <summary>Um resultado da busca: a área na lousa e o texto em que a busca bateu.</summary>
public sealed record SearchHit(Bounds Area, SearchHitKind Kind, string Text);

/// <summary>
/// Busca na lousa (U15): acha as fórmulas convertidas pelo significado (a árvore), os textos e fórmulas digitados,
/// os rótulos de vetores, ângulos e circuitos e os nomes dos lugares. A comparação é tolerante ao jeito de digitar:
/// "H2O" acha H₂O, "x^2" acha x², "v0" acha v₀ e "delta s" acha Δs; sem acentos e sem diferenciar maiúsculas,
/// a não ser que se peça. Os resultados saem na ordem de leitura (de cima para baixo, da esquerda para a direita).
/// </summary>
public static partial class BoardSearch
{
    private static readonly (string Name, char Lower, char Upper)[] Greek =
    [
        ("alpha", 'α', 'Α'), ("beta", 'β', 'Β'), ("gamma", 'γ', 'Γ'), ("delta", 'δ', 'Δ'), ("epsilon", 'ε', 'Ε'),
        ("zeta", 'ζ', 'Ζ'), ("eta", 'η', 'Η'), ("theta", 'θ', 'Θ'), ("iota", 'ι', 'Ι'), ("kappa", 'κ', 'Κ'),
        ("lambda", 'λ', 'Λ'), ("mu", 'μ', 'Μ'), ("nu", 'ν', 'Ν'), ("xi", 'ξ', 'Ξ'), ("omicron", 'ο', 'Ο'),
        ("pi", 'π', 'Π'), ("rho", 'ρ', 'Ρ'), ("sigma", 'σ', 'Σ'), ("tau", 'τ', 'Τ'), ("upsilon", 'υ', 'Υ'),
        ("phi", 'φ', 'Φ'), ("chi", 'χ', 'Χ'), ("psi", 'ψ', 'Ψ'), ("omega", 'ω', 'Ω'),
        // Nomes em português.
        ("teta", 'θ', 'Θ'), ("ômega", 'ω', 'Ω'), ("fi", 'φ', 'Φ'),
    ];

    private const string Subscripts = "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎ₐₑₒₓₔₕₖₗₘₙₚₛₜᵢⱼᵣᵤᵥ";
    private const string SubscriptBase = "0123456789+-=()aeoxəhklmnpstijruv";
    private const string Superscripts = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ⁿⁱ";
    private const string SuperscriptBase = "0123456789+-=()ni";

    /// <summary>Procura o texto na lousa. Busca vazia (ou só com espaços e sinais de formatação) não acha nada.</summary>
    public static IReadOnlyList<SearchHit> Find(BoardDocument document, string query, bool matchCase = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        string wanted = Normalize(query ?? string.Empty, matchCase);
        if (wanted.Length == 0)
        {
            return [];
        }

        var hits = new List<SearchHit>();
        void Check(string text, Bounds area, SearchHitKind kind)
        {
            if (!area.IsEmpty && Normalize(text, matchCase).Contains(wanted, StringComparison.Ordinal))
            {
                hits.Add(new SearchHit(area, kind, text));
            }
        }

        foreach (ConvertedExpression expression in document.Expressions)
        {
            Check(MathText.Format(expression.Root), expression.InkBounds, SearchHitKind.Expression);
        }

        foreach (BoardItem item in document.Items)
        {
            switch (item)
            {
                case TextItem text:
                    Check(text.Text, text.Bounds, SearchHitKind.Text);
                    break;
                case VectorItem vector when vector.Label.Length > 0:
                    Check(vector.Label, vector.Bounds, SearchHitKind.Label);
                    break;
                case AngleItem angle when angle.Label.Length > 0:
                    Check(angle.Label, angle.Bounds, SearchHitKind.Label);
                    break;
                case CircuitItem circuit:
                    foreach (CircuitComponent component in circuit.Components.Where(c => c.Label.Length > 0))
                    {
                        Check(component.Label, circuit.Bounds, SearchHitKind.Label);
                    }

                    break;
            }
        }

        foreach (BoardPlace place in document.Places)
        {
            Check(place.Name, place.Area, SearchHitKind.Place);
        }

        // Um circuito com vários rótulos iguais aparece uma vez só.
        return [.. hits.Distinct().OrderBy(h => Math.Round(h.Area.Top / 20)).ThenBy(h => h.Area.Left)];
    }

    /// <summary>
    /// Forma de comparar: índices e expoentes viram o caractere comum, nomes de letras gregas viram a letra, e somem
    /// os sinais de formatação (^, _, chaves, comandos do LaTeX) e os espaços. Sem <paramref name="matchCase"/>, tudo
    /// em minúsculas.
    /// </summary>
    public static string Normalize(string text, bool matchCase = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var plain = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            int sub = Subscripts.IndexOf(c, StringComparison.Ordinal);
            int sup = Superscripts.IndexOf(c, StringComparison.Ordinal);
            plain.Append(sub >= 0 ? SubscriptBase[sub] : sup >= 0 ? SuperscriptBase[sup] : c switch
            {
                '−' or '–' => '-',
                '·' or '⋅' => '*',
                _ => c,
            });
        }

        string result = matchCase ? plain.ToString() : plain.ToString().ToLowerInvariant();
        result = GreekName().Replace(result, match =>
        {
            string name = match.Groups["name"].Value;
            (string _, char lower, char upper) = Greek.First(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
            return (matchCase && char.IsUpper(name[0]) ? upper : lower).ToString();
        });
        result = LatexCommand().Replace(result, string.Empty);
        result = Formatting().Replace(result, string.Empty);

        // Sem acentos ("exercicio" acha "Exercício"); as letras gregas não têm acento e ficam como estão.
        var bare = new StringBuilder(result.Length);
        foreach (char c in result.Normalize(NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                bare.Append(c);
            }
        }

        return bare.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"(?<![A-Za-z])\\?(?<name>alpha|beta|gamma|delta|epsilon|zeta|eta|theta|iota|kappa|lambda|mu|nu|xi|omicron|pi|rho|sigma|tau|upsilon|phi|chi|psi|omega|teta|ômega|fi)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GreekName();

    [GeneratedRegex(@"\\[A-Za-z]+")]
    private static partial Regex LatexCommand();

    [GeneratedRegex(@"[\s\\^_{}]")]
    private static partial Regex Formatting();
}
