using System.Globalization;

using Avalonia.Media;

using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>Mede e cria textos das fórmulas com a fonte da interface.</summary>
public sealed class AvaloniaGlyphMeasurer : IGlyphMeasurer
{
    // Cambria tem métricas de linha normais; a Cambria Math entra como reserva para símbolos que faltarem.
    private static readonly FontFamily MathFamily = new("Cambria, Cambria Math, Times New Roman");

    private static readonly Typeface Upright = new(MathFamily);
    private static readonly Typeface Italic = new(MathFamily, FontStyle.Italic);

    public static FormattedText Format(string text, double fontSize, GlyphStyle style, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, style == GlyphStyle.Italic ? Italic : Upright, fontSize, brush);

    public GlyphExtent Measure(string text, double fontSize, GlyphStyle style)
    {
        FormattedText formatted = Format(text, fontSize, style, Brushes.Black);

        // A altura de linha da fonte inclui folgas; para empilhar frações e expoentes usamos
        // a altura típica de algarismos e letras, que é o que a escrita à mão ocupa.
        return new GlyphExtent(formatted.WidthIncludingTrailingWhitespace, 0.72 * fontSize, 0.22 * fontSize);
    }
}
