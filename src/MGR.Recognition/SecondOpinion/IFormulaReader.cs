using MGR.Core.Geometry;

namespace MGR.Recognition.SecondOpinion;

/// <summary>Leitor externo de uma fórmula inteira: recebe os traços e devolve o LaTeX, ou nulo se não leu.</summary>
public interface IFormulaReader
{
    string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes);

    /// <summary>
    /// A leitura com a certeza do leitor, entre 0 e 1 (a média geométrica da probabilidade de cada parte que ele
    /// escreveu). Quem não sabe a própria certeza responde 1.
    /// </summary>
    FormulaReading? ReadFormula(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) =>
        ReadLatex(strokes) is { } latex ? new FormulaReading(latex, 1) : null;
}

/// <summary>LaTeX lido por um leitor externo e a certeza dele.</summary>
public sealed record FormulaReading(string Latex, double Confidence);
