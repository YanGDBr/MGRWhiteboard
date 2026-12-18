namespace MGR.Core.Expressions;

/// <summary>Classifica símbolos pelo significado que têm na expressão.</summary>
public static class SymbolRoles
{
    /// <summary>Letra de um conjunto numérico escrito com duas hastes (ℝ → R), ou nulo.</summary>
    public static string? NumberSetLetter(string value) => value switch
    {
        "ℕ" => "N",
        "ℤ" => "Z",
        "ℚ" => "Q",
        "ℝ" => "R",
        "ℂ" => "C",
        _ => null,
    };

    /// <summary>Como desenhar o conjunto numérico de uma letra (R → ℝ).</summary>
    public static string NumberSetSymbol(string letter) => letter switch
    {
        "N" => "ℕ",
        "Z" => "ℤ",
        "Q" => "ℚ",
        "R" => "ℝ",
        "C" => "ℂ",
        _ => letter,
    };

    public static SymbolRole Of(string value) => value switch
    {
        "=" or "<" or ">" or "≤" or "≥" or "≠" => SymbolRole.Relation,
        "→" or "←" or "⇀" or "↽" or "⇒" or "⇌" => SymbolRole.Arrow,
        "(" or ")" or "[" or "]" or "∞" or "Σ" or "∫" => SymbolRole.Other,
        // Pertinência e inclusão são relações; união e interseção, operadores (o padrão); vazio, quantificadores e
        // as chaves de conjunto ficam sem espaço de operador.
        "∈" or "∉" or "⊂" or "⊄" or "⊃" or "⊆" or "⊇" => SymbolRole.Relation,
        "∅" or "∀" or "∃" or "{" or "}" => SymbolRole.Other,
        // Geometria: congruência, semelhança, paralelismo, perpendicularismo, aproximação, proporção e equivalência
        // são relações; o "⇔" é seta; o ângulo fica colado às letras (∠ABC).
        "≅" or "∼" or "∥" or "⊥" or "≈" or "∝" or "≡" => SymbolRole.Relation,
        "⇔" => SymbolRole.Arrow,
        "∠" => SymbolRole.Other,
        // Fatorial e reticências ficam colados.
        "!" or "…" => SymbolRole.Other,
        // Delimitadores do módulo, vírgula decimal, ponto, ponto e vírgula, porcentagem e grau: sem espaço de operador.
        "|" or "," or "." or ";" or "%" or "°" or "↑" or "↓" => SymbolRole.Other,
        { Length: > 0 } when value.All(char.IsAsciiDigit) => SymbolRole.Digit,
        _ when MathFunctions.IsFunction(value) => SymbolRole.Function,
        { Length: > 0 } when value.All(char.IsLetter) => SymbolRole.Identifier,
        _ => SymbolRole.Operator,
    };
}