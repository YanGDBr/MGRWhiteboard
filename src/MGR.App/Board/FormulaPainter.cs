using System.Runtime.CompilerServices;

using Avalonia;
using Avalonia.Media;

using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Rendering;
using MGR.Rendering.Handwriting;
using MGR.Rendering.Ink;

namespace MGR.App.Board;

/// <summary>
/// Monta e desenha a notação no estilo de transcrição escolhido: escrita à mão caprichada (traços de
/// caneta, o padrão) ou tipográfica (fonte STIX). A lousa e a prévia das Preferências usam o mesmo
/// pintor, então a prévia mostra exatamente o que a lousa vai desenhar.
/// </summary>
internal sealed class FormulaPainter
{
    // Traços da escrita à mão já transformados em contorno, por layout (cada layout pertence a uma
    // expressão ou fórmula digitada e só é refeito quando ela muda).
    private readonly ConditionalWeakTable<MathLayout, PaintedHandwriting> _handwriting = [];

    public FormulaPainter(TranscriptionStyle style, LetterStyle? letters = null)
    {
        Style = style;
        var typeset = new AvaloniaGlyphMeasurer();
        Engine = style == TranscriptionStyle.Handwriting
            ? new MathLayoutEngine(new HandwritingGlyphMeasurer(typeset))
            : new MathLayoutEngine(typeset, letters);
    }

    public TranscriptionStyle Style { get; }

    public MathLayoutEngine Engine { get; }

    /// <summary>
    /// Desenha a notação com a origem (início da linha de base) em <paramref name="origin"/>. A cor de cada
    /// parte vem dos traços manuscritos de origem; <paramref name="seed"/> fixa as pequenas variações da escrita.
    /// </summary>
    public void Draw(DrawingContext context, MathLayout layout, Point origin, int seed, Func<IReadOnlyCollection<StrokeId>, IBrush> brushFor)
    {
        if (Style == TranscriptionStyle.Handwriting)
        {
            PaintedHandwriting painted = _handwriting.GetValue(layout, l => PaintedHandwriting.Create(l, seed));
            using (context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y)))
            {
                foreach ((StreamGeometry geometry, IReadOnlyCollection<StrokeId> sources) in painted.Strokes)
                {
                    context.DrawGeometry(brushFor(sources), null, geometry);
                }
            }

            DrawTypeset(context, painted.Fallback, [], origin, brushFor);
            return;
        }

        DrawTypeset(context, layout.Glyphs, layout.Rules, origin, brushFor);
    }

    /// <summary>Semente estável de um identificador (o hash de texto do .NET muda a cada execução).</summary>
    public static int SeedOf(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        return BitConverter.ToInt32(bytes) ^ BitConverter.ToInt32(bytes[4..]) ^ BitConverter.ToInt32(bytes[8..]) ^ BitConverter.ToInt32(bytes[12..]);
    }

    private static void DrawTypeset(
        DrawingContext context,
        IEnumerable<PlacedGlyph> glyphs,
        IEnumerable<PlacedRule> rules,
        Point origin,
        Func<IReadOnlyCollection<StrokeId>, IBrush> brushFor)
    {
        foreach (PlacedGlyph glyph in glyphs)
        {
            FormattedText text = AvaloniaGlyphMeasurer.Format(glyph.Text, glyph.FontSize, glyph.Style, brushFor(glyph.SourceStrokes));
            context.DrawText(text, new Point(origin.X + glyph.X, origin.Y + glyph.BaselineY - text.Baseline));
        }

        foreach (PlacedRule rule in rules)
        {
            context.FillRectangle(brushFor(rule.SourceStrokes), new Rect(origin.X + rule.X, origin.Y + rule.Y, rule.Width, rule.Thickness));
        }
    }

    /// <summary>Contornos prontos de uma notação escrita à mão, relativos à origem do layout.</summary>
    private sealed class PaintedHandwriting
    {
        private PaintedHandwriting(List<(StreamGeometry, IReadOnlyCollection<StrokeId>)> strokes, IReadOnlyList<PlacedGlyph> fallback)
        {
            Strokes = strokes;
            Fallback = fallback;
        }

        public List<(StreamGeometry Geometry, IReadOnlyCollection<StrokeId> Sources)> Strokes { get; }

        public IReadOnlyList<PlacedGlyph> Fallback { get; }

        public static PaintedHandwriting Create(MathLayout layout, int seed)
        {
            HandwrittenFormula formula = HandwritingInk.Write(layout, seed);
            var strokes = new List<(StreamGeometry, IReadOnlyCollection<StrokeId>)>(formula.Strokes.Length);
            foreach (HandwrittenStroke stroke in formula.Strokes)
            {
                StrokeOutlineOptions options = HandwritingInk.OutlineOptions(stroke.Width);
                strokes.Add((InkGeometry.Build(stroke.Points, options), stroke.SourceStrokes));
            }

            return new PaintedHandwriting(strokes, formula.FallbackGlyphs);
        }
    }

    /// <summary>Layout de uma fórmula digitada (para a prévia das Preferências).</summary>
    public MathLayout Layout(string formula, double fontSize) =>
        Engine.Layout(MathTextParser.Parse(formula), fontSize);
}
