using System.Collections.Frozen;

namespace MGR.Core.Expressions;

/// <summary>
/// Funções com nome (seno, cosseno, logaritmo...). O significado guardado é o nome do LaTeX (<c>sin</c>,
/// <c>tan</c>, <c>csc</c>); a grafia brasileira (sen, tg, cossec) é só a aparência, como manda a regra de
/// separar significado e aparência.
/// </summary>
public static class MathFunctions
{
    private static readonly FrozenDictionary<string, string> s_display = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sin"] = "sen",
        ["cos"] = "cos",
        ["tan"] = "tg",
        ["cot"] = "cotg",
        ["sec"] = "sec",
        ["csc"] = "cossec",
        ["log"] = "log",
        ["ln"] = "ln",
        ["det"] = "det",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> s_spellings = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sen"] = "sin",
        ["sin"] = "sin",
        ["cos"] = "cos",
        ["tg"] = "tan",
        ["tan"] = "tan",
        ["cotg"] = "cot",
        ["cot"] = "cot",
        ["sec"] = "sec",
        ["cossec"] = "csc",
        ["cosec"] = "csc",
        ["csc"] = "csc",
        ["log"] = "log",
        ["ln"] = "ln",
        ["det"] = "det",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Grafias aceitas, da mais longa para a mais curta (cossec antes de cos, cotg antes de cot).</summary>
    public static IReadOnlyList<string> Spellings { get; } = [.. s_spellings.Keys.OrderByDescending(s => s.Length).ThenBy(s => s, StringComparer.Ordinal)];

    /// <summary>O valor é o significado de uma função com nome.</summary>
    public static bool IsFunction(string value) => s_display.ContainsKey(value);

    /// <summary>Como a função é escrita no Brasil (sen para <c>sin</c>).</summary>
    public static string DisplayName(string meaning) => s_display.GetValueOrDefault(meaning, meaning);

    /// <summary>Significado de uma grafia (sen, sin, tg, tan...), ou nulo se não for função.</summary>
    public static string? MeaningOf(string spelling) => s_spellings.GetValueOrDefault(spelling);
}
