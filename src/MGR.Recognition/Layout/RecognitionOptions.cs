namespace MGR.Recognition.Layout;

/// <summary>
/// Limiares do reconhecimento. Os valores padrão foram ajustados com exemplos sintéticos;
/// devem ser recalibrados com as amostras de validação gravadas.
/// </summary>
public sealed record RecognitionOptions
{
    public static RecognitionOptions Default { get; } = new();

    /// <summary>Máximo de traços num único símbolo.</summary>
    public int MaxStrokesPerSymbol { get; init; } = 3;

    /// <summary>
    /// Dois traços só podem formar um símbolo se as caixas se tocam, com folga desta fração
    /// do tamanho do maior dos dois (para pontas de seta desenhadas quase encostando).
    /// </summary>
    public double GroupingTolerance { get; init; } = 0.1;

    /// <summary>
    /// Custo fixo de cada símbolo na escolha do agrupamento. Favorece unir traços quando
    /// a forma unida se parece com um símbolo conhecido (os dois riscos do "x" viram um símbolo,
    /// não dois "1"). Leituras boas do $Q ficam entre 0,0001 e 0,005.
    /// </summary>
    public double SymbolPenalty { get; init; } = 0.004;

    /// <summary>Distância máxima do $Q para aceitar a leitura de um símbolo sem dúvida.</summary>
    public double AcceptDistance { get; init; } = 0.01;

    /// <summary>
    /// Razão mínima entre a distância do segundo candidato e a do primeiro. Abaixo dela, as duas
    /// leituras são parecidas demais e o símbolo fica em dúvida.
    /// </summary>
    public double MinMargin { get; init; } = 1.25;

    /// <summary>
    /// Traços mais distantes que esta fração da altura típica de um símbolo pertencem a
    /// expressões diferentes.
    /// </summary>
    public double ExpressionGap { get; init; } = 1.2;
}
