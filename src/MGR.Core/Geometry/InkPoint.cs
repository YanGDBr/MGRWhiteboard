namespace MGR.Core.Geometry;

/// <summary>Ponto capturado do ponteiro, em coordenadas da lousa (independentes do zoom).</summary>
/// <param name="X">Posição horizontal na lousa.</param>
/// <param name="Y">Posição vertical na lousa (cresce para baixo).</param>
/// <param name="TimestampMs">Momento da captura, em milissegundos.</param>
/// <param name="Pressure">Pressão da caneta de 0 a 1. Nula para mouse, toque e traços antigos.</param>
public readonly record struct InkPoint(double X, double Y, long TimestampMs, float? Pressure = null)
{
    public float? PressureTowards(InkPoint end, double fraction) =>
        Pressure is { } a && end.Pressure is { } b ? (float)(a + ((b - a) * fraction)) : Pressure ?? end.Pressure;
}
