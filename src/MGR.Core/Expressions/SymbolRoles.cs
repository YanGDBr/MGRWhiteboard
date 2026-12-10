namespace MGR.Core.Expressions;

/// <summary>Classifica símbolos pelo significado que têm na expressão.</summary>
public static class SymbolRoles
{
    public static SymbolRole Of(string value) => value switch
    {
        "=" or "<" or ">" or "≤" or "≥" or "≠" => SymbolRole.Relation,
        "→" or "←" or "⇀" or "↽" or "⇒" or "⇌" => SymbolRole.Arrow,
        "(" or ")" or "[" or "]" or "∞" or "Σ" => SymbolRole.Other,
        // Delimitadores do módulo, vírgula decimal, ponto, ponto e vírgula, porcentagem e grau: sem espaço de operador.
        "|" or "," or "." or ";" or "%" or "°" or "↑" or "↓" => SymbolRole.Other,
        { Length: > 0 } when value.All(char.IsAsciiDigit) => SymbolRole.Digit,
        _ when MathFunctions.IsFunction(value) => SymbolRole.Function,
        { Length: > 0 } when value.All(char.IsLetter) => SymbolRole.Identifier,
        _ => SymbolRole.Operator,
    };
}