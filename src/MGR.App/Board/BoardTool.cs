namespace MGR.App.Board;

/// <summary>Ferramenta ativa na lousa.</summary>
public enum BoardTool
{
    /// <summary>Caneta livre: desenha sem nunca converter.</summary>
    FreePen,

    /// <summary>Caneta de fórmula: o que é escrito passa pelo reconhecimento.</summary>
    FormulaPen,

    /// <summary>Borracha: apaga traços inteiros (ou o símbolo convertido) tocados.</summary>
    Eraser,

    /// <summary>Laço: seleciona traços e expressões para mover ou apagar.</summary>
    Lasso,

    /// <summary>Texto digitado: clicar cria uma caixa de texto; clicar num texto o edita.</summary>
    Text,
}
