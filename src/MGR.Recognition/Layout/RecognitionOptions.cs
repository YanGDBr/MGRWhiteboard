using System.Collections.Immutable;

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
    /// Traços feitos um logo depois do outro também podem ser um símbolo só, mesmo sem se encostar, se a
    /// distância entre eles for até esta fração do maior dos dois (vale para qualquer leitura). Zero (o
    /// padrão) desliga: nas gravações, ligar mudava o agrupamento de expressões que não tinham nada a ver.
    /// </summary>
    public double SequentialGroupingGap { get; init; }

    /// <summary>
    /// Traços seguidos e próximos (até esta fração do maior dos dois) formam um símbolo só quando o grupo
    /// é lido como um símbolo ensinado em "Minha caligrafia": quem escreve o π com as pernas soltas da
    /// barra ensina o seu π e ele passa a ser reconhecido na lousa, como na área de teste. Sem exemplo
    /// pessoal parecido, nada muda. Zero desliga.
    /// </summary>
    public double PersonalGroupingGap { get; init; } = 0.6;

    /// <summary>
    /// Tamanho máximo do grupo formado pela folga de <see cref="PersonalGroupingGap"/>, em múltiplos do traço
    /// típico da região: o π ensinado tem o tamanho de uma letra; uma barra de fração com o "t" embaixo,
    /// que lembra um π, é bem mais larga e fica de fora.
    /// </summary>
    public double PersonalGroupMaxSize { get; init; } = 2.0;

    /// <summary>
    /// Símbolos de partes que costumam ficar soltas (o π de três traços, o Δ de dois, o % com os círculos fora
    /// da barra): o grupo formado pela
    /// folga de <see cref="PersonalGroupingGap"/> também vale, mesmo sem exemplo pessoal, quando o modelo lê o
    /// conjunto como um deles com pelo menos <see cref="MultiPartProbability"/> de certeza.
    /// </summary>
    public ImmutableArray<string> MultiPartSymbols { get; init; } = ["π", "Δ", "%"];

    /// <summary>
    /// Certeza mínima para aceitar um símbolo de <see cref="MultiPartSymbols"/> pelas partes soltas. Escolhida
    /// antes de medir (o modelo lê o π e o Δ inteiros com 98% a 99%), sem ajuste no conjunto de teste.
    /// </summary>
    public double MultiPartProbability { get; init; } = 0.9;

    /// <summary>
    /// Custo fixo de cada símbolo na escolha do agrupamento. Favorece unir traços quando
    /// a forma unida se parece com um símbolo conhecido (os dois riscos do "x" viram um símbolo,
    /// não dois "1"). Leituras boas do $Q ficam entre 0,0001 e 0,02.
    /// </summary>
    public double SymbolPenalty { get; init; } = 0.004;

    /// <summary>
    /// Desconto no custo de um grupo cujos traços se cruzam (o "+", o "x", o "4"): traços que se
    /// cruzam quase sempre são o mesmo símbolo, mesmo quando cada um sozinho lembra "1" e "−".
    /// Traços que só se encostam (o "2" e o "x" de "2x") não ganham o desconto.
    /// </summary>
    public double CrossingBonus { get; init; } = 0.012;

    /// <summary>
    /// Distância máxima do $Q para aceitar a leitura de um símbolo sem dúvida. Calibrada com as
    /// primeiras escritas reais de mouse; a decisão fina fica com a margem entre os candidatos.
    /// </summary>
    public double AcceptDistance { get; init; } = 0.03;

    /// <summary>
    /// Traço cujo maior lado é menor que esta fração do tamanho típico dos traços vira ponto
    /// (multiplicação "·").
    /// </summary>
    public double DotSizeRatio { get; init; } = 0.2;

    /// <summary>
    /// Com o modelo neural: probabilidade mínima da leitura para converter sem perguntar. Baixa de
    /// propósito: a pessoa prefere a conversão direta e corrige pelo clique direito; só leituras
    /// realmente duvidosas (ou rabiscos) ficam como sugestão.
    /// </summary>
    public double MinProbability { get; init; } = 0.5;

    /// <summary>Com o modelo neural: diferença mínima de probabilidade entre a primeira e a segunda leitura.</summary>
    public double MinProbabilityMargin { get; init; } = 0.1;

    /// <summary>
    /// "Minha caligrafia": avisa conflito quando outro símbolo fica a menos desta diferença de
    /// probabilidade do símbolo ensinado (mais exigente que a conversão, para o perfil ficar bem separado).
    /// </summary>
    public double ProfileConflictMargin { get; init; } = 0.3;

    /// <summary>Com o modelo neural: custo fixo por símbolo na escolha do agrupamento (soma de −log p).</summary>
    public double NeuralSymbolPenalty { get; init; } = 0.1;

    /// <summary>
    /// Com o modelo neural: desconto (em −log p) para um grupo em que todo traço cruza outro do grupo
    /// pelo meio (longe das pontas). Traços que se cruzam assim quase sempre são do mesmo símbolo.
    /// </summary>
    public double NeuralCrossingBonus { get; init; } = 1.5;

    /// <summary>
    /// Com o modelo neural: custo extra (em −log p) para um grupo de vários traços lido como símbolo que
    /// se desenha num traço só: "−" (99% das amostras do HWRT) e as meias-setas do ⇌. Vários traços lidos
    /// assim quase sempre são traços vizinhos encostados na barra de fração.
    /// </summary>
    public double NeuralSingleStrokePenalty { get; init; } = 1.0;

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

    /// <summary>
    /// Duas linhas de escrita (equações uma embaixo da outra) viram expressões separadas quando há uma faixa
    /// horizontal vazia entre elas de pelo menos esta fração do tamanho típico do símbolo, e o que está em
    /// cima e embaixo se sobrepõe na horizontal. Uma barra de fração na beira da faixa segura a expressão
    /// junta. Zero desliga.
    /// </summary>
    public double LineGap { get; init; } = 0.1;

    /// <summary>
    /// Sobreposição horizontal mínima entre a linha de cima e a de baixo, em tamanhos de símbolo, para separar:
    /// um expoente alto, ao lado da base, se sobrepõe bem menos que isso e não vira outra linha.
    /// </summary>
    public double LineOverlap { get; init; } = 0.6;
}
