using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Recognition;

/// <summary>
/// Decide a área a analisar a partir do que mudou. Cresce a área até estabilizar: inclui traços
/// de fórmula vizinhos (para completar um "=" depois de uma pausa), expressões já convertidas
/// que ela toca e todos os traços de cada correção manual alcançada, para que um grupo corrigido
/// nunca seja analisado pela metade.
/// </summary>
public static class RegionExpansion
{
    private const int MaxRounds = 32;

    /// <param name="document">Documento atual.</param>
    /// <param name="seed">Área que mudou.</param>
    /// <param name="gapFactor">
    /// Distância máxima até um vizinho, como fração do tamanho típico dos traços envolvidos
    /// (a mesma ideia de <see cref="Layout.RecognitionOptions.ExpressionGap"/>).
    /// </param>
    public static Bounds Expand(BoardDocument document, Bounds seed, double gapFactor = 1.2)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (seed.IsEmpty)
        {
            return seed;
        }

        Bounds area = seed;
        for (int round = 0; round < MaxRounds; round++)
        {
            Bounds before = area;
            double typical = TypicalSize(document, area);
            Bounds reach = area.Inflate(gapFactor * typical);

            foreach (Stroke stroke in document.StrokesIntersecting(reach, StrokeKind.Formula))
            {
                area = area.Union(stroke.Bounds);
            }

            foreach (ConvertedExpression expression in document.Expressions)
            {
                if (expression.InkBounds.Intersects(area))
                {
                    area = area.Union(expression.InkBounds);
                }
            }

            foreach (Stroke stroke in document.StrokesIntersecting(area, StrokeKind.Formula).ToList())
            {
                if (document.DecisionFor(stroke.Id) is { } decision)
                {
                    area = area.Union(document.BoundsOf(decision.StrokeIds));
                }
            }

            if (area == before)
            {
                break;
            }
        }

        return area;
    }

    /// <summary>Tamanho mediano (maior lado) dos traços de fórmula da área; 24 se não houver nenhum.</summary>
    private static double TypicalSize(BoardDocument document, Bounds area)
    {
        double[] sizes = [.. document.StrokesIntersecting(area, StrokeKind.Formula)
            .Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height))
            .Order()];
        return sizes.Length == 0 ? 24 : Math.Max(8, sizes[sizes.Length / 2]);
    }
}
