using System.Collections.Immutable;

using MGR.Core.Ink;

namespace MGR.Rendering;

/// <summary>Estilo tipográfico de um glifo. É aparência, nunca significado.</summary>
public enum GlyphStyle
{
    /// <summary>Reto (x).</summary>
    Upright,

    /// <summary>Itálico matemático (𝑥), o padrão das variáveis.</summary>
    Italic,

    /// <summary>Cursivo (𝓍).</summary>
    Script,

    /// <summary>Gótico (𝔵).</summary>
    Fraktur,

    /// <summary>Sem serifa (𝗑).</summary>
    SansSerif,
}

/// <summary>
/// Como as letras (variáveis) aparecem: um estilo geral e exceções por letra ("x" cursivo e o resto
/// em itálico, por exemplo). Só muda o desenho; a árvore continua guardando a letra simples.
/// </summary>
public sealed record LetterStyle(GlyphStyle Default, ImmutableDictionary<string, GlyphStyle> Exceptions)
{
    public static LetterStyle Italic { get; } = new(GlyphStyle.Italic);

    public LetterStyle(GlyphStyle @default)
        : this(@default, ImmutableDictionary<string, GlyphStyle>.Empty.WithComparers(StringComparer.Ordinal))
    {
    }

    public GlyphStyle For(string letter) => Exceptions.TryGetValue(letter, out GlyphStyle style) ? style : Default;
}

/// <summary>Medidas de um texto numa fonte; quem desenha (a interface) fornece a implementação.</summary>
public readonly record struct GlyphExtent(double Width, double Ascent, double Descent);

/// <summary>Mede textos para o layout. Implementada pela interface com a fonte real.</summary>
public interface IGlyphMeasurer
{
    GlyphExtent Measure(string text, double fontSize, GlyphStyle style);
}

/// <summary>Glifo posicionado. <see cref="X"/> e <see cref="BaselineY"/> são relativos à origem da expressão.</summary>
public sealed record PlacedGlyph(
    string Text,
    double X,
    double BaselineY,
    double FontSize,
    GlyphStyle Style,
    GlyphExtent Metrics,
    ImmutableArray<StrokeId> SourceStrokes)
{
    public double Top => BaselineY - Metrics.Ascent;

    public double Bottom => BaselineY + Metrics.Descent;
}

/// <summary>Traço reto posicionado, como a barra de uma fração.</summary>
public sealed record PlacedRule(double X, double Y, double Width, double Thickness, ImmutableArray<StrokeId> SourceStrokes);

/// <summary>
/// Traço em linhas retas posicionado, como o sinal da raiz: os pontos, na ordem em que a caneta passa,
/// são relativos à origem da expressão; <see cref="Thickness"/> é a espessura da linha e <see cref="Label"/>, o
/// símbolo que ele representa ("√" no sinal da raiz, "→" na seta de um vetor).
/// </summary>
public sealed record PlacedPath(ImmutableArray<(double X, double Y)> Points, double Thickness, ImmutableArray<StrokeId> SourceStrokes, string Label)
{
    public double Left => Points.Min(p => p.X);

    public double Top => Points.Min(p => p.Y);

    public double Right => Points.Max(p => p.X);

    public double Bottom => Points.Max(p => p.Y);
}

/// <summary>Expressão pronta para desenhar: a origem (0, 0) fica no início da linha de base.</summary>
public sealed record MathLayout(
    ImmutableArray<PlacedGlyph> Glyphs,
    ImmutableArray<PlacedRule> Rules,
    double Width,
    double Ascent,
    double Descent,
    ImmutableArray<PlacedPath> Paths)
{
    public double Height => Ascent + Descent;
}
