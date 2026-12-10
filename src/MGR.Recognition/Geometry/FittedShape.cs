using System.Collections.Immutable;

namespace MGR.Recognition.Geometry;

/// <summary>Forma ajustada em coordenadas da lousa.</summary>
/// <param name="Kind">Tipo de forma.</param>
/// <param name="ControlPoints">
/// Na reta e na seta, os pontos são o início e o fim, com a ponta da seta no fim.
/// Na elipse, são o centro e as extremidades dos semieixos maior e menor, nessa ordem.
/// Os vetores do centro às extremidades dão a direção e o comprimento dos raios.
/// No retângulo, no triângulo e nos outros polígonos, são os vértices em ordem de percurso, sem repetir o primeiro.
/// </param>
/// <param name="Confidence">Qualidade do ajuste, entre 0 e 1.</param>
/// <param name="Detail">Nome da forma (quadrado, triângulo retângulo...), para mostrar o que foi entendido.</param>
public sealed record FittedShape(
    GeometricShapeKind Kind,
    ImmutableArray<(double X, double Y)> ControlPoints,
    double Confidence,
    ShapeDetail Detail = ShapeDetail.None);