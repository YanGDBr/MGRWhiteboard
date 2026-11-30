using System.Collections.Immutable;

using MGR.Core.Geometry;

namespace MGR.Recognition.Shapes;

/// <summary>
/// Classificador de um grupo de traços. Há duas implementações: o $Q (<see cref="ShapeRecognizer"/>,
/// por distância) e o modelo neural (probabilidades calibradas). Ter as duas atrás da mesma interface
/// permite trocar e comparar sem mexer no agrupamento nem na estrutura.
/// </summary>
public interface ISymbolClassifier
{
    /// <summary>Candidatos de cada desenho do lote, do mais provável ao menos provável.</summary>
    IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings);
}
