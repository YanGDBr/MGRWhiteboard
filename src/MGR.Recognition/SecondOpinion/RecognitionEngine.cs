namespace MGR.Recognition.SecondOpinion;

/// <summary>
/// Motor principal do reconhecimento. Com um motor externo, ele lê a fórmula inteira e a leitura dele é alinhada aos
/// traços e montada pelo analisador do app; quando ele não lê, não alinha ou a montagem não confirma, vale a leitura do
/// app (o equilíbrio químico, um símbolo ensinado em Minha caligrafia).
/// </summary>
public enum RecognitionEngine
{
    /// <summary>O classificador do app, com Minha caligrafia, o agrupamento e o analisador.</summary>
    App,

    /// <summary>ink2latex r3, que lê os traços (CC BY-NC-SA 4.0).</summary>
    Ink2Latex,

    /// <summary>screen2tex, que lê a imagem dos traços (CC BY-NC-SA 4.0).</summary>
    Screen2Tex,

    /// <summary>
    /// Os três juntos: o app, as melhores leituras do r3 e a do screen2tex. Onde divergem, vence a leitura com mais votos
    /// e que mais se parece, símbolo a símbolo, com o que o classificador vê (com Minha caligrafia).
    /// </summary>
    Combined,
}
