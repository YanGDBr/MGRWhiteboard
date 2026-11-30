using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Documents;

/// <summary>
/// Fotografia de uma região da lousa tirada antes de uma análise em segundo plano.
/// Registra os traços de fórmula da área (com versão), as decisões manuais e as expressões
/// que os envolvem. O resultado da análise só pode ser aplicado se <see cref="IsCurrent"/>
/// continuar verdadeiro: um traço que entrou, saiu ou mudou, ou uma correção de agrupamento
/// (inclusive desfeita ou refeita), invalida a fotografia.
/// </summary>
public sealed class RegionSnapshot
{
    private readonly ImmutableArray<(StrokeId Id, int Version)> _strokeVersions;
    private readonly ImmutableArray<Guid> _decisionIds;
    private readonly ImmutableArray<Guid> _expressionIds;

    private RegionSnapshot(
        Bounds area,
        ImmutableArray<Stroke> strokes,
        ImmutableArray<SymbolDecision> decisions,
        ImmutableArray<Guid> expressionIds)
    {
        Area = area;
        Strokes = strokes;
        Decisions = decisions;
        _strokeVersions = [.. strokes.Select(s => (s.Id, s.Version)).OrderBy(v => v.Id.Value)];
        _decisionIds = [.. decisions.Select(d => d.Id).Order()];
        _expressionIds = [.. expressionIds.Order()];
    }

    public Bounds Area { get; }

    /// <summary>Traços de fórmula da região, na ordem em que foram desenhados. Imutáveis.</summary>
    public ImmutableArray<Stroke> Strokes { get; }

    /// <summary>Correções manuais que envolvem algum traço da região.</summary>
    public ImmutableArray<SymbolDecision> Decisions { get; }

    public static RegionSnapshot Capture(BoardDocument document, Bounds area)
    {
        ArgumentNullException.ThrowIfNull(document);
        ImmutableArray<Stroke> strokes = [.. document.StrokesIntersecting(area, StrokeKind.Formula)];

        ImmutableArray<SymbolDecision> decisions =
        [
            .. strokes
                .Select(s => document.DecisionFor(s.Id))
                .OfType<SymbolDecision>()
                .DistinctBy(d => d.Id),
        ];

        ImmutableArray<Guid> expressionIds =
        [
            .. strokes
                .Select(s => document.ExpressionFor(s.Id)?.Id)
                .OfType<Guid>()
                .Distinct(),
        ];

        return new RegionSnapshot(area, strokes, decisions, expressionIds);
    }

    /// <summary>Verdadeiro se a mesma área do documento ainda está exatamente como na captura.</summary>
    public bool IsCurrent(BoardDocument document)
    {
        RegionSnapshot now = Capture(document, Area);
        return now._strokeVersions.SequenceEqual(_strokeVersions)
            && now._decisionIds.SequenceEqual(_decisionIds)
            && now._expressionIds.SequenceEqual(_expressionIds);
    }
}
