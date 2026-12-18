using MGR.Core.Expressions;

namespace MGR.Core.Tests;

public sealed class MathTextParserTests
{
    [Fact]
    public void VeryLongFormulaIsRejectedInsteadOfNestingWithoutLimit()
    {
        string chain = string.Join("/", Enumerable.Repeat("1", 5000));

        Assert.False(MathTextParser.TryParse(chain, out MathNode? node, out int position));
        Assert.Null(node);
        Assert.Equal(MathTextParser.MaxLength + 1, position);
    }

    [Fact]
    public void ErrorPositionIsReportedForTheInterface()
    {
        Assert.False(MathTextParser.TryParse("x^", out _, out int position));
        Assert.Equal(3, position);
    }

    [Fact]
    public void StyledMathLettersAreStoredAsPlainLetters() =>
        Assert.Equal("x^2 + y", MathTextParser.NormalizeSource("𝑥^2 + 𝓎"));

    [Theory]
    [InlineData("x^2 + 2x = 3", "x^{2}+2x=3")]
    [InlineData("N_2 + 3H_2 <=> 2NH_3", "N_{2}+3H_{2}⇌2NH_{3}")]
    [InlineData("v = Δs/Δt", @"v=\frac{Δs}{Δt}")]
    [InlineData(@"\frac{1}{2}", @"\frac{1}{2}")]
    [InlineData("1/2", @"\frac{1}{2}")]
    [InlineData("x^{-2}", "x^{−2}")]
    [InlineData("V_0 = 3*t", "V_{0}=3·t")]
    [InlineData("a <= b", "a≤b")]
    [InlineData("x^2y", "x^{2}y")]
    [InlineData("x^{10}", "x^{10}")]
    [InlineData("V_m", "V_{m}")]
    [InlineData("x_1^2", "x_{1}^{2}")]
    [InlineData("x^2_1", "x_{1}^{2}")]
    [InlineData("{x^2}_1", "x_{1}^{2}")]
    [InlineData("{a+b}_1", "{a+b}_{1}")]
    [InlineData(@"\frac{a}{b}^2", @"{\frac{a}{b}}^{2}")]
    [InlineData("(a+b)/2", @"\frac{a+b}{2}")]
    [InlineData("a/[b+c]", @"\frac{a}{b+c}")]
    [InlineData("{x+1}/{x-1}", @"\frac{x+1}{x−1}")]
    [InlineData("(a/b)+[c]", @"(\frac{a}{b})+[c]")]
    [InlineData("a·bc/de≥f/g⇌h/j", @"a·\frac{bc}{de}≥\frac{f}{g}⇌\frac{h}{j}")]
    [InlineData("2(a+b)/[c+d]3", @"2\frac{a+b}{c+d}3")]
    [InlineData("a/b/c", @"\frac{\frac{a}{b}}{c}")]
    [InlineData("a +- b >= c != d -> e <- f => g", "a±b≥c≠d→e←f⇒g")]
    [InlineData("a{<}{=}{>}b", "a⇌b")]
    [InlineData("a < {=}^2", "a{≤}^{2}")]
    [InlineData("\tx \r\n + \u00A0 y", "x+y")]
    [InlineData("𝑥 + 𝓍 + 𝟚 + ℝ", @"x+x+2+\mathbb{R}")]
    [InlineData("ℼ + ⅈ + \U0001EE00", "π+i+ا")]
    [InlineData("Δ ⇌ · − ≤", "Δ⇌·−≤")]
    [InlineData(@"\alpha \beta \delta \Delta \theta \lambda \mu \pi \rho \sigma \Sigma \omega", "αβδΔθλμπρσΣω")]
    [InlineData(@"\gamma \epsilon \varepsilon \zeta \eta \iota \kappa \nu \xi \tau \phi \varphi \chi \psi", "γεεζηικνξτφφχψ")]
    [InlineData(@"\Gamma \Theta \Lambda \Xi \Pi \Phi \Psi \Omega", "ΓΘΛΞΠΦΨΩ")]
    [InlineData(@"\infty \cdot \times \pm \leq \geq \neq", "∞·×±≤≥≠")]
    [InlineData(@"\sqrt{x}", @"\sqrt{x}")]
    [InlineData(@"\sqrt[3]{27}", @"\sqrt[3]{27}")]
    [InlineData("√25+√(x+1)", @"\sqrt{25}+\sqrt{x+1}")]
    [InlineData("∛8·∜16", @"\sqrt[3]{8}·\sqrt[4]{16}")]
    [InlineData(@"\sqrt{x}^2", @"{\sqrt{x}}^{2}")]
    [InlineData(@"\sqrt{2}/2", @"\frac{\sqrt{2}}{2}")]
    [InlineData("x=(-b+-√Δ)/(2a)", @"x=\frac{−b±\sqrt{Δ}}{2a}")]
    [InlineData(@"\sqrt{\frac{a}{b}}", @"\sqrt{\frac{a}{b}}")]
    [InlineData("d = sqrt(x^2 + y^2)", @"d=\sqrt{x^{2}+y^{2}}")]
    [InlineData(@"\sin x + \cos x", @"\sin x+\cos x")]
    [InlineData("3,14 + 25% + 30° + 45º + |x - 2| + P(2, 3)", "3,14+25%+30°+45°+|x−2|+P(2,3)")]
    [InlineData(@"\degree C", "°C")]
    [InlineData(@"\vec{F}", @"\vec{F}")]
    [InlineData(@"\angle ABC \cong \angle DEF", "∠ABC≅∠DEF")]
    [InlineData(@"r \parallel s, t \perp r", "r∥s,t⊥r")]
    [InlineData("π ≈ 3,14 ~ x", "π≈3,14∼x")]
    [InlineData(@"F \propto a \iff x \equiv y", "F∝a⇔x≡y")]
    [InlineData(@"\overarc{AB} + \wideparen{CD}", @"\overarc{AB}+\overarc{CD}")]
    [InlineData("n! = n·(n-1)!", "n! =n·(n−1)!")]
    [InlineData(@"\binom{n}{p} = \frac{n!}{p!(n-p)!}", @"\binom{n}{p}=\frac{n!}{p!(n−p)!}")]
    [InlineData(@"\sum_{i=1}^{n} a_i", "Σ_{i=1}^{n}a_{i}")]
    [InlineData(@"\int", @"\int")]
    [InlineData("∫ x dx", @"\int xdx")]
    [InlineData(@"\int_a^b x^2 dx", @"\int_{a}^{b}x^{2}dx")]
    [InlineData("a_1, a_2, ..., a_n", "a_{1},a_{2},…,a_{n}")]
    [InlineData(@"1 + 2 + \cdots + n", "1+2+…+n")]
    [InlineData("C_{n,p} = A_{n,p}/P_p", @"C_{n,p}=\frac{A_{n,p}}{P_{p}}")]
    [InlineData(@"\{x \in \mathbb{R} | x > 2\}", @"\{x∈\mathbb{R}|x>2\}")]
    [InlineData("A ∪ B ⊂ ℕ, ∅ ∉ ℤ, ℚ ⊆ ℂ", @"A∪B⊂\mathbb{N},∅∉\mathbb{Z},\mathbb{Q}⊆\mathbb{C}")]
    [InlineData(@"\forall x \in A \cap B \exists y \notin \emptyset", "∀x∈A∩B∃y∉∅")]
    [InlineData("x ∈ [2, 5[", "x∈[2,5[")]
    [InlineData("x ∈ ]-∞, 3]", "x∈]−∞,3]")]
    [InlineData(@"A = \begin{bmatrix} 1 & 2 \\ 3 & 4 \end{bmatrix}", @"A=\begin{bmatrix}1&2\\3&4\end{bmatrix}")]
    [InlineData(@"\det \begin{vmatrix}a&b\\c&d\end{vmatrix} = ad - bc", @"\det\begin{vmatrix}a&b\\c&d\end{vmatrix}=ad−bc")]
    [InlineData(@"\begin{pmatrix}x\\y\\\end{pmatrix}", @"\begin{pmatrix}x\\y\end{pmatrix}")]
    [InlineData(@"\begin{matrix}\frac{1}{2}&\sqrt{2}\end{matrix}", @"\begin{matrix}\frac{1}{2}&\sqrt{2}\end{matrix}")]
    [InlineData(@"x + \begin{cases}a = 1\\b = 2\end{cases}", @"x+\begin{cases}a=1\\b=2\end{cases}")]
    [InlineData("SO_4^{2-} + CO_2 \\uparrow + Ag^+", @"SO_{4}^{2−}+CO_{2}↑+Ag^{+}")]
    [InlineData(@"{}^{14}_{6}C + ^{235}_{92}U", @"{}^{14}_{6}C+{}^{235}_{92}U")]
    [InlineData(@"CaCO_3 \xrightarrow{Δ} CaO", @"CaCO_{3}\xrightarrow{Δ}CaO")]
    [InlineData(@"N_2 + 3H_2 \xrightleftharpoons[Fe]{} 2NH_3", @"N_{2}+3H_{2}\xrightleftharpoons[Fe]{}2NH_{3}")]
    [InlineData(@"A \xleftarrow[b]{a} B", @"A\xleftarrow[b]{a}B")]
    [InlineData(@"\xrightarrow{}", "→")]
    [InlineData(@"\underset{n}{\overset{a}{b}}", @"\underset{n}{\overset{a}{b}}")]
    [InlineData(@"\vec F_1 + \bar x", @"\vec{F}_{1}+\overline{x}")]
    [InlineData(@"\overline{AB} + \overrightarrow{AB}", @"\overline{AB}+\vec{AB}")]
    [InlineData("F\u20D7 + x\u0304 + 0,3\u0305", @"\vec{F}+\overline{x}+0,\overline{3}")]
    [InlineData("sen x + cos(x)", @"\sin x+\cos(x)")]
    [InlineData("tg^2 x", @"\tan^{2}x")]
    [InlineData("log_2 8 = 3", @"\log_{2}8=3")]
    [InlineData("ln x", @"\ln x")]
    [InlineData("cossec x + cosec y", @"\csc x+\csc y")]
    [InlineData(@"\sen \tg \cotg \cossec", @"\sin\tan\cot\csc")]
    [InlineData("F = mgcosθ", @"F=mg\cosθ")]
    [InlineData("NaCl + Co", "NaCl+Co")]
    [InlineData("sqrt[3](8) + sqrt{2}", @"\sqrt[3]{8}+\sqrt{2}")]
    [InlineData(@"\to \rightarrow \leftarrow \Rightarrow \rightleftharpoons", "→→←⇒⇌")]
    public void FormatsToStableCanonicalText(string input, string expected)
    {
        MathNode node = MathTextParser.Parse(input);
        string canonical = MathText.Format(node);

        Assert.Equal(expected, canonical);
        Assert.Equal(canonical, MathText.Format(MathTextParser.Parse(canonical)));
        Assert.Empty(node.SourceStrokes());
    }

    [Fact]
    public void NumberSetsAreTheLetterWithTheSetRole()
    {
        var row = Assert.IsType<RowNode>(MathTextParser.Parse(@"ℝ+\mathbb{N}+R"));
        Assert.Equal(
            [("R", SymbolRole.NumberSet), ("+", SymbolRole.Operator), ("N", SymbolRole.NumberSet), ("+", SymbolRole.Operator), ("R", SymbolRole.Identifier)],
            row.Children.Select(c => (((SymbolNode)c).Value, ((SymbolNode)c).Role)));
        Assert.False(MathTextParser.TryParse(@"\mathbb{X}", out _, out string? _));
        Assert.Equal("ℝ", MathTextParser.NormalizeSource("ℝ"));
    }

    [Fact]
    public void KeepsEachDigitAndLetterAsASeparateSymbolWithItsRole()
    {
        var row = Assert.IsType<RowNode>(MathTextParser.Parse("15Δs=V<=>[Σ∞]"));
        (string Value, SymbolRole Role)[] expected =
        [
            ("1", SymbolRole.Digit),
            ("5", SymbolRole.Digit),
            ("Δ", SymbolRole.Identifier),
            ("s", SymbolRole.Identifier),
            ("=", SymbolRole.Relation),
            ("V", SymbolRole.Identifier),
            ("⇌", SymbolRole.Arrow),
            ("[", SymbolRole.Other),
            ("Σ", SymbolRole.Other),
            ("∞", SymbolRole.Other),
            ("]", SymbolRole.Other),
        ];
        Assert.Equal(expected, row.Children.Select(child =>
        {
            var symbol = Assert.IsType<SymbolNode>(child);
            Assert.True(symbol.Strokes.IsEmpty);
            return (symbol.Value, symbol.Role);
        }));
    }

    [Theory]
    [InlineData("15", SymbolRole.Digit)]
    [InlineData("Δs", SymbolRole.Identifier)]
    [InlineData("Σ", SymbolRole.Other)]
    [InlineData("∫", SymbolRole.Other)]
    [InlineData("⇀", SymbolRole.Arrow)]
    [InlineData("↽", SymbolRole.Arrow)]
    [InlineData("≤", SymbolRole.Relation)]
    [InlineData("−", SymbolRole.Operator)]
    [InlineData("١", SymbolRole.Operator)]
    [InlineData("", SymbolRole.Operator)]
    public void ClassifiesSymbolValues(string value, SymbolRole expected)
    {
        Assert.Equal(expected, SymbolRoles.Of(value));
    }

    [Theory]
    [InlineData("x^2_1")]
    [InlineData("x_1^2")]
    public void AttachesBothScriptsToOneBase(string input)
    {
        var script = Assert.IsType<ScriptNode>(MathTextParser.Parse(input));

        Assert.Equal("x", Assert.IsType<SymbolNode>(script.Base).Value);
        Assert.Equal("2", Assert.IsType<SymbolNode>(script.Superscript).Value);
        Assert.Equal("1", Assert.IsType<SymbolNode>(script.Subscript).Value);
    }

    [Fact]
    public void DelimitersOutsideFractionOperandsAreOrdinarySymbols()
    {
        var row = Assert.IsType<RowNode>(MathTextParser.Parse("(a)^2"));

        Assert.Equal("(", Assert.IsType<SymbolNode>(row.Children[0]).Value);
        Assert.Equal("a", Assert.IsType<SymbolNode>(row.Children[1]).Value);
        var script = Assert.IsType<ScriptNode>(row.Children[2]);
        Assert.Equal(")", Assert.IsType<SymbolNode>(script.Base).Value);
    }

    [Fact]
    public void FractionKeepsTheContiguousOperandsAndHasNoBarStrokes()
    {
        var fraction = Assert.IsType<FractionNode>(MathTextParser.Parse("Δs/Δt"));

        Assert.Equal("Δs", MathText.Format(Assert.IsType<RowNode>(fraction.Numerator)));
        Assert.Equal("Δt", MathText.Format(Assert.IsType<RowNode>(fraction.Denominator)));
        Assert.True(fraction.BarStrokes.IsEmpty);
    }

    [Theory]
    [InlineData("x^", 3)]
    [InlineData(@"\frac{1}", 9)]
    [InlineData("{x", 3)]
    [InlineData(@"\foo", 1)]
    [InlineData("  x^ ", 6)]
    [InlineData("", 1)]
    [InlineData("{}", 2)]
    [InlineData("a/", 3)]
    [InlineData("/a", 1)]
    [InlineData("(x^)", 4)]
    [InlineData("x^2^3", 4)]
    [InlineData("x}", 2)]
    public void ReportsTheErrorPositionWithBothEntryPoints(string input, int position)
    {
        FormatException exception = Assert.Throws<MathTextFormatException>(() => MathTextParser.Parse(input));
        Assert.Contains($"posição {position})", exception.Message, StringComparison.Ordinal);

        Assert.False(MathTextParser.TryParse(input, out MathNode? node, out string? error));
        Assert.Null(node);
        Assert.Equal(exception.Message, error);
    }

    [Fact]
    public void TryParseReturnsTheNodeWithoutAnError()
    {
        Assert.True(MathTextParser.TryParse(" x ", out MathNode? node, out string? error));

        Assert.Equal("x", Assert.IsType<SymbolNode>(node).Value);
        Assert.Null(error);
    }
}