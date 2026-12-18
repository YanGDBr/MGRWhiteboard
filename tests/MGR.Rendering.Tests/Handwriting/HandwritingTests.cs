using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Rendering.Handwriting;

namespace MGR.Rendering.Tests.Handwriting;

public sealed class HandwritingTests
{
    // Tudo o que o reconhecimento e a fórmula digitada podem produzir (vocabulário do modelo, letras que a
    // caixa por tamanho e a química tornam maiúsculas, e os comandos da entrada digitada).
    private const string Vocabulary =
        "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZαβδΔθλμπρσΣ∫ωγεζηινξτφψΓΛΞΦΨΩκχΘΠ√%°,|↑↓∈∉⊂⊄⊃⊆⊇∪∩∅∀∃{}ℕℤℚℝℂ!…∠≅∼∥⊥≈∝≡⇔⌒+−=·±/<>≤≥≠∞→←⇀↽⇌⇒()[]×÷";

    [Fact]
    public void EverySymbolTheAppProducesHasAHandwrittenGlyph()
    {
        HandwrittenGlyphs glyphs = HandwrittenGlyphs.Default;

        string[] missing = [.. HandwrittenGlyphs.Characters(Vocabulary).Where(c => !glyphs.CanWrite(c))];

        Assert.Empty(missing);
    }

    [Fact]
    public void IntegralUsesOneContinuousStroke()
    {
        Assert.True(HandwrittenGlyphs.Default.TryGet("∫", out HandwrittenGlyph? glyph));
        Assert.Single(glyph.Strokes);
    }

    [Fact]
    public void GlyphsStayInsideTheirBoxes()
    {
        // Com folga para a inclinação e as pontas: nada pode invadir muito o vizinho nem passar das linhas.
        foreach (string symbol in HandwrittenGlyphs.Default.Symbols)
        {
            Assert.True(HandwrittenGlyphs.Default.TryGet(symbol, out HandwrittenGlyph? glyph));
            foreach ((double x, double y) in glyph.Strokes.SelectMany(s => s))
            {
                Assert.InRange(x, -0.05, glyph.Advance + 0.08);
                Assert.InRange(y, -0.80, 0.30);
            }
        }
    }

    [Fact]
    public void GlyphFileErrorsPointToTheLine()
    {
        var error = Assert.Throws<FormatException>(() => HandwrittenGlyphs.Parse("# comentário\na 0.5 | M 0 0 L 1 1\nb 0.5 | M 0 0 X 1 1"));

        Assert.Contains("linha 3", error.Message, StringComparison.Ordinal);
        Assert.True(HandwrittenGlyphs.Parse("U+007C 0.2 | M 0.1 -0.7 L 0.1 0.2").CanWrite("|"));
    }

    [Fact]
    public void MeasurerUsesTheGlyphWidthAndFallsBackForUnknownSymbols()
    {
        var measurer = new HandwritingGlyphMeasurer(new FixedMeasurer());
        HandwrittenGlyphs.Default.TryGet("x", out HandwrittenGlyph? x);

        Assert.Equal(x!.Advance * 40, measurer.Measure("x", 40, GlyphStyle.Italic).Width, 6);
        Assert.Equal(123, measurer.Measure("∮", 40, GlyphStyle.Upright).Width);
    }

    [Fact]
    public void SameFormulaIsAlwaysWrittenTheSameWay()
    {
        MathLayout layout = Layout(Row(Symbol("x", SymbolRole.Identifier), Symbol("+", SymbolRole.Operator), Symbol("1", SymbolRole.Digit)));

        HandwrittenFormula first = HandwritingInk.Write(layout, seed: 42);
        HandwrittenFormula again = HandwritingInk.Write(layout, seed: 42);
        HandwrittenFormula other = HandwritingInk.Write(layout, seed: 7);

        Assert.Equal(Points(first), Points(again));
        Assert.NotEqual(Points(first), Points(other));
    }

    [Fact]
    public void RepeatedLettersAreNotIdenticalCopies()
    {
        MathLayout layout = Layout(Row(Symbol("x", SymbolRole.Identifier), Symbol("x", SymbolRole.Identifier)));
        HandwrittenFormula formula = HandwritingInk.Write(layout, seed: 1);
        double advance = layout.Glyphs[1].X - layout.Glyphs[0].X;

        // O segundo x, trazido para a posição do primeiro, não coincide com ele, mas fica bem perto.
        InkPoint a = formula.Strokes[0].Points[0];
        InkPoint b = formula.Strokes[2].Points[0];
        double difference = Math.Abs(b.X - advance - a.X) + Math.Abs(b.Y - a.Y);
        Assert.InRange(difference, 0.01, 0.1 * 40);
    }

    [Fact]
    public void GlyphsAFontWritesAreLeftToItAndTheFractionBarStaysAStroke()
    {
        var fraction = new FractionNode(Symbol("x", SymbolRole.Identifier), Symbol("2", SymbolRole.Digit), [StrokeId.New()]);
        MathLayout layout = Layout(fraction);

        // A fonte manuscrita escreve só o x; o 2 e a barra continuam sendo traços da caneta.
        HandwrittenFormula formula = HandwritingInk.Write(layout, seed: 5, typedByFont: text => text == "x");

        Assert.Equal(["x"], formula.FallbackGlyphs.Select(g => g.Text));
        HandwrittenFormula plain = HandwritingInk.Write(layout, seed: 5);
        Assert.Empty(plain.FallbackGlyphs);
        Assert.True(formula.Strokes.Length < plain.Strokes.Length);
        Assert.Contains(formula.Strokes, s => s.SourceStrokes.SequenceEqual(fraction.BarStrokes));
    }

    [Fact]
    public void EveryStrokeKeepsTheHandwrittenStrokesItStandsFor()
    {
        StrokeId bar = StrokeId.New();
        var fraction = new FractionNode(Symbol("1", SymbolRole.Digit), Symbol("2", SymbolRole.Digit), [bar]);

        HandwrittenFormula formula = HandwritingInk.Write(Layout(fraction), seed: 3);

        Assert.Contains(formula.Strokes, s => s.SourceStrokes.SequenceEqual([bar]));
        Assert.All(formula.Strokes, s => Assert.False(s.SourceStrokes.IsEmpty));
        Assert.Empty(formula.FallbackGlyphs);
    }

    [Fact]
    public void SymbolsWithoutGlyphUseTheFallbackFont()
    {
        HandwrittenFormula formula = HandwritingInk.Write(Layout(Row(Symbol("∮", SymbolRole.Operator), Symbol("x", SymbolRole.Identifier))), seed: 5);

        Assert.Equal("∮", Assert.Single(formula.FallbackGlyphs).Text);
        Assert.NotEmpty(formula.Strokes);
    }

    [Fact]
    public void EachPenWritesWithItsOwnWidthAndSlant()
    {
        MathLayout layout = Layout(Row(Symbol("x", SymbolRole.Identifier), Symbol("2", SymbolRole.Digit)));

        double Width(HandwritingPen pen) => HandwritingInk.Write(layout, seed: 9, pen: pen).Strokes.Max(s => s.Width);

        // O marcador é o mais grosso e a caneta fina, a mais fina; a mesma caneta escreve sempre igual.
        Assert.True(Width(HandwritingPen.Marker) > 1.4 * Width(HandwritingPen.Neat));
        Assert.True(Width(HandwritingPen.Fine) < 0.8 * Width(HandwritingPen.Neat));
        Assert.Equal(
            HandwritingInk.Write(layout, seed: 9, pen: HandwritingPen.Quick).Strokes.SelectMany(s => s.Points),
            HandwritingInk.Write(layout, seed: 9, pen: HandwritingPen.Quick).Strokes.SelectMany(s => s.Points));
        Assert.True(HandwritingPenStyle.Quick.Slant > HandwritingPenStyle.Neat.Slant);
        Assert.True(HandwritingPenStyle.Fine.Slant < HandwritingPenStyle.Neat.Slant);

        // Marcador e caneta fina têm espessura constante; a caprichada e a corrida simulam pressão.
        Assert.False(HandwritingInk.OutlineOptions(3, HandwritingPen.Marker).SimulatePressure);
        Assert.True(HandwritingInk.OutlineOptions(3, HandwritingPen.Quick).SimulatePressure);
    }

    [Fact]
    public void PenSlowsDownAtTheEndsOfAStroke()
    {
        // Reta de 1 em: os pontos ficam mais juntos nas pontas (caneta lenta, traço mais cheio) que no meio.
        List<(double X, double Y)> line = [.. Enumerable.Range(0, 201).Select(i => (i * 0.5, 0.0))];

        ImmutableArray<InkPoint> paced = HandwritingInk.Pace(line, 100);

        double first = paced[1].X - paced[0].X;
        double middle = paced[(paced.Length / 2) + 1].X - paced[paced.Length / 2].X;
        Assert.True(middle > 1.5 * first, $"meio {middle:F2}, começo {first:F2}");
        Assert.Equal(100, paced[^1].X, 6);
    }

    private static MathLayout Layout(MathNode node) =>
        new MathLayoutEngine(new HandwritingGlyphMeasurer(new FixedMeasurer())).Layout(node, 40);

    private static RowNode Row(params MathNode[] children) => new([.. children]);

    private static SymbolNode Symbol(string value, SymbolRole role) => new(value, role, [StrokeId.New()]);

    private static List<(double, double)> Points(HandwrittenFormula formula) =>
        [.. formula.Strokes.SelectMany(s => s.Points).Select(p => (Math.Round(p.X, 9), Math.Round(p.Y, 9)))];

    private sealed class FixedMeasurer : IGlyphMeasurer
    {
        public GlyphExtent Measure(string text, double fontSize, GlyphStyle style) => new(123, 0.7 * fontSize, 0.2 * fontSize);
    }
}
