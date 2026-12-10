using System.Collections.Immutable;
using System.Globalization;

namespace MGR.Core.Chemistry;

/// <summary>Famílias da tabela periódica (para as cores da tabela).</summary>
public enum ElementCategory
{
    AlkaliMetal,
    AlkalineEarthMetal,
    TransitionMetal,
    PostTransitionMetal,
    Metalloid,
    Nonmetal,
    Halogen,
    NobleGas,
    Lanthanide,
    Actinide,
}

/// <summary>
/// Elemento químico: número atômico, símbolo, massa atômica (para os elementos sem isótopo estável, o
/// número de massa do mais estável, entre colchetes na tela) e a casa na tabela periódica.
/// </summary>
/// <param name="Row">Linha na tabela desenhada: 1 a 7 nos períodos; 9 e 10 para lantanídeos e actinídeos (a 8 fica vazia).</param>
/// <param name="Column">Coluna na tabela desenhada, de 1 a 18 (o grupo, fora do bloco f).</param>
public sealed record ChemicalElement(int Number, string Symbol, double Mass, bool MassIsApproximate, int Period, int Row, int Column, ElementCategory Category)
{
    /// <summary>Massa como aparece na tabela: "55,845" ou "[98]".</summary>
    public string MassText(CultureInfo culture) =>
        MassIsApproximate ? $"[{Mass.ToString("0", culture)}]" : Mass.ToString("0.###", culture);
}

/// <summary>Os 118 elementos, na ordem do número atômico.</summary>
public static class PeriodicTable
{
    private static readonly string[] Symbols =
    [
        "H", "He",
        "Li", "Be", "B", "C", "N", "O", "F", "Ne",
        "Na", "Mg", "Al", "Si", "P", "S", "Cl", "Ar",
        "K", "Ca", "Sc", "Ti", "V", "Cr", "Mn", "Fe", "Co", "Ni", "Cu", "Zn", "Ga", "Ge", "As", "Se", "Br", "Kr",
        "Rb", "Sr", "Y", "Zr", "Nb", "Mo", "Tc", "Ru", "Rh", "Pd", "Ag", "Cd", "In", "Sn", "Sb", "Te", "I", "Xe",
        "Cs", "Ba", "La", "Ce", "Pr", "Nd", "Pm", "Sm", "Eu", "Gd", "Tb", "Dy", "Ho", "Er", "Tm", "Yb", "Lu",
        "Hf", "Ta", "W", "Re", "Os", "Ir", "Pt", "Au", "Hg", "Tl", "Pb", "Bi", "Po", "At", "Rn",
        "Fr", "Ra", "Ac", "Th", "Pa", "U", "Np", "Pu", "Am", "Cm", "Bk", "Cf", "Es", "Fm", "Md", "No", "Lr",
        "Rf", "Db", "Sg", "Bh", "Hs", "Mt", "Ds", "Rg", "Cn", "Nh", "Fl", "Mc", "Lv", "Ts", "Og",
    ];

    // Massas atômicas padrão (IUPAC, arredondadas); negativas marcam o número de massa do isótopo mais estável.
    private static readonly double[] Masses =
    [
        1.008, 4.003,
        6.94, 9.012, 10.81, 12.011, 14.007, 15.999, 18.998, 20.180,
        22.990, 24.305, 26.982, 28.085, 30.974, 32.06, 35.45, 39.95,
        39.098, 40.078, 44.956, 47.867, 50.942, 51.996, 54.938, 55.845, 58.933, 58.693, 63.546, 65.38, 69.723, 72.630, 74.922, 78.971, 79.904, 83.798,
        85.468, 87.62, 88.906, 91.224, 92.906, 95.95, -98, 101.07, 102.91, 106.42, 107.87, 112.41, 114.82, 118.71, 121.76, 127.60, 126.90, 131.29,
        132.91, 137.33, 138.91, 140.12, 140.91, 144.24, -145, 150.36, 151.96, 157.25, 158.93, 162.50, 164.93, 167.26, 168.93, 173.05, 174.97,
        178.49, 180.95, 183.84, 186.21, 190.23, 192.22, 195.08, 196.97, 200.59, 204.38, 207.2, 208.98, -209, -210, -222,
        -223, -226, -227, 232.04, 231.04, 238.03, -237, -244, -243, -247, -247, -251, -252, -257, -258, -259, -266,
        -267, -268, -269, -270, -269, -278, -281, -282, -285, -286, -289, -290, -293, -294, -294,
    ];

    private static readonly int[] PeriodStarts = [1, 3, 11, 19, 37, 55, 87, 119];

    /// <summary>Todos os elementos, do hidrogênio (1) ao oganessônio (118).</summary>
    public static ImmutableArray<ChemicalElement> Elements { get; } = [.. Enumerable.Range(1, 118).Select(Create)];

    /// <summary>O elemento pelo símbolo ("Fe"), se existir.</summary>
    public static ChemicalElement? Find(string symbol) => Elements.FirstOrDefault(e => e.Symbol == symbol);

    private static ChemicalElement Create(int number)
    {
        int period = Array.FindLastIndex(PeriodStarts, start => start <= number) + 1;
        int offset = number - PeriodStarts[period - 1];
        (int row, int column) = period switch
        {
            1 => (1, number == 1 ? 1 : 18),
            2 or 3 => (period, offset < 2 ? offset + 1 : offset + 11),
            4 or 5 => (period, offset + 1),
            _ when offset < 2 => (period, offset + 1),
            _ when offset <= 16 => (period == 6 ? 9 : 10, offset + 1),
            _ => (period, offset - 13),
        };
        double mass = Masses[number - 1];
        return new ChemicalElement(number, Symbols[number - 1], Math.Abs(mass), mass < 0, period, row, column, CategoryOf(number));
    }

    private static ElementCategory CategoryOf(int number) => number switch
    {
        3 or 11 or 19 or 37 or 55 or 87 => ElementCategory.AlkaliMetal,
        4 or 12 or 20 or 38 or 56 or 88 => ElementCategory.AlkalineEarthMetal,
        >= 57 and <= 71 => ElementCategory.Lanthanide,
        >= 89 and <= 103 => ElementCategory.Actinide,
        5 or 14 or 32 or 33 or 51 or 52 => ElementCategory.Metalloid,
        1 or 6 or 7 or 8 or 15 or 16 or 34 => ElementCategory.Nonmetal,
        9 or 17 or 35 or 53 or 85 or 117 => ElementCategory.Halogen,
        2 or 10 or 18 or 36 or 54 or 86 or 118 => ElementCategory.NobleGas,
        13 or 31 or 49 or 50 or 81 or 82 or 83 or 84 or 113 or 114 or 115 or 116 => ElementCategory.PostTransitionMetal,
        _ => ElementCategory.TransitionMetal,
    };
}
