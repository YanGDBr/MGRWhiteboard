using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>Modo de contexto: a matéria escolhida inclina a leitura sem proibir nada.</summary>
public sealed class SubjectModeTests
{
    [Fact]
    public void GeneralChangesNothingAndTheOtherSubjectsOnlyLean()
    {
        foreach (string token in new[] { "x", "O", "π", "→", "⇌", "7" })
        {
            Assert.Equal(1, SubjectBias.Factor(Subject.General, token));
            foreach (Subject subject in Enum.GetValues<Subject>())
            {
                Assert.InRange(SubjectBias.Factor(subject, token), 1 / SubjectBias.Push, SubjectBias.Push);
            }
        }

        Assert.True(SubjectBias.Factor(Subject.Chemistry, "⇌") > 1);
        Assert.True(SubjectBias.Factor(Subject.Mathematics, "⇌") < 1);
        Assert.True(SubjectBias.Factor(Subject.Physics, "ρ") > 1);
    }

    [Fact]
    public void TheSubjectDecidesBetweenCloseReadingsOfALoneSymbol()
    {
        Assert.NotNull(FormulaContext.Default);
        List<SymbolHypothesis> symbols = [Read(0, 0, 20, 20, ("π", 0.55), ("n", 0.40))];

        // Em Geral um símbolo sozinho fica com o classificador.
        Assert.Null(FormulaContext.Default.Rerank(LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default));

        IReadOnlyList<SymbolHypothesis>? chemistry = FormulaContext.Default.Rerank(
            LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default with { Subject = Subject.Chemistry });
        Assert.Equal("n", Assert.Single(chemistry!).BestShape);

        IReadOnlyList<SymbolHypothesis>? mathematics = FormulaContext.Default.Rerank(
            LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default with { Subject = Subject.Mathematics });
        Assert.Equal("π", Assert.Single(mathematics ?? symbols).BestShape);
    }

    [Fact]
    public void AClearDrawingWinsOverTheSubject()
    {
        Assert.NotNull(FormulaContext.Default);
        List<SymbolHypothesis> symbols =
        [
            Read(0, 0, 10, 20, ("2", 0.99)),
            Read(14, 0, 34, 20, ("π", 0.97), ("n", 0.02)),
        ];

        IReadOnlyList<SymbolHypothesis> reranked = FormulaContext.Default.Rerank(
            LayoutParser.Parse(symbols), symbols, RecognitionOptions.Default with { Subject = Subject.Chemistry }) ?? symbols;
        Assert.Equal("π", reranked[1].BestShape);
    }

    [Fact]
    public void ChemistryReadsALoneElementWithAnIndexAsChemistry()
    {
        // "O₂" com o índice grande demais para a regra geral: em Química vira fórmula química; em Geral, não.
        List<SymbolHypothesis> symbols =
        [
            Read(0, 0, 20, 20, ("O", 0.9), ("0", 0.1)),
            Read(22, 12, 32, 26, ("2", 0.99)),
        ];

        Assert.Equal("O_{2}", MathText.Format(LayoutParser.Parse(symbols, Subject.Chemistry)));
    }

    private static SymbolHypothesis Read(double left, double top, double right, double bottom, params (string Label, double P)[] readings) =>
        new([Stroke.Create([new InkPoint(left, top, (long)(left * 10)), new InkPoint(right, bottom, (long)(left * 10) + 5)], StrokeKind.Formula)],
            [.. readings.Select(r => new ShapeCandidate(r.Label, -Math.Log(r.P), false, r.P))]);
}
