using System.Collections.Immutable;

using MGR.Core.Ink;

namespace MGR.Core.Expressions;

/// <summary>Papel de um símbolo na expressão; orienta espaçamento e estilo de exibição.</summary>
public enum SymbolRole
{
    Identifier,
    Digit,
    Operator,
    Relation,
    Arrow,
    Other,

    /// <summary>Função com nome (sen, cos, log...): o valor é o significado, ver <see cref="MathFunctions"/>.</summary>
    Function,

    /// <summary>
    /// Conjunto numérico: o valor é a letra (R) e o papel diz que é o conjunto (ℝ), desenhado com duas hastes.
    /// Assim o conteúdo nunca guarda os caracteres de duas hastes (regra 5).
    /// </summary>
    NumberSet,
}

/// <summary>
/// Nó da árvore semântica de uma expressão. Guarda o significado (a variável <c>x</c>),
/// nunca a aparência: o estilo de exibição é aplicado na renderização.
/// </summary>
public abstract record MathNode
{
    /// <summary>Todos os traços que originaram este nó e seus filhos.</summary>
    public abstract IEnumerable<StrokeId> SourceStrokes();
}

/// <summary>Um símbolo: letra, algarismo, operador, relação ou seta.</summary>
/// <param name="Value">Significado em Unicode simples (ex.: "x", "×", "2", "=", "⇌").</param>
public sealed record SymbolNode(string Value, SymbolRole Role, ImmutableArray<StrokeId> Strokes) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() => Strokes;
}

/// <summary>Sequência horizontal de nós na mesma linha de base.</summary>
public sealed record RowNode(ImmutableArray<MathNode> Children) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() => Children.SelectMany(c => c.SourceStrokes());
}

/// <summary>Base com expoente e/ou índice (ex.: x², H₂).</summary>
public sealed record ScriptNode(MathNode Base, MathNode? Superscript, MathNode? Subscript) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() =>
        Base.SourceStrokes()
            .Concat(Superscript?.SourceStrokes() ?? [])
            .Concat(Subscript?.SourceStrokes() ?? []);
}

/// <summary>Fração empilhada, com os traços da barra desenhada.</summary>
/// <summary>
/// Número binomial (n p): o de cima sobre o de baixo, sem barra, entre parênteses. <see cref="LeftStrokes"/> e
/// <see cref="RightStrokes"/> são os traços dos parênteses.
/// </summary>
public sealed record BinomialNode(MathNode Top, MathNode Bottom, ImmutableArray<StrokeId> LeftStrokes, ImmutableArray<StrokeId> RightStrokes) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() =>
        LeftStrokes.Concat(Top.SourceStrokes()).Concat(Bottom.SourceStrokes()).Concat(RightStrokes);
}

/// <summary>Delimitador de uma matriz: nenhum, parênteses, colchetes ou barras (determinante).</summary>
public enum MatrixDelimiter
{
    None,
    Parentheses,
    Brackets,
    Bars,
}

/// <summary>
/// Matriz: linhas de células do mesmo tamanho, entre delimitadores. <see cref="LeftStrokes"/> e
/// <see cref="RightStrokes"/> são os traços do delimitador da esquerda e do da direita.
/// </summary>
public sealed record MatrixNode(
    ImmutableArray<ImmutableArray<MathNode>> Rows,
    MatrixDelimiter Delimiter,
    ImmutableArray<StrokeId> LeftStrokes,
    ImmutableArray<StrokeId> RightStrokes) : MathNode
{
    public int Columns => Rows.IsEmpty ? 0 : Rows[0].Length;

    public override IEnumerable<StrokeId> SourceStrokes() =>
        LeftStrokes.Concat(Rows.SelectMany(r => r.SelectMany(c => c.SourceStrokes()))).Concat(RightStrokes);
}

/// <summary>Índices à esquerda da base: número de massa em cima e número atômico embaixo (¹⁴₆C).</summary>
public sealed record PrescriptNode(MathNode Base, MathNode? Superscript, MathNode? Subscript) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() =>
        (Superscript?.SourceStrokes() ?? []).Concat(Subscript?.SourceStrokes() ?? []).Concat(Base.SourceStrokes());
}

/// <summary>
/// Base com algo em cima e/ou embaixo, menores: as condições de uma seta de reação (Δ em cima, o
/// catalisador embaixo).
/// </summary>
public sealed record StackNode(MathNode Base, MathNode? Over, MathNode? Under) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() =>
        Base.SourceStrokes().Concat(Over?.SourceStrokes() ?? []).Concat(Under?.SourceStrokes() ?? []);
}

/// <summary>Marca sobre a base: barra (média x̄, segmento AB̄, conjugado z̄, dízima), seta (vetor F⃗) ou arco (arco AB).</summary>
public enum AccentKind
{
    Bar,
    Arrow,
    Arc,
}

/// <summary>Base com uma marca em cima. <see cref="AccentStrokes"/> são os traços da marca.</summary>
public sealed record AccentNode(MathNode Base, AccentKind Kind, ImmutableArray<StrokeId> AccentStrokes) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() => Base.SourceStrokes().Concat(AccentStrokes);
}

/// <summary>
/// Raiz: o radicando sob o traço e, se houver, o índice (o 3 da raiz cúbica) no canto. Sem índice é a
/// raiz quadrada. <see cref="RadicalStrokes"/> são os traços do sinal da raiz.
/// </summary>
public sealed record RootNode(MathNode Radicand, MathNode? Index, ImmutableArray<StrokeId> RadicalStrokes) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() =>
        RadicalStrokes.Concat(Index?.SourceStrokes() ?? []).Concat(Radicand.SourceStrokes());
}

/// <summary>Sistema de equações: as linhas, uma embaixo da outra, com a chave à esquerda.</summary>
public sealed record SystemNode(ImmutableArray<MathNode> Lines, ImmutableArray<StrokeId> BraceStrokes) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() => BraceStrokes.Concat(Lines.SelectMany(l => l.SourceStrokes()));
}

public sealed record FractionNode(MathNode Numerator, MathNode Denominator, ImmutableArray<StrokeId> BarStrokes) : MathNode
{
    public override IEnumerable<StrokeId> SourceStrokes() =>
        Numerator.SourceStrokes().Concat(BarStrokes).Concat(Denominator.SourceStrokes());
}
