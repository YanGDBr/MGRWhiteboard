using MGR.Recognition.Shapes;

namespace MGR.App;

/// <summary>
/// Os símbolos que o modo foco de "Minha caligrafia" pede primeiro (U6): os que mais aparecem em exatas, uns
/// 5 minutos de exemplos. As letras que só mudam no tamanho vêm em par (minúscula e maiúscula na mesma tela),
/// o que também ensina a régua de tamanho da pessoa. Os nomes são entradas da lista do painel.
/// </summary>
internal static class EssentialSymbols
{
    /// <summary>Quantos exemplos o modo foco pede de cada símbolo.</summary>
    public const int ExamplesEach = 3;

    /// <summary>Os passos do modo foco, na ordem: um símbolo, ou um par minúscula/maiúscula.</summary>
    public static IReadOnlyList<string[]> Steps { get; } =
    [
        .. Enumerable.Range(0, 10).Select(d => new[] { ShapeClasses.Digit(d) }),
        [ShapeClasses.X], ["y"], ["a"], ["b"], ["n"], ["m"], ["t"],
        ["c", "C"], ["s", "S"], ["v", "V"],
        ["P"], ["T"], ["F"], ["E"],
        [ShapeClasses.Plus], [ShapeClasses.HorizontalLine], [ShapeClasses.EqualsSign], ["("], [")"],
        ["Δ"], ["π"], ["θ"], ["λ"], ["α"], ["ω"],
    ];

    /// <summary>Todos os símbolos essenciais, na ordem dos passos.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Steps.SelectMany(step => step)];

    /// <summary>O símbolo já tem os exemplos que o modo foco pede.</summary>
    public static bool IsTaught(Func<string, int> count, string symbol) => count(symbol) >= ExamplesEach;
}
