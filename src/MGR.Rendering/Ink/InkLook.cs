namespace MGR.Rendering.Ink;

/// <summary>
/// Como o traço à mão é desenhado. É só aparência: os pontos guardados (usados no reconhecimento) são
/// sempre os que a pessoa fez.
/// </summary>
public enum InkLook
{
    /// <summary>Liso, afinando um pouco onde a caneta corre (o padrão, como no Excalidraw).</summary>
    Smooth,

    /// <summary>Liso, sempre da mesma espessura.</summary>
    Uniform,

    /// <summary>Exatamente por onde o mouse passou, sem suavizar.</summary>
    Exact,

    /// <summary>Pena chanfrada de caligrafia: grosso ou fino conforme a direção do traço.</summary>
    Calligraphy,

    /// <summary>Pincel: bem mais grosso devagar, fino depressa, com as pontas afinadas.</summary>
    Brush,
}
