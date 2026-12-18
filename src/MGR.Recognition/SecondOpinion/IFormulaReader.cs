using MGR.Core.Geometry;

namespace MGR.Recognition.SecondOpinion;

/// <summary>Leitor externo de uma fórmula inteira: recebe os traços e devolve o LaTeX, ou nulo se não leu.</summary>
public interface IFormulaReader
{
    string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes);
}
