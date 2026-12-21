using System.Runtime.CompilerServices;

using Avalonia;
using Avalonia.Media;

using MGR.App.Settings;
using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Rendering;
using MGR.Rendering.Handwriting;
using MGR.Rendering.Ink;

namespace MGR.App.Board;

/// <summary>
/// Aparência completa da transcrição: escrita à mão (com a caneta escolhida) ou tipográfica (com a fonte
/// e o estilo das letras escolhidos). Só a aparência; a árvore da expressão é a mesma em todas.
/// </summary>
public sealed record TranscriptionLook(
    TranscriptionStyle Style, HandwritingPen Pen, TypesetFont Font, LetterStyle Letters, HandwritingFont Hand = HandwritingFont.None, MathNotation Notation = MathNotation.Brazilian)
{
    public static TranscriptionLook Default { get; } = new(TranscriptionStyle.Handwriting, HandwritingPen.Neat, TypesetFont.Stix, LetterStyle.Italic);
}

/// <summary>
/// Monta e desenha a notação na aparência de transcrição escolhida: escrita à mão (traços de caneta, o
/// padrão) ou tipográfica (fonte). A lousa e a prévia das Preferências usam o mesmo pintor, então a
/// prévia mostra exatamente o que a lousa vai desenhar.
/// </summary>
internal sealed class FormulaPainter
{
    // Traços da escrita à mão já transformados em contorno, por layout (cada layout pertence a uma
    // expressão ou fórmula digitada e só é refeito quando ela muda).
    private readonly ConditionalWeakTable<MathLayout, PaintedHandwriting> _handwriting = [];

    // Desenha os glifos tipográficos: na fonte escolhida, ou na STIX para os símbolos sem traçado à mão.
    private readonly AvaloniaGlyphMeasurer _typeset;

    // Fonte manuscrita escolhida para a escrita à mão (nula: só os traçados do app).
    private readonly HandwritingTypeface? _hand;

    public FormulaPainter(TranscriptionLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        Look = look;
        bool brazilian = look.Notation == MathNotation.Brazilian;
        string separator = look.Notation == MathNotation.International ? "." : ",";
        if (look.Style == TranscriptionStyle.Handwriting)
        {
            _typeset = new AvaloniaGlyphMeasurer();
            _hand = HandwritingTypeface.For(look.Hand);
            IGlyphMeasurer strokes = new HandwritingGlyphMeasurer(_typeset);
            Engine = new MathLayoutEngine(_hand is null ? strokes : new HandwritingFontMeasurer(_hand, strokes), null, brazilian, separator);
        }
        else
        {
            _typeset = new AvaloniaGlyphMeasurer(look.Font);
            Engine = new MathLayoutEngine(_typeset, look.Letters, brazilian, separator);
        }
    }

    public TranscriptionLook Look { get; }

    public TranscriptionStyle Style => Look.Style;

    public MathLayoutEngine Engine { get; }

    /// <summary>
    /// Desenha a notação com a origem (início da linha de base) em <paramref name="origin"/>. A cor de cada
    /// parte vem dos traços manuscritos de origem; <paramref name="seed"/> fixa as pequenas variações da escrita.
    /// </summary>
    public void Draw(DrawingContext context, MathLayout layout, Point origin, int seed, Func<IReadOnlyCollection<StrokeId>, IBrush> brushFor,
        double progress = 1, bool writing = false)
    {
        if (progress < 1 && (!writing || Style != TranscriptionStyle.Handwriting || _hand is not null))
        {
            using var opacity = context.PushOpacity(progress * (2 - progress));
            if (writing)
            {
                double pad = layout.Ascent + layout.Descent;
                using var clip = context.PushClip(new Rect(origin.X - pad, origin.Y - (2 * pad),
                    pad + ((layout.Width + pad) * progress), 4 * pad));
                Draw(context, layout, origin, seed, brushFor);
                return;
            }

            Draw(context, layout, origin, seed, brushFor);
            return;
        }

        if (Style == TranscriptionStyle.Handwriting)
        {
            PaintedHandwriting painted = _handwriting.GetValue(layout, l => PaintedHandwriting.Create(l, seed, Look.Pen, _hand));
            using (context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y)))
            {
                double count = painted.Strokes.Count * progress;
                for (int i = 0; i < count; i++)
                {
                    var (geometry, sources) = painted.Strokes[i];
                    if (i + 1 > count)
                    {
                        // Só o traço em andamento precisa de outro contorno.
                        HandwrittenStroke stroke = painted.Ink[i];
                        int n = Math.Max(1, (int)Math.Ceiling(stroke.Points.Length * (count - i)));
                        geometry = InkGeometry.Build(stroke.Points[..n], HandwritingInk.OutlineOptions(stroke.Width, Look.Pen));
                    }

                    context.DrawGeometry(brushFor(sources), null, geometry);
                }
            }

            using var fallbackOpacity = context.PushOpacity(progress);
            DrawTypeset(context, painted.Fallback.Where(g => _hand?.Covers(g.Text) != true), [], [], origin, brushFor);
            if (_hand is not null)
            {
                DrawHandFont(context, _hand, painted.Fallback, origin, seed, brushFor);
            }

            return;
        }

        DrawTypeset(context, layout.Glyphs, layout.Rules, layout.Paths, origin, brushFor);
    }

    /// <summary>Semente estável de um identificador (o hash de texto do .NET muda a cada execução).</summary>
    public static int SeedOf(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        return BitConverter.ToInt32(bytes) ^ BitConverter.ToInt32(bytes[4..]) ^ BitConverter.ToInt32(bytes[8..]) ^ BitConverter.ToInt32(bytes[12..]);
    }

    /// <summary>
    /// Letras da fonte manuscrita, cada uma com um pouco de giro, tamanho e altura sorteados pela semente e
    /// pela posição: a mesma fórmula sai sempre igual, e duas letras iguais nunca saem idênticas.
    /// </summary>
    private static void DrawHandFont(
        DrawingContext context,
        HandwritingTypeface hand,
        IReadOnlyList<PlacedGlyph> glyphs,
        Point origin,
        int seed,
        Func<IReadOnlyCollection<StrokeId>, IBrush> brushFor)
    {
        for (int i = 0; i < glyphs.Count; i++)
        {
            PlacedGlyph glyph = glyphs[i];
            if (!hand.Covers(glyph.Text))
            {
                continue;
            }

            FormattedText text = hand.Create(glyph.Text, glyph.FontSize, brushFor(glyph.SourceStrokes));
            ulong state = ((ulong)(uint)seed << 32) ^ ((ulong)(uint)i * 0x9E3779B97F4A7C15UL);
            double angle = 2.2 * Math.PI / 180 * Jitter(ref state);
            double scale = 1 + (0.035 * Jitter(ref state));
            double shiftY = 0.02 * glyph.FontSize * Jitter(ref state);
            double shiftX = 0.012 * glyph.FontSize * Jitter(ref state);

            // Gira e escala em torno do meio da letra, na altura do x.
            var center = new Point(origin.X + glyph.X + (text.WidthIncludingTrailingWhitespace / 2), origin.Y + glyph.BaselineY - (0.3 * glyph.FontSize));
            Matrix around = Matrix.CreateTranslation(-center.X, -center.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateRotation(angle) *
                Matrix.CreateTranslation(center.X + shiftX, center.Y + shiftY);
            using (context.PushTransform(around))
            {
                context.DrawText(text, new Point(origin.X + glyph.X, origin.Y + glyph.BaselineY - text.Baseline));
            }
        }
    }

    /// <summary>Sorteio entre −1 e 1 (SplitMix64).</summary>
    private static double Jitter(ref ulong state)
    {
        ulong z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return ((z >> 11) * (1.0 / (1UL << 53)) * 2) - 1;
    }

    private void DrawTypeset(
        DrawingContext context,
        IEnumerable<PlacedGlyph> glyphs,
        IEnumerable<PlacedRule> rules,
        IEnumerable<PlacedPath> paths,
        Point origin,
        Func<IReadOnlyCollection<StrokeId>, IBrush> brushFor)
    {
        foreach (PlacedGlyph glyph in glyphs)
        {
            FormattedText text = _typeset.Create(glyph.Text, glyph.FontSize, glyph.Style, brushFor(glyph.SourceStrokes));
            context.DrawText(text, new Point(origin.X + glyph.X, origin.Y + glyph.BaselineY - text.Baseline));
        }

        foreach (PlacedRule rule in rules)
        {
            context.FillRectangle(brushFor(rule.SourceStrokes), new Rect(origin.X + rule.X, origin.Y + rule.Y, rule.Width, rule.Thickness));
        }

        foreach (PlacedPath path in paths)
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext figure = geometry.Open())
            {
                figure.BeginFigure(new Point(origin.X + path.Points[0].X, origin.Y + path.Points[0].Y), isFilled: false);
                foreach ((double x, double y) in path.Points.Skip(1))
                {
                    figure.LineTo(new Point(origin.X + x, origin.Y + y));
                }

                figure.EndFigure(isClosed: false);
            }

            var pen = new Pen(brushFor(path.SourceStrokes), path.Thickness, lineCap: PenLineCap.Round) { LineJoin = PenLineJoin.Round };
            context.DrawGeometry(null, pen, geometry);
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

        public required IReadOnlyList<HandwrittenStroke> Ink { get; init; }

        public IReadOnlyList<PlacedGlyph> Fallback { get; }

        public static PaintedHandwriting Create(MathLayout layout, int seed, HandwritingPen pen, HandwritingTypeface? hand)
        {
            HandwrittenFormula formula = HandwritingInk.Write(layout, seed, pen: pen, typedByFont: hand is null ? null : hand.Covers);
            var strokes = new List<(StreamGeometry, IReadOnlyCollection<StrokeId>)>(formula.Strokes.Length);
            foreach (HandwrittenStroke stroke in formula.Strokes)
            {
                StrokeOutlineOptions options = HandwritingInk.OutlineOptions(stroke.Width, pen);
                strokes.Add((InkGeometry.Build(stroke.Points, options), stroke.SourceStrokes));
            }

            return new PaintedHandwriting(strokes, formula.FallbackGlyphs) { Ink = formula.Strokes };
        }
    }

    /// <summary>Layout de uma fórmula digitada (para a prévia das Preferências).</summary>
    public MathLayout Layout(string formula, double fontSize) =>
        Engine.Layout(MathTextParser.Parse(formula), fontSize);
}
