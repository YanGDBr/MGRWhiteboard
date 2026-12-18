using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Ink;

namespace MGR.Rendering.Tests;

public sealed class MathLayoutEngineTests
{
    private readonly MathLayoutEngine _engine = new(new FixedMeasurer());

    [Fact]
    public void ExponentIsSmallerAndRaisedAndKeepsItsStrokes()
    {
        StrokeId exponentStroke = StrokeId.New();
        var root = new ScriptNode(Symbol("x", SymbolRole.Identifier), Symbol("2", SymbolRole.Digit, exponentStroke), null);

        MathLayout layout = _engine.Layout(root, 40);

        PlacedGlyph x = layout.Glyphs.Single(g => g.Text == "x");
        PlacedGlyph two = layout.Glyphs.Single(g => g.Text == "2");
        Assert.True(two.FontSize < x.FontSize);
        Assert.True(two.BaselineY < x.BaselineY);
        Assert.True(two.X >= x.X + x.Metrics.Width);
        Assert.Equal([exponentStroke], two.SourceStrokes);
    }

    [Fact]
    public void FractionPutsNumeratorAboveAndDenominatorBelowTheRule()
    {
        var root = new FractionNode(Symbol("1", SymbolRole.Digit), Symbol("2", SymbolRole.Digit), [StrokeId.New()]);

        MathLayout layout = _engine.Layout(root, 40);

        PlacedRule rule = Assert.Single(layout.Rules);
        Assert.True(layout.Glyphs.Single(g => g.Text == "1").Bottom <= rule.Y);
        Assert.True(layout.Glyphs.Single(g => g.Text == "2").Top >= rule.Y + rule.Thickness);
    }

    [Fact]
    public void VariablesAreItalicByStyleWithoutChangingTheSymbol()
    {
        MathLayout layout = _engine.Layout(
            new RowNode([Symbol("2", SymbolRole.Digit), Symbol("x", SymbolRole.Identifier)]), 40);

        Assert.Equal(GlyphStyle.Upright, layout.Glyphs.Single(g => g.Text == "2").Style);
        Assert.Equal(GlyphStyle.Italic, layout.Glyphs.Single(g => g.Text == "x").Style);
    }

    [Fact]
    public void LetterStyleWithExceptionsOnlyChangesLetters()
    {
        var letters = new LetterStyle(GlyphStyle.Script) { Exceptions = System.Collections.Immutable.ImmutableDictionary<string, GlyphStyle>.Empty.Add("y", GlyphStyle.Upright) };
        var row = new RowNode([
            new SymbolNode("x", SymbolRole.Identifier, []),
            new SymbolNode("y", SymbolRole.Identifier, []),
            new SymbolNode("2", SymbolRole.Digit, []),
        ]);

        MathLayout layout = new MathLayoutEngine(new FixedMeasurer(), letters).Layout(row, 20);

        Assert.Equal(GlyphStyle.Script, layout.Glyphs.Single(g => g.Text == "x").Style);
        Assert.Equal(GlyphStyle.Upright, layout.Glyphs.Single(g => g.Text == "y").Style);
        Assert.Equal(GlyphStyle.Upright, layout.Glyphs.Single(g => g.Text == "2").Style);
        // A árvore continua guardando a letra simples.
        Assert.Equal("x", layout.Glyphs.Single(g => g.Style == GlyphStyle.Script).Text);
    }

    [Fact]
    public void OperatorsGetSpaceAroundThem()
    {
        MathLayout tight = _engine.Layout(new RowNode([Symbol("2", SymbolRole.Digit), Symbol("3", SymbolRole.Digit)]), 40);
        MathLayout spaced = _engine.Layout(
            new RowNode([Symbol("2", SymbolRole.Digit), Symbol("+", SymbolRole.Operator), Symbol("3", SymbolRole.Digit)]), 40);

        double gap = spaced.Glyphs.Single(g => g.Text == "+").X - spaced.Glyphs.Single(g => g.Text == "2").Metrics.Width;
        Assert.True(gap > 0);
        Assert.True(spaced.Width > tight.Width + spaced.Glyphs.Single(g => g.Text == "+").Metrics.Width);
    }

    [Fact]
    public void ReadableTextUsesUnicodeScriptsAndSlashFractions()
    {
        var root = new RowNode(
        [
            new ScriptNode(Symbol("x", SymbolRole.Identifier), Symbol("2", SymbolRole.Digit), null),
            Symbol("=", SymbolRole.Relation),
            new FractionNode(Symbol("3", SymbolRole.Digit), Symbol("4", SymbolRole.Digit), [StrokeId.New()]),
        ]);

        Assert.Equal("x² = 3/4", ReadableText.Format(root));
    }

    private static SymbolNode Symbol(string value, SymbolRole role, StrokeId? stroke = null) =>
        new(value, role, [stroke ?? StrokeId.New()]);

    [Fact]
    public void SystemStacksTheLinesBesideATallBrace()
    {
        var system = new SystemNode(
        [
            new RowNode([Symbol("x", SymbolRole.Identifier), Symbol("=", SymbolRole.Relation), Symbol("1", SymbolRole.Digit)]),
            new RowNode([Symbol("y", SymbolRole.Identifier), Symbol("=", SymbolRole.Relation), Symbol("2", SymbolRole.Digit)]),
        ], []);

        MathLayout layout = _engine.Layout(system, 20);

        PlacedGlyph brace = layout.Glyphs[0];
        Assert.Equal("{", brace.Text);
        PlacedGlyph x = layout.Glyphs.Single(g => g.Text == "x"), y = layout.Glyphs.Single(g => g.Text == "y");
        Assert.True(y.BaselineY > x.BaselineY + 20, "a segunda linha fica embaixo da primeira");
        Assert.Equal(x.X, y.X, 6);
        Assert.True(x.X > brace.X + brace.Metrics.Width - 1e-9, "as linhas ficam à direita da chave");
        Assert.True(brace.Top <= x.Top + 1e-6 && brace.Bottom >= y.Bottom - 1e-6, "a chave cobre as duas linhas");

        // Primeira parte mais longa em cima: os "=" ficam na mesma coluna.
        var aligned = new SystemNode(
        [
            new RowNode([Symbol("x", SymbolRole.Identifier), Symbol("+", SymbolRole.Operator), Symbol("y", SymbolRole.Identifier), Symbol("=", SymbolRole.Relation), Symbol("1", SymbolRole.Digit)]),
            new RowNode([Symbol("y", SymbolRole.Identifier), Symbol("=", SymbolRole.Relation), Symbol("2", SymbolRole.Digit)]),
        ], []);
        PlacedGlyph[] equals = [.. _engine.Layout(aligned, 20).Glyphs.Where(g => g.Text == "=")];
        Assert.Equal(2, equals.Length);
        Assert.Equal(equals[0].X, equals[1].X, 6);
    }

    [Fact]
    public void RootSignCoversTheRadicandAndGrowsWithIt()
    {
        MathLayout small = _engine.Layout(new RootNode(Symbol("x", SymbolRole.Identifier), null, []), 20);
        MathLayout tall = _engine.Layout(new RootNode(new FractionNode(Symbol("a", SymbolRole.Identifier), Symbol("b", SymbolRole.Identifier), []), null, []), 20);

        PlacedPath sign = Assert.Single(small.Paths);
        PlacedGlyph x = Assert.Single(small.Glyphs);
        Assert.True(sign.Points[^1].X >= x.X + x.Metrics.Width, "o traço de cima passa do fim do radicando");
        Assert.True(sign.Top < x.Top, "o traço de cima fica acima do radicando");
        Assert.True(sign.Points[2].X < x.X, "a ponta do sinal fica à esquerda do radicando");
        Assert.True(small.Ascent >= -sign.Top);
        Assert.True(Assert.Single(tall.Paths).Bottom - Assert.Single(tall.Paths).Top > sign.Bottom - sign.Top, "o sinal cresce com o radicando");
    }

    [Fact]
    public void RootIndexSitsSmallInTheCornerAndAWideOnePushesTheSign()
    {
        MathLayout cube = _engine.Layout(new RootNode(Symbol("x", SymbolRole.Identifier), Symbol("3", SymbolRole.Digit), []), 20);
        PlacedGlyph three = cube.Glyphs.Single(g => g.Text == "3");
        PlacedGlyph x = cube.Glyphs.Single(g => g.Text == "x");
        PlacedPath sign = Assert.Single(cube.Paths);

        Assert.True(three.FontSize < x.FontSize);
        Assert.True(three.X >= 0 && three.X + three.Metrics.Width <= sign.Points[2].X + 1e-9, "o índice fica antes da ponta do sinal");
        Assert.True(three.BaselineY < sign.Points[0].Y, "o índice fica acima da ponta");

        var wide = new RowNode([Symbol("1", SymbolRole.Digit), Symbol("0", SymbolRole.Digit), Symbol("0", SymbolRole.Digit)]);
        MathLayout hundredth = _engine.Layout(new RootNode(Symbol("x", SymbolRole.Identifier), wide, []), 20);
        Assert.True(hundredth.Glyphs.Min(g => g.X) >= -1e-9, "nada sai para a esquerda da origem");
        Assert.True(Assert.Single(hundredth.Paths).Left > sign.Left, "um índice largo empurra o sinal");
    }

    [Fact]
    public void FunctionNamesAreUprightInBrazilianSpellingWithRoomBeforeTheArgument()
    {
        // sen²x + tg x: o expoente fica colado ao nome, e o argumento vem depois de um espaço.
        var row = new RowNode(
        [
            new ScriptNode(Symbol("sin", SymbolRole.Function), Symbol("2", SymbolRole.Digit), null),
            Symbol("x", SymbolRole.Identifier),
            Symbol("+", SymbolRole.Operator),
            Symbol("tan", SymbolRole.Function),
            Symbol("x", SymbolRole.Identifier),
        ]);

        MathLayout layout = new MathLayoutEngine(new FixedMeasurer(), LetterStyle.Italic).Layout(row, 20);

        PlacedGlyph sen = layout.Glyphs.Single(g => g.Text == "sen");
        PlacedGlyph two = layout.Glyphs.Single(g => g.Text == "2");
        PlacedGlyph tg = layout.Glyphs.Single(g => g.Text == "tg");
        PlacedGlyph[] xs = [.. layout.Glyphs.Where(g => g.Text == "x").OrderBy(g => g.X)];
        Assert.Equal(GlyphStyle.Upright, sen.Style);
        Assert.Equal(GlyphStyle.Upright, tg.Style);
        Assert.Equal(GlyphStyle.Italic, xs[0].Style);
        Assert.True(two.X - (sen.X + sen.Metrics.Width) < 0.1 * 20, "o expoente fica colado ao nome");
        Assert.True(xs[0].X - (two.X + two.Metrics.Width) >= 0.15 * 20, "o argumento vem depois de um espaço");
        Assert.True(xs[1].X - (tg.X + tg.Metrics.Width) >= 0.15 * 20);

        // cotg(x): o parêntese vem colado ao nome.
        MathLayout paren = new MathLayoutEngine(new FixedMeasurer()).Layout(new RowNode(
            [Symbol("cot", SymbolRole.Function), Symbol("(", SymbolRole.Other), Symbol("x", SymbolRole.Identifier), Symbol(")", SymbolRole.Other)]), 20);
        PlacedGlyph cotg = paren.Glyphs.Single(g => g.Text == "cotg");
        PlacedGlyph open = paren.Glyphs.Single(g => g.Text == "(");
        Assert.True(open.X - (cotg.X + cotg.Metrics.Width) < 0.05 * 20);
    }

    [Fact]
    public void DecimalCommaIsTightAndSeparatorCommaHasRoomAfter()
    {
        MathLayout number = _engine.Layout(MathTextParser.Parse("3,14"), 20);
        PlacedGlyph three = number.Glyphs.Single(g => g.Text == "3");
        PlacedGlyph comma = number.Glyphs.Single(g => g.Text == ",");
        PlacedGlyph one = number.Glyphs.Single(g => g.Text == "1");
        Assert.True(comma.X - (three.X + three.Metrics.Width) < 1e-9 && one.X - (comma.X + comma.Metrics.Width) < 1e-9, "3,14 sem espaços");

        MathLayout list = _engine.Layout(MathTextParser.Parse("a, b"), 20);
        PlacedGlyph separator = list.Glyphs.Single(g => g.Text == ",");
        PlacedGlyph b = list.Glyphs.Single(g => g.Text == "b");
        Assert.True(b.X - (separator.X + separator.Metrics.Width) >= 0.15 * 20, "a, b com espaço depois da vírgula");

        // Dízima: a vírgula antes do algarismo com barra continua decimal.
        MathLayout repeating = _engine.Layout(MathTextParser.Parse(@"0,\overline{3}"), 20);
        PlacedGlyph decimalComma = repeating.Glyphs.Single(g => g.Text == ",");
        Assert.True(repeating.Glyphs.Single(g => g.Text == "3").X - (decimalComma.X + decimalComma.Metrics.Width) < 1e-9);

        MathLayout percent = _engine.Layout(MathTextParser.Parse("25%+30°"), 20);
        PlacedGlyph five = percent.Glyphs.Single(g => g.Text == "5");
        PlacedGlyph sign = percent.Glyphs.Single(g => g.Text == "%");
        Assert.True(sign.X - (five.X + five.Metrics.Width) < 1e-9, "25% colado");
    }

    [Fact]
    public void BarAndArrowSitAboveTheBase()
    {
        MathLayout mean = _engine.Layout(MathTextParser.Parse(@"\overline{x}"), 20);
        PlacedGlyph x = mean.Glyphs.Single();
        PlacedRule bar = Assert.Single(mean.Rules);
        Assert.True(bar.Y + bar.Thickness < x.BaselineY - (0.46 * 20), "a barra fica acima da altura do x");
        Assert.True(bar.X < x.X + x.Metrics.Width && bar.X + bar.Width > x.X, "a barra fica sobre a letra");

        MathLayout vector = _engine.Layout(MathTextParser.Parse(@"\vec{AB}"), 20);
        Assert.Equal(2, vector.Paths.Length);
        Assert.All(vector.Paths, p => Assert.Equal("→", p.Label));
        PlacedPath shaft = vector.Paths[0], head = vector.Paths[1];
        PlacedGlyph a = vector.Glyphs.Single(g => g.Text == "A"), b = vector.Glyphs.Single(g => g.Text == "B");
        Assert.True(shaft.Bottom < a.Top, "a seta fica acima das maiúsculas");
        Assert.True(shaft.Left <= a.X + (0.3 * a.Metrics.Width) && shaft.Right >= b.X + (0.7 * b.Metrics.Width), "a seta cobre as duas letras");
        Assert.Equal(shaft.Right, head.Points[1].X, 6);

        // Sobre uma base estreita, a seta tem pelo menos a largura de uma letra e nada sai para a esquerda.
        MathLayout narrow = _engine.Layout(MathTextParser.Parse(@"\vec{1}"), 20);
        Assert.True(narrow.Paths[0].Right - narrow.Paths[0].Left >= 0.45 * 20 - 1e-9);
        Assert.True(narrow.Paths[0].Left >= -1e-9);
    }

    [Fact]
    public void ArrowStretchesUnderItsConditionAndIsotopeScriptsSitOnTheLeft()
    {
        MathLayout plain = _engine.Layout(MathTextParser.Parse(@"\xrightarrow{Δ}"), 20);
        MathLayout wide = _engine.Layout(MathTextParser.Parse(@"\xrightarrow[catalisador]{Δ}"), 20);
        static double Shaft(MathLayout layout) => layout.Paths[0].Right - layout.Paths[0].Left;
        Assert.True(Shaft(wide) > Shaft(plain), "a seta estica até cobrir a condição mais larga");
        PlacedGlyph delta = plain.Glyphs.Single(g => g.Text == "Δ");
        Assert.True(delta.Bottom < plain.Paths.Min(p => p.Top), "a condição fica acima da seta");
        Assert.True(wide.Glyphs.Where(g => g.Text != "Δ").All(g => g.Top > wide.Paths.Max(p => p.Bottom)), "o catalisador fica embaixo");

        MathLayout isotope = _engine.Layout(MathTextParser.Parse(@"{}^{14}_{6}C"), 20);
        PlacedGlyph c = isotope.Glyphs.Single(g => g.Text == "C");
        PlacedGlyph six = isotope.Glyphs.Single(g => g.Text == "6");
        PlacedGlyph four = isotope.Glyphs.Single(g => g.Text == "4");
        Assert.True(four.X + four.Metrics.Width <= c.X && six.X + six.Metrics.Width <= c.X, "os índices ficam à esquerda");
        Assert.True(four.BaselineY < c.BaselineY && six.BaselineY > c.BaselineY);
        Assert.Equal(four.X + four.Metrics.Width, six.X + six.Metrics.Width, 6);
    }

    [Fact]
    public void MatrixAlignsColumnsAndStretchesItsDelimiters()
    {
        MathLayout layout = _engine.Layout(MathTextParser.Parse(@"\begin{bmatrix}1&2\\30&4\end{bmatrix}"), 20);

        PlacedPath left = layout.Paths.Single(p => p.Label == "[");
        PlacedPath right = layout.Paths.Single(p => p.Label == "]");
        PlacedGlyph one = layout.Glyphs.Single(g => g.Text == "1"), two = layout.Glyphs.Single(g => g.Text == "2");
        PlacedGlyph four = layout.Glyphs.Single(g => g.Text == "4");
        Assert.True(left.Top < one.Top && left.Bottom > four.Bottom, "o colchete cobre as duas linhas");
        Assert.True(left.Right < one.X && right.Left > four.X + four.Metrics.Width, "o conteúdo fica entre os delimitadores");
        Assert.Equal(two.X + (two.Metrics.Width / 2), four.X + (four.Metrics.Width / 2), 6);
        Assert.True(four.BaselineY > two.BaselineY, "a segunda linha fica embaixo");

        // O bloco fica centrado no eixo (meio do "=" e da barra de fração).
        double middle = (left.Top + left.Bottom) / 2;
        Assert.Equal(-0.27 * 20, middle, 1);
    }

    [Theory]
    [InlineData(@"\int t dx")]
    [InlineData(@"\int_a^b t dx")]
    public void IntegralIsTallWithSideLimitsAndThinSpaceBeforeDifferential(string formula)
    {
        MathLayout layout = _engine.Layout(MathTextParser.Parse(formula), 20);
        PlacedGlyph sign = layout.Glyphs.Single(g => g.Text == "∫");
        PlacedGlyph t = layout.Glyphs.Single(g => g.Text == "t");
        PlacedGlyph d = layout.Glyphs.Single(g => g.Text == "d");
        PlacedGlyph x = layout.Glyphs.Single(g => g.Text == "x");
        Assert.True(sign.FontSize > t.FontSize);
        Assert.InRange(d.X - t.X - t.Metrics.Width, 2, 4);
        Assert.Equal(d.X + d.Metrics.Width, x.X, 6);
        if (formula.Contains('_'))
        {
            PlacedGlyph lower = layout.Glyphs.Single(g => g.Text == "a");
            PlacedGlyph upper = layout.Glyphs.Single(g => g.Text == "b");
            Assert.True(lower.X >= sign.X + sign.Metrics.Width && lower.Top > sign.Top);
            Assert.True(upper.X >= sign.X + sign.Metrics.Width && upper.Bottom < sign.Bottom);
            Assert.True(t.X >= lower.X + lower.Metrics.Width);
        }
    }

    [Fact]
    public void SumLimitsSitAboveAndBelowAndBinomialHasNoBar()
    {
        MathLayout sum = _engine.Layout(MathTextParser.Parse(@"\sum_{i=1}^{n}a_{i}"), 20);
        PlacedGlyph sigma = sum.Glyphs.Single(g => g.Text == "Σ");
        PlacedGlyph n = sum.Glyphs.Single(g => g.Text == "n");
        PlacedGlyph i = sum.Glyphs.First(g => g.Text == "i");
        Assert.True(sigma.FontSize > 20, "o sinal fica maior");
        Assert.True(n.Bottom <= sigma.Top + 1e-6 && i.Top >= sigma.Bottom - 1e-6, "limites em cima e embaixo");
        double center = sigma.X + (sigma.Metrics.Width / 2);
        Assert.Equal(center, n.X + (n.Metrics.Width / 2), 1);

        MathLayout binomial = _engine.Layout(MathTextParser.Parse(@"\binom{n}{p}"), 20);
        Assert.Empty(binomial.Rules);
        Assert.Equal(["(", ")"], binomial.Paths.Select(p => p.Label));
        Assert.True(binomial.Glyphs.Single(g => g.Text == "p").BaselineY > binomial.Glyphs.Single(g => g.Text == "n").BaselineY);
    }

    [Fact]
    public void ArcSitsAboveItsBase()
    {
        MathLayout layout = _engine.Layout(MathTextParser.Parse(@"\overarc{AB}"), 20);
        PlacedPath arc = Assert.Single(layout.Paths);
        Assert.Equal("⌒", arc.Label);
        Assert.True(arc.Bottom < layout.Glyphs.Min(g => g.Top), "o arco fica acima das letras");
        Assert.True(arc.Points[arc.Points.Length / 2].Y < arc.Points[0].Y, "o meio do arco é mais alto que as pontas");
    }

    private sealed class FixedMeasurer : IGlyphMeasurer
    {
        public GlyphExtent Measure(string text, double fontSize, GlyphStyle style) =>
            new(0.55 * fontSize * text.Length, 0.7 * fontSize, 0.2 * fontSize);
    }
}
