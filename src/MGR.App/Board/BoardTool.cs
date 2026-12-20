namespace MGR.App.Board;

/// <summary>Ferramenta ativa na lousa.</summary>
public enum BoardTool
{
    /// <summary>Mão: arrastar move a lousa em qualquer direção (como segurar Espaço com outra ferramenta).</summary>
    Hand,

    /// <summary>Física: vetores com rótulo, marcas de ângulo e plano inclinado.</summary>
    Physics,

    /// <summary>Química: fórmulas estruturais (ligações, anéis, elementos e cargas).</summary>
    Chemistry,

    /// <summary>Circuitos elétricos: componentes e fios.</summary>
    Circuit,

    /// <summary>Ponteiro laser: um rastro vermelho que some sozinho, para apresentar; não muda a lousa.</summary>
    Laser,

    /// <summary>Caneta livre: desenha sem nunca converter.</summary>
    FreePen,

    /// <summary>Caneta de fórmula: o que é escrito passa pelo reconhecimento.</summary>
    FormulaPen,

    /// <summary>
    /// Caneta de formas: o desenho à mão vira forma limpa (reta, seta, círculo, retângulo, triângulo, polígono),
    /// mesmo sem fechar e mesmo em vários traços seguidos; sem forma reconhecida, o traço fica como foi desenhado.
    /// </summary>
    ShapePen,

    /// <summary>Marca-texto: traço largo e translúcido, por baixo da escrita; nunca é convertido.</summary>
    Highlighter,

    /// <summary>Borracha: apaga traços inteiros (ou o símbolo convertido) tocados.</summary>
    Eraser,

    /// <summary>Laço: seleciona traços e expressões para mover ou apagar.</summary>
    Lasso,

    /// <summary>
    /// Selecionar: um clique seleciona o objeto embaixo (Shift soma), arrastar no vazio seleciona num retângulo e
    /// arrastar a seleção a move. É o laço com retângulo no lugar do contorno livre.
    /// </summary>
    Select,

    /// <summary>Formas: o esboço vira reta, seta, elipse, retângulo ou triângulo regular (na dúvida, fica livre).</summary>
    Shapes,

    /// <summary>Sólidos 3D: arrastar desenha o sólido escolhido (cubo, prisma, pirâmide, cilindro, cone, esfera).</summary>
    Solids,

    /// <summary>Texto digitado: clicar cria uma caixa de texto; clicar num texto o edita.</summary>
    Text,

    /// <summary>Fórmula digitada: como o texto, mas o que se digita ("x^2 + 1") vira notação matemática.</summary>
    TypedFormula,
}

/// <summary>Perguntas comuns sobre as ferramentas.</summary>
public static class BoardTools
{
    /// <summary>Ferramenta que seleciona (laço ou Selecionar): clique, Shift + clique, mover e redimensionar.</summary>
    public static bool IsSelecting(this BoardTool tool) => tool is BoardTool.Lasso or BoardTool.Select;
}
