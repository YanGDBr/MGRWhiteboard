using MGR.Core.Expressions;

namespace MGR.Rendering.Tests;

/// <summary>Texto simples de uma expressão (para copiar e para leitores de tela).</summary>
public sealed class ReadableTextTests
{
    [Theory]
    [InlineData("sen^2 x + cos^2 x = 1", "sen² x + cos² x = 1")]
    [InlineData("log_2 8 = 3", "log₂ 8 = 3")]
    [InlineData(@"\tan x + \csc y", "tg x + cossec y")]
    [InlineData("√2 + ∛8 + sqrt[5](x+1)", "√2 + ∛8 + ⁵√(x + 1)")]
    [InlineData(@"{}^{14}_{6}C + SO_4^{2-}", "¹⁴₆C + SO₄^(2−)")]
    [InlineData(@"\binom{n}{2} + 5!", "C(n, 2) + 5!")]
    public void ReadsLikeHandwrittenNotation(string formula, string expected) =>
        Assert.Equal(expected, ReadableText.Format(MathTextParser.Parse(formula)));
}
