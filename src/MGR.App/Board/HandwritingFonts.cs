using System.Globalization;

using Avalonia;
using Avalonia.Media;

using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App.Board;

/// <summary>
/// Fonte manuscrita da escrita à mão. <see cref="None"/> usa só os traçados do próprio app; as outras são
/// fontes do Google Fonts (SIL OFL 1.1) embutidas no app, em assets/fonts/handwriting.
/// </summary>
public enum HandwritingFont
{
    None,
    Caveat,
    Kalam,
    PatrickHand,
    ArchitectsDaughter,
    GochiHand,
    ShadowsIntoLight,
    IndieFlower,
    Handlee,
    ReenieBeanie,
    CoveredByYourGrace,
    Mynerve,
    PlaypenSans,
}

/// <summary>
/// Uma fonte manuscrita pronta para escrever fórmulas: letras, algarismos e sinais simples saem dela, numa
/// escala em que as minúsculas e os algarismos têm quase a mesma altura dos traçados do app (as fontes manuscritas variam muito
/// de tamanho). O resto (integral, somatório, setas, chaves) fica com os traçados, que se esticam e se
/// encaixam na estrutura da fórmula.
/// </summary>
internal sealed class HandwritingTypeface
{
    // Alturas nos traçados do app (Glyphs.txt), em em: maiúsculas e algarismos, e o x.
    private const double CapHeight = 0.70;
    private const double XHeight = 0.46;

    // Sinais que a fonte desenha, se tiver; os outros símbolos (∫, Σ, setas, chaves...) ficam com os traçados.
    private const string Signs = "+-−=×÷·.,:;!?'′″()[]<>≤≥≠≈±%°/|";

    private static readonly Dictionary<HandwritingFont, HandwritingTypeface> Loaded = [];

    private readonly Typeface _typeface;
    private readonly GlyphTypeface _glyphs;
    private readonly Dictionary<string, bool> _covers = new(StringComparer.Ordinal);

    private HandwritingTypeface(HandwritingFont font)
    {
        Font = font;
        _typeface = new Typeface(new FontFamily($"avares://MGRWhiteboard/Assets/Fonts/Handwriting#{FamilyOf(font)}"));
        _glyphs = _typeface.GlyphTypeface;
        Scale = MeasureScale();
    }

    public HandwritingFont Font { get; }

    /// <summary>Quanto a fonte é aumentada para as maiúsculas ficarem com a altura dos traçados do app.</summary>
    public double Scale { get; }

    /// <summary>A fonte manuscrita, carregada uma vez só; nula para <see cref="HandwritingFont.None"/>.</summary>
    public static HandwritingTypeface? For(HandwritingFont font)
    {
        if (font == HandwritingFont.None || !Enum.IsDefined(font))
        {
            return null;
        }

        lock (Loaded)
        {
            if (!Loaded.TryGetValue(font, out HandwritingTypeface? typeface))
            {
                typeface = new HandwritingTypeface(font);
                Loaded[font] = typeface;
            }

            return typeface;
        }
    }

    /// <summary>Nome da família dentro do arquivo da fonte.</summary>
    public static string FamilyOf(HandwritingFont font) => font switch
    {
        HandwritingFont.PatrickHand => "Patrick Hand",
        HandwritingFont.ArchitectsDaughter => "Architects Daughter",
        HandwritingFont.GochiHand => "Gochi Hand",
        HandwritingFont.ShadowsIntoLight => "Shadows Into Light",
        HandwritingFont.IndieFlower => "Indie Flower",
        HandwritingFont.ReenieBeanie => "Reenie Beanie",
        HandwritingFont.CoveredByYourGrace => "Covered By Your Grace",
        HandwritingFont.PlaypenSans => "Playpen Sans",
        _ => font.ToString(),
    };

    /// <summary>Caneta dos traços que a fonte não desenha (barras de fração, raízes), com espessura parecida com a dela.</summary>
    public static HandwritingPen PenFor(HandwritingFont font) => font switch
    {
        HandwritingFont.GochiHand or HandwritingFont.CoveredByYourGrace => HandwritingPen.Marker,
        HandwritingFont.ShadowsIntoLight or HandwritingFont.ReenieBeanie or HandwritingFont.Caveat => HandwritingPen.Quick,
        HandwritingFont.ArchitectsDaughter or HandwritingFont.IndieFlower => HandwritingPen.Fine,
        _ => HandwritingPen.Neat,
    };

    /// <summary>A fonte escreve o texto: só letras, algarismos e sinais simples, e só se ela tiver todos os caracteres.</summary>
    public bool Covers(string text)
    {
        lock (_covers)
        {
            if (!_covers.TryGetValue(text, out bool covers))
            {
                covers = text.Length > 0 && HandwrittenGlyphs.Characters(text).All(c =>
                    c.Length == 1 && (char.IsLetterOrDigit(c[0]) || Signs.Contains(c[0], StringComparison.Ordinal)) &&
                    _glyphs.CharacterToGlyphMap.ContainsGlyph(c[0]));
                _covers[text] = covers;
            }

            return covers;
        }
    }

    /// <summary>Texto na fonte, já no tamanho que casa com os traçados do app.</summary>
    public FormattedText Create(string text, double fontSize, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, Math.Max(fontSize * Scale, 0.01), brush);

    private double MeasureScale()
    {
        // Fórmulas têm mais minúsculas e algarismos que maiúsculas: a escala é a média das que igualam a altura
        // do "x" e a do "2" às dos traçados. Sem geometria (sem o desenho da plataforma), fica como está.
        const double Size = 100;
        double x = InkHeight("x", Size), two = InkHeight("2", Size);
        return x > Size * 0.1 && two > Size * 0.2 ? ((XHeight * Size / x) + (CapHeight * Size / two)) / 2 : 1;
    }

    private double InkHeight(string text, double size)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, size, Brushes.Black);
        return formatted.BuildGeometry(default)?.Bounds.Height ?? 0;
    }
}

/// <summary>
/// Mede os símbolos da escrita à mão com uma fonte manuscrita: o que a fonte escreve é medido por ela, e o
/// resto pelos traçados do app (ou pela fonte de reserva, como sempre).
/// </summary>
internal sealed class HandwritingFontMeasurer(HandwritingTypeface font, IGlyphMeasurer strokes) : IGlyphMeasurer
{
    public GlyphExtent Measure(string text, double fontSize, GlyphStyle style) =>
        font.Covers(text)
            ? new GlyphExtent(
                font.Create(text, fontSize, Brushes.Black).WidthIncludingTrailingWhitespace,
                HandwritingGlyphMeasurer.Ascent * fontSize,
                HandwritingGlyphMeasurer.Descent * fontSize)
            : strokes.Measure(text, fontSize, style);
}
