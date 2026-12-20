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

    /// <summary>
    /// Várias leituras, da mais provável para a menos, com a certeza de cada uma somando no máximo 1. Quem só tem uma
    /// leitura devolve só ela.
    /// </summary>
    IReadOnlyList<FormulaReading> ReadCandidates(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) =>
        ReadFormula(strokes) is { } reading ? [reading] : [];

    /// <summary>Leitura experimental com uma proposta do reconhecedor pessoal, quando o leitor aceita uma pista.</summary>
    IReadOnlyList<FormulaReading> ReadGuided(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, RecognizedExpression proposal) =>
        ReadCandidates(strokes);
}

/// <summary>LaTeX lido por um leitor externo e a certeza dele.</summary>
public sealed record FormulaReading(string Latex, double Confidence);
