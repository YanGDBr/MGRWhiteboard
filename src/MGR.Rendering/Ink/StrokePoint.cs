namespace MGR.Rendering.Ink;

/// <summary>Uma amostra da trajetória suavizada.</summary>
/// <param name="X">Posição horizontal.</param>
/// <param name="Y">Posição vertical.</param>
/// <param name="Pressure">Pressão usada para calcular o raio.</param>
/// <param name="Distance">Distância até a amostra anterior da trajetória.</param>
/// <param name="RunningLength">Comprimento acumulado, incluindo a estabilização inicial.</param>
/// <param name="Vector">Tangente unitária apontando para a amostra anterior, ou zero para um ponto isolado.</param>
public readonly record struct StrokePoint(
    double X, double Y, double Pressure, double Distance, double RunningLength, (double X, double Y) Vector);