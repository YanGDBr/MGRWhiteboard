namespace MGR.Rendering.Handwriting;

/// <summary>Caneta da escrita à mão. Só muda a aparência da transcrição; o traçado das letras é o mesmo.</summary>
public enum HandwritingPen
{
    /// <summary>Caprichada: caneta esferográfica com pressão, letra levemente inclinada (o padrão).</summary>
    Neat,

    /// <summary>Caneta fina, de ponta porosa: traço fino e regular, letra quase reta e bem comportada.</summary>
    Fine,

    /// <summary>Marcador de quadro branco: traço grosso e uniforme, de ponta redonda.</summary>
    Marker,

    /// <summary>Corrida: escrita mais rápida, mais inclinada e solta, com mais variação entre as letras.</summary>
    Quick,
}

/// <summary>Medidas de uma caneta da escrita à mão (tamanhos em fração do tamanho da letra).</summary>
/// <param name="Slant">Inclinação para a direita de letras e algarismos (deslocamento horizontal por unidade de altura).</param>
/// <param name="Width">Espessura da caneta.</param>
/// <param name="ScaleJitter">Quanto o tamanho de cada símbolo varia.</param>
/// <param name="RotationJitterDegrees">Quanto cada símbolo gira, em graus.</param>
/// <param name="ShiftJitter">Quanto cada símbolo sai do lugar.</param>
/// <param name="Wobble">Tremor ao longo do traço.</param>
/// <param name="Thinning">Quanto o traço afina onde a caneta corre (0: espessura constante).</param>
/// <param name="TaperEnd">Comprimento da ponta afinada no fim do traço, em múltiplos da espessura (0: ponta redonda).</param>
public sealed record HandwritingPenStyle(
    double Slant,
    double Width,
    double ScaleJitter,
    double RotationJitterDegrees,
    double ShiftJitter,
    double Wobble,
    double Thinning,
    double TaperEnd)
{
    public static HandwritingPenStyle Neat { get; } = new(0.12, 0.066, 0.025, 1.6, 0.012, 0.0045, 0.28, 1.4);

    public static HandwritingPenStyle Fine { get; } = new(0.06, 0.044, 0.015, 0.9, 0.007, 0.0025, 0.0, 0.0);

    public static HandwritingPenStyle Marker { get; } = new(0.05, 0.105, 0.02, 1.2, 0.01, 0.004, 0.0, 0.0);

    public static HandwritingPenStyle Quick { get; } = new(0.22, 0.058, 0.05, 3.2, 0.024, 0.008, 0.42, 1.9);

    public static HandwritingPenStyle For(HandwritingPen pen) => pen switch
    {
        HandwritingPen.Fine => Fine,
        HandwritingPen.Marker => Marker,
        HandwritingPen.Quick => Quick,
        _ => Neat,
    };
}
