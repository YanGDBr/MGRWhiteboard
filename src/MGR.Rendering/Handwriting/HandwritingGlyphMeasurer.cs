namespace MGR.Rendering.Handwriting;

/// <summary>Como a notação convertida aparece. É aparência, nunca significado.</summary>
public enum TranscriptionStyle
{
    /// <summary>Escrita à mão caprichada: traços de caneta, não uma fonte (o padrão).</summary>
    Handwriting,

    /// <summary>Tipográfica, como uma equação digitada (na fonte escolhida em <see cref="TypesetFont"/>).</summary>
    Typeset,
}

/// <summary>Fonte da transcrição tipográfica.</summary>
public enum TypesetFont
{
    /// <summary>STIX Two Math, embutida no app: aparência de livro (o padrão).</summary>
    Stix,

    /// <summary>Cambria Math, a fonte das equações do Word, que vem com o Windows (não é distribuída pelo app).</summary>
    Cambria,

    /// <summary>Latin Modern Math, embutida no app: a aparência do LaTeX.</summary>
    LatinModern,

    /// <summary>Fira Math, embutida no app: sem serifa, boa para slides e para ler de longe.</summary>
    FiraMath,
}

/// <summary>
/// Mede os símbolos da escrita caprichada pela largura do traçado. As alturas são as mesmas da notação
/// tipográfica, para frações e expoentes ficarem no mesmo lugar nos dois estilos. Um texto sem traçado
/// (símbolo raro) é medido pela fonte de reserva, que também o desenha.
/// </summary>
public sealed class HandwritingGlyphMeasurer(IGlyphMeasurer fallback, HandwrittenGlyphs? glyphs = null) : IGlyphMeasurer
{
    /// <summary>Altura acima da linha de base, em em (a mesma da notação tipográfica).</summary>
    public const double Ascent = 0.72;

    /// <summary>Profundidade abaixo da linha de base, em em.</summary>
    public const double Descent = 0.22;

    private readonly IGlyphMeasurer _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
    private readonly HandwrittenGlyphs _glyphs = glyphs ?? HandwrittenGlyphs.Default;

    public GlyphExtent Measure(string text, double fontSize, GlyphStyle style) =>
        _glyphs.CanWrite(text)
            ? new GlyphExtent(_glyphs.AdvanceOf(text) * fontSize, Ascent * fontSize, Descent * fontSize)
            : _fallback.Measure(text, fontSize, style);
}
