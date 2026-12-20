using System.Collections.Immutable;

using MGR.Core.Expressions;

namespace MGR.Recognition.Layout;

/// <summary>
/// Limiares do reconhecimento. Os valores padrão foram ajustados com exemplos sintéticos;
/// devem ser recalibrados com as amostras de validação gravadas.
/// </summary>
public sealed record RecognitionOptions
{
    public static RecognitionOptions Default { get; } = new();

    /// <summary>Comparação com o reconhecimento original, sem alterar modelos nem o perfil salvo.</summary>
    public bool Experimental { get; init; }

    // A bancada pode reproduzir o primeiro experimental desligando as duas etapas novas.
    public bool ReviewDisagreements { get; init; } = true;

    public bool CompareWholeExpression { get; init; } = true;

    public bool UseNearbyCorrections { get; init; } = true;

    /// <summary>Altura de maiúscula aprendida das correções da pessoa, por letra (<see cref="Profile.CaseSizes"/>).</summary>
    public ImmutableDictionary<char, double> UppercaseThresholds { get; init; } = ImmutableDictionary<char, double>.Empty;

    /// <summary>Correções de agrupamento da pessoa (P9): pares de traços parecidos seguem o que ela corrigiu.</summary>
    public ImmutableArray<Profile.PairExample> PersonalPairs { get; init; } = [];

    /// <summary>Máximo de traços num único símbolo.</summary>
    public int MaxStrokesPerSymbol { get; init; } = 4;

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
    public ImmutableArray<string> MultiPartSymbols { get; init; } = ["π", "Δ", "%", "i", "j"];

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
    /// Com o modelo neural: custo (em −log p) de separar em símbolos diferentes dois traços que se cruzam pelo
    /// meio (longe das pontas). Traços que se cruzam assim quase sempre são do mesmo símbolo.
    /// </summary>
    public double NeuralCrossingBonus { get; init; } = 1.5;

    /// <summary>
    /// Com o modelo neural: peso da chance aprendida de dois traços vizinhos serem do mesmo símbolo
    /// (<see cref="StrokePairs"/>, R10) no custo do agrupamento. Separar um par custa este peso vezes ln(p/(1 − p)):
    /// pares com p alta (cruzados, em T, seguidos e no lugar certo) custam para separar; pares com p baixa
    /// (expoente encostado, símbolo vizinho) custam para juntar. Zero desliga e volta aos custos fixos de
    /// <see cref="NeuralCrossingBonus"/>.
    /// </summary>
    public double PairModelWeight { get; init; } = 1.0;

    /// <summary>Maior custo (em −log p), para mais ou para menos, que o modelo de pares pode dar a um par.</summary>
    public double PairModelLimit { get; init; } = 0.9;

    /// <summary>
    /// Grupos ligados só pela folga maior (traços que não se encostam) valem apenas quando lidos como símbolo
    /// ensinado ou de <see cref="MultiPartSymbols"/>. Com o modelo de pares, a chance aprendida já pesa a distância
    /// e a posição; desligar deixa o H de barra solta e o π de pernas soltas virarem um símbolo sem ensinar.
    /// </summary>
    public bool RestrictLooseGroups { get; init; } = true;

    /// <summary>
    /// Peso do modelo de grupo (<see cref="GroupModel"/>, R31): a chance de um grupo de traços ser um símbolo completo
    /// entra como mais uma parcela no custo de cada grupo candidato, somada à leitura, aos pares e às regras de partes
    /// soltas. Zero desliga.
    /// </summary>
    public double GroupModelWeight { get; init; }

    /// <summary>
    /// Modo combinado: peso da semelhança dos traços com os símbolos de cada leitura (classificador com Minha
    /// caligrafia) contra os votos dos leitores.
    /// </summary>
    public double CombinedFitWeight { get; init; } = 1.0;

    /// <summary>Teto da nota do modelo de grupo (em −log da chance): ele desempata, sem passar por cima de uma leitura clara.</summary>
    public double GroupModelLimit { get; init; } = 6;

    /// <summary>
    /// O modelo de grupo também julga traços sozinhos (um traço que parece pedaço fica caro e tende a se juntar). Falso:
    /// ele só julga grupos de dois ou mais traços, então só desaconselha junções, nunca as força.
    /// </summary>
    public bool GroupModelOnSingles { get; init; } = true;

    /// <summary>
    /// Quantas formas de juntar os traços são analisadas como fórmula inteira (R22); 1 decide só pelo agrupamento. Fica
    /// em 1: com 6, as fórmulas montadas da UJI subiam de 348 para 361 de 600, mas um "+" cruzado virava "−1" e as
    /// gravações da pessoa caíam de 39 para 36 de 68. Falta uma nota de "isto é um símbolo completo".
    /// </summary>
    public int GroupingAlternatives { get; init; } = 1;

    /// <summary>
    /// Matéria do modo de contexto (<see cref="SubjectBias"/>): o contexto da fórmula pende para os símbolos dela, um
    /// símbolo sozinho também passa a ser revisto, e em Química basta menos evidência para ler a linha como química.
    /// Geral deixa tudo como antes.
    /// </summary>
    public Subject Subject { get; init; } = Subject.General;

    /// <summary>
    /// O contexto pode escolher as letras que o app junta a algarismos (I e l no "1", O no "0"). Desligado: não trouxe
    /// acerto e transformava "1+1" em "l+1".
    /// </summary>
    public bool ContextLetters { get; init; }

    /// <summary>Custo a mais, em −log p, que uma forma alternativa de juntar os traços pode ter para ser analisada.</summary>
    public double AlternativeMaxCost { get; init; } = 3;

    /// <summary>Vantagem mínima, em log, para a fórmula de uma alternativa tomar o lugar da melhor do agrupamento.</summary>
    public double AlternativeMargin { get; init; } = 2;

    /// <summary>
    /// Custo de cada símbolo a mais na comparação entre formas de juntar: um pedaço de símbolo costuma ser lido com
    /// certeza (um "D" partido dá um ótimo "1" e um "3"), e sem isto partir pareceria melhor. Calibrado nas 8 pessoas de
    /// escolha da UJI: 348 fórmulas certas de 600 sem alternativas, 333 com custo zero e 361 com 1,5.
    /// </summary>
    public double AlternativeSymbolCost { get; init; } = 1.5;

    /// <summary>Custo de juntar partes soltas de um símbolo que não costuma tê-las (só nas alternativas).</summary>
    public double LooseGroupCost { get; init; } = 1.5;

    /// <summary>
    /// Usa o contexto da expressão (<see cref="FormulaContext"/>) para rever a leitura de cada símbolo. Calibrado no
    /// conjunto sintético (pessoas do HWRT que o modelo não viu) e conferido nas gravações de treino da pessoa.
    /// </summary>
    public bool UseFormulaContext { get; init; } = true;

    /// <summary>Peso do modelo de sequência de classes (log da chance da classe depois das duas anteriores).</summary>
    public double ContextWeight { get; init; } = 1.0;

    /// <summary>
    /// Peso da troca do viés do treino pela frequência de cada símbolo em fórmulas (1 = troca inteira, pela regra
    /// de Bayes; 0 = só o modelo de sequência).
    /// </summary>
    public double ContextPriorWeight { get; init; } = 1.0;

    /// <summary>Chance mínima de uma leitura do classificador para entrar como alternativa no contexto.</summary>
    public double ContextMinProbability { get; init; } = 0.01;

    /// <summary>Quantas leituras de cada símbolo o contexto compara.</summary>
    public int ContextAlternatives { get; init; } = 4;

    /// <summary>A confiança de cada símbolo passa a ser a probabilidade com o contexto.</summary>
    public bool ContextConfidence { get; init; } = true;

    /// <summary>
    /// Leitura com menos que esta probabilidade no classificador não ganha confiança do contexto (fica com a sua): o
    /// contexto pode escolhê-la, mas não convertê-la sozinho (um rabisco que lembra uma fórmula fica manuscrito).
    /// Escolhido no conjunto sintético entre 0,15, 0,25 e 0,35: converte mais com a mesma precisão.
    /// </summary>
    public double ContextMinEvidence { get; init; } = 0.15;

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
