using System.Collections.Immutable;

using MGR.Core.Ink;

namespace MGR.Rendering;

/// <summary>Estilo tipográfico de um glifo. É aparência, nunca significado.</summary>
public enum GlyphStyle
{
    Upright,
    Italic,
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

/// <summary>Expressão pronta para desenhar: a origem (0, 0) fica no início da linha de base.</summary>
public sealed record MathLayout(
    ImmutableArray<PlacedGlyph> Glyphs,
    ImmutableArray<PlacedRule> Rules,
    double Width,
    double Ascent,
    double Descent)
{
    public double Height => Ascent + Descent;
}
