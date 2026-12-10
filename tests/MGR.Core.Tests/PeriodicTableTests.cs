using MGR.Core.Chemistry;

namespace MGR.Core.Tests;

/// <summary>Tabela periódica: 118 elementos, cada um na sua casa, com as famílias certas.</summary>
public sealed class PeriodicTableTests
{
    [Fact]
    public void EveryElementHasItsOwnPlace()
    {
        Assert.Equal(118, PeriodicTable.Elements.Length);
        Assert.Equal(Enumerable.Range(1, 118), PeriodicTable.Elements.Select(e => e.Number));
        Assert.Equal(118, PeriodicTable.Elements.Select(e => (e.Row, e.Column)).Distinct().Count());
        Assert.Equal(118, PeriodicTable.Elements.Select(e => e.Symbol).Distinct().Count());
        Assert.All(PeriodicTable.Elements, e => Assert.InRange(e.Column, 1, 18));
        Assert.DoesNotContain(PeriodicTable.Elements, e => e.Row == 8);
    }

    [Theory]
    [InlineData("H", 1, 1, 1, ElementCategory.Nonmetal)]
    [InlineData("He", 2, 1, 18, ElementCategory.NobleGas)]
    [InlineData("C", 6, 2, 14, ElementCategory.Nonmetal)]
    [InlineData("Fe", 26, 4, 8, ElementCategory.TransitionMetal)]
    [InlineData("I", 53, 5, 17, ElementCategory.Halogen)]
    [InlineData("Hf", 72, 6, 4, ElementCategory.TransitionMetal)]
    [InlineData("La", 57, 9, 3, ElementCategory.Lanthanide)]
    [InlineData("Lu", 71, 9, 17, ElementCategory.Lanthanide)]
    [InlineData("U", 92, 10, 6, ElementCategory.Actinide)]
    [InlineData("Og", 118, 7, 18, ElementCategory.NobleGas)]
    [InlineData("Na", 11, 3, 1, ElementCategory.AlkaliMetal)]
    public void ElementsSitInTheRightPlace(string symbol, int number, int row, int column, ElementCategory category)
    {
        ChemicalElement element = PeriodicTable.Find(symbol)!;
        Assert.Equal((number, row, column, category), (element.Number, element.Row, element.Column, element.Category));
    }

    [Fact]
    public void MassesShowLikeInTheSchoolTable()
    {
        var culture = new System.Globalization.CultureInfo("pt-BR");
        Assert.Equal("55,845", PeriodicTable.Find("Fe")!.MassText(culture));
        Assert.Equal("[98]", PeriodicTable.Find("Tc")!.MassText(culture));
        Assert.Equal(12.011, PeriodicTable.Find("C")!.Mass, 3);
    }
}
