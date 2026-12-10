using System.Globalization;
using System.Text;

using Avalonia.Media;

using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App.Board;

/// <summary>
/// Mede e cria os textos das fórmulas na fonte tipográfica escolhida: STIX Two Math (SIL OFL 1.1), Latin
/// Modern Math (GUST Font License) ou Fira Math (SIL OFL 1.1), embutidas no app, ou a Cambria Math do
/// Windows (sem ela instalada, usa a STIX). Um símbolo que a fonte escolhida não tem (as letras cursivas
/// da Latin Modern, por exemplo) sai na STIX, nunca numa fonte qualquer do sistema.
/// </summary>
/// <remarks>
/// A STIX Two Math não tem versão itálica; itálico sintético fica torto. Por isso, só na hora de
/// desenhar, letras latinas usam os alfabetos matemáticos do Unicode da própria fonte (itálico 𝑥,
/// cursivo 𝓍, gótico 𝔵, sem serifa 𝗑). A árvore da expressão continua guardando a letra simples:
/// é aparência, não conteúdo.
/// </remarks>
public sealed class AvaloniaGlyphMeasurer(TypesetFont font = TypesetFont.Stix) : IGlyphMeasurer
{
    private static readonly Typeface Stix = new(new FontFamily("avares://MGRWhiteboard/Assets/Fonts#STIX Two Math"));

    private static readonly Typeface LatinModern = new(new FontFamily("avares://MGRWhiteboard/Assets/Fonts#Latin Modern Math"));

    private static readonly Typeface FiraMath = new(new FontFamily("avares://MGRWhiteboard/Assets/Fonts#Fira Math"));

    // A Cambria Math vem com o Windows; procurada uma vez só.
    private static readonly Lazy<Typeface?> Cambria = new(() =>
        FontManager.Current.SystemFonts.Any(f => f.Name == "Cambria Math") ? new Typeface(new FontFamily("Cambria Math")) : null);

    private readonly Typeface _typeface = font switch
    {
        TypesetFont.Cambria when Cambria.Value is Typeface cambria => cambria,
        TypesetFont.LatinModern => LatinModern,
        TypesetFont.FiraMath => FiraMath,
        _ => Stix,
    };

    // A STIX tem todos os símbolos do app; as outras fontes são conferidas caractere a caractere.
    private readonly bool _isStix = font == TypesetFont.Stix || (font == TypesetFont.Cambria && Cambria.Value is null);

    /// <summary>Texto na STIX Two Math (rótulos de sugestão e reserva da escrita à mão).</summary>
    public static FormattedText Format(string text, double fontSize, GlyphStyle style, IBrush brush) =>
        Format(text, fontSize, style, brush, Stix);

    /// <summary>Texto na fonte deste medidor (na STIX, se ela não tiver algum dos caracteres).</summary>
    public FormattedText Create(string text, double fontSize, GlyphStyle style, IBrush brush) =>
        Format(text, fontSize, style, brush, Covers(text, style) ? _typeface : Stix);

    /// <summary>A fonte escolhida tem todos os caracteres do texto, no estilo pedido.</summary>
    internal bool Covers(string text, GlyphStyle style)
    {
        if (_isStix)
        {
            return true;
        }

        var map = _typeface.GlyphTypeface.CharacterToGlyphMap;
        string shown = Appearance(text, style);
        for (int i = 0; i < shown.Length; i += char.IsSurrogatePair(shown, i) ? 2 : 1)
        {
            if (!map.ContainsGlyph(char.ConvertToUtf32(shown, i)))
            {
                return false;
            }
        }

        return true;
    }

    private static FormattedText Format(string text, double fontSize, GlyphStyle style, IBrush brush, Typeface typeface) =>
        new(Appearance(text, style), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush);

    public GlyphExtent Measure(string text, double fontSize, GlyphStyle style)
    {
        FormattedText formatted = Create(text, fontSize, style, Brushes.Black);

        // A altura de linha da fonte inclui folgas; para empilhar frações e expoentes usamos
        // a altura típica de algarismos e letras, que é o que a escrita à mão ocupa.
        return new GlyphExtent(formatted.WidthIncludingTrailingWhitespace, 0.72 * fontSize, 0.22 * fontSize);
    }

    /// <summary>Texto que será desenhado para o estilo pedido (letras latinas no alfabeto matemático do estilo).</summary>
    internal static string Appearance(string text, GlyphStyle style)
    {
        if (style == GlyphStyle.Upright)
        {
            return text;
        }

        var result = new StringBuilder(text.Length * 2);
        foreach (char c in text)
        {
            result.Append(char.ConvertFromUtf32(MathLetter(c, style)));
        }

        return result.ToString();
    }

    /// <summary>
    /// Posição da letra no alfabeto matemático. Algumas letras já existiam antes do bloco e ficaram
    /// fora dele (o bloco reserva o lugar): ℎ itálico; ℬ ℰ ℱ ℋ ℐ ℒ ℳ ℛ ℯ ℊ ℴ cursivos; ℭ ℌ ℑ ℜ ℨ góticos.
    /// </summary>
    private static int MathLetter(char c, GlyphStyle style) => (style, c) switch
    {
        (GlyphStyle.Italic, 'h') => 0x210E,
        (GlyphStyle.Italic, >= 'a' and <= 'z') => 0x1D44E + (c - 'a'),
        (GlyphStyle.Italic, >= 'A' and <= 'Z') => 0x1D434 + (c - 'A'),
        (GlyphStyle.Script, 'B') => 0x212C,
        (GlyphStyle.Script, 'E') => 0x2130,
        (GlyphStyle.Script, 'F') => 0x2131,
        (GlyphStyle.Script, 'H') => 0x210B,
        (GlyphStyle.Script, 'I') => 0x2110,
        (GlyphStyle.Script, 'L') => 0x2112,
        (GlyphStyle.Script, 'M') => 0x2133,
        (GlyphStyle.Script, 'R') => 0x211B,
        (GlyphStyle.Script, 'e') => 0x212F,
        (GlyphStyle.Script, 'g') => 0x210A,
        (GlyphStyle.Script, 'o') => 0x2134,
        (GlyphStyle.Script, >= 'a' and <= 'z') => 0x1D4B6 + (c - 'a'),
        (GlyphStyle.Script, >= 'A' and <= 'Z') => 0x1D49C + (c - 'A'),
        (GlyphStyle.Fraktur, 'C') => 0x212D,
        (GlyphStyle.Fraktur, 'H') => 0x210C,
        (GlyphStyle.Fraktur, 'I') => 0x2111,
        (GlyphStyle.Fraktur, 'R') => 0x211C,
        (GlyphStyle.Fraktur, 'Z') => 0x2128,
        (GlyphStyle.Fraktur, >= 'a' and <= 'z') => 0x1D51E + (c - 'a'),
        (GlyphStyle.Fraktur, >= 'A' and <= 'Z') => 0x1D504 + (c - 'A'),
        (GlyphStyle.SansSerif, >= 'a' and <= 'z') => 0x1D5BA + (c - 'a'),
        (GlyphStyle.SansSerif, >= 'A' and <= 'Z') => 0x1D5A0 + (c - 'A'),
        _ => c,
    };
}
