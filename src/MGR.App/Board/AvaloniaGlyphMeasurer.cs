using System.Globalization;
using System.Text;

using Avalonia.Media;

using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>
/// Mede e cria os textos das fórmulas com a STIX Two Math, embutida no app (SIL OFL 1.1).
/// </summary>
/// <remarks>
/// A STIX Two Math não tem versão itálica; itálico sintético fica torto. Por isso, só na hora de
/// desenhar, letras em estilo itálico usam as letras itálicas matemáticas do Unicode da própria
/// fonte (x → 𝑥). A árvore da expressão continua guardando a letra simples: é aparência, não conteúdo.
/// </remarks>
public sealed class AvaloniaGlyphMeasurer : IGlyphMeasurer
{
    private static readonly FontFamily MathFamily = new("avares://MGRWhiteboard/Assets/Fonts#STIX Two Math");

    private static readonly Typeface MathTypeface = new(MathFamily);

    public static FormattedText Format(string text, double fontSize, GlyphStyle style, IBrush brush) =>
        new(Appearance(text, style), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MathTypeface, fontSize, brush);

    public GlyphExtent Measure(string text, double fontSize, GlyphStyle style)
    {
        FormattedText formatted = Format(text, fontSize, style, Brushes.Black);

        // A altura de linha da fonte inclui folgas; para empilhar frações e expoentes usamos
        // a altura típica de algarismos e letras, que é o que a escrita à mão ocupa.
        return new GlyphExtent(formatted.WidthIncludingTrailingWhitespace, 0.72 * fontSize, 0.22 * fontSize);
    }

    /// <summary>Texto que será desenhado para o estilo pedido (letras latinas em itálico matemático).</summary>
    internal static string Appearance(string text, GlyphStyle style)
    {
        if (style != GlyphStyle.Italic)
        {
            return text;
        }

        var result = new StringBuilder(text.Length * 2);
        foreach (char c in text)
        {
            int codepoint = c switch
            {
                'h' => 0x210E, // ℎ: a posição do h itálico no bloco matemático é reservada.
                >= 'a' and <= 'z' => 0x1D44E + (c - 'a'),
                >= 'A' and <= 'Z' => 0x1D434 + (c - 'A'),
                _ => c,
            };
            result.Append(char.ConvertFromUtf32(codepoint));
        }

        return result.ToString();
    }
}
