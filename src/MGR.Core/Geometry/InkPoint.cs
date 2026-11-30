namespace MGR.Core.Geometry;

/// <summary>Ponto capturado do ponteiro, em coordenadas da lousa (independentes do zoom).</summary>
/// <param name="X">Posição horizontal na lousa.</param>
/// <param name="Y">Posição vertical na lousa (cresce para baixo).</param>
/// <param name="TimestampMs">Momento da captura, em milissegundos.</param>
public readonly record struct InkPoint(double X, double Y, long TimestampMs);
