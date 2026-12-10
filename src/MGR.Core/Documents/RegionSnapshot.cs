using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Documents;

/// <summary>
/// Fotografia de uma região da lousa tirada antes de uma análise em segundo plano.
/// Guarda os traços de fórmula da área e as correções manuais que os envolvem, mais a revisão
/// do documento no momento da captura. O resultado da análise só pode ser aplicado se
/// <see cref="IsCurrent"/> continuar verdadeiro: qualquer mudança posterior que toque a área
/// (traço que entra, sai ou muda, conversão, correção de agrupamento) invalida a fotografia,
/// mesmo que tenha sido desfeita ou refeita em seguida.
/// </summary>
public sealed class RegionSnapshot
{
    private RegionSnapshot(Bounds area, long revision, ImmutableArray<Stroke> strokes, ImmutableArray<SymbolDecision> decisions, ImmutableArray<Segment> barriers)
    {
        Area = area;
        Revision = revision;
        Strokes = strokes;
        Decisions = decisions;
        Barriers = barriers;
    }

    /// <summary>Linhas que separam expressões (as das tabelas): escrita dos dois lados não vira uma expressão só.</summary>
    public ImmutableArray<Segment> Barriers { get; }

    public Bounds Area { get; }

    /// <summary>Revisão do documento na captura.</summary>
    public long Revision { get; }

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

        ImmutableArray<Segment> barriers = [.. document.ItemsIntersecting(area).OfType<Items.TableItem>().SelectMany(t => t.Lines)];
        return new RegionSnapshot(area, document.Revision, strokes, decisions, barriers);
    }

    /// <summary>Verdadeiro se nada mudou na área do documento desde a captura.</summary>
    public bool IsCurrent(BoardDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return !document.HasChangedSince(Revision, Area);
    }
}
