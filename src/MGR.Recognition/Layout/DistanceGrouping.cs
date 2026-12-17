using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Recognition.Layout;

/// <summary>
/// Agrupamento só pela distância entre os traços (experimento, desligado por padrão em
/// <see cref="RecognitionOptions.DistanceGrouping"/>). A unidade de medida é o tamanho do traço típico da região, então
/// o resultado não muda com o zoom nem com o tamanho da letra. Dois traços a menos que o limite são do mesmo símbolo, e
/// a ligação passa adiante: se A liga com B e B com C, os três são um símbolo.
/// </summary>
public static class DistanceGrouping
{
    /// <summary>Limite único da versão simples, em unidades.</summary>
    internal const double SimpleLimit = 0.02;

    private const double Never = -1;

    /// <summary>
    /// Limites da versão por posição: (traços seguidos no tempo, não seguidos). Calibrados em fórmulas montadas
    /// (dev, pessoas e espacado), sem olhar as gravações de teste.
    /// </summary>
    private static readonly (double Next, double Later)[] Limits =
    [
        (0.4, 0.06),    // barra na altura do outro traço e sobre ele (H, F, t)
        (0, Never),     // barra na altura do outro traço, ao lado dele
        (0.02, Never),  // barra acima ou abaixo (T, 5; a fração fica de fora)
        (0.04, 0.02),   // barra longe, fora da altura e ao lado
        (0.2, Never),   // duas barras
        (0.13, Never),  // um em cima do outro ou dentro (K, R, 4)
        (Never, Never), // lado a lado: símbolos vizinhos, mesmo encostados
    ];

    /// <summary>Os dois traços são do mesmo símbolo pela distância? <paramref name="unit"/> é o tamanho do traço típico.</summary>
    public static bool SameSymbol(Stroke a, Stroke b, int orderGap, double unit, bool byPosition)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        double limit = SimpleLimit;
        if (byPosition)
        {
            (double next, double later) = Limits[Position(a.Bounds, b.Bounds, unit)];
            limit = Math.Abs(orderGap) == 1 ? next : later;
        }

        return limit >= 0 && a.Bounds.DistanceTo(b.Bounds) <= limit * unit
            && StrokeGrouper.PolylineDistance(a, b, 0) <= limit * unit;
    }

    private static int Position(Bounds a, Bounds b, double unit)
    {
        double overlap = (Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)) / Math.Max(Math.Min(a.Width, b.Width), 0.05 * unit);
        bool over = overlap > 0.3, flatA = IsFlat(a), flatB = IsFlat(b);
        if (flatA && flatB)
        {
            return 4;
        }

        if (!flatA && !flatB)
        {
            return over ? 5 : 6;
        }

        (Bounds flat, Bounds other) = flatA ? (a, b) : (b, a);
        bool inside = other.Top <= flat.CenterY && flat.CenterY <= other.Bottom;
        return (inside ? 0 : 2) + (over ? 0 : 1);
    }

    private static bool IsFlat(Bounds b) => b.Width >= 3 * Math.Max(b.Height, 1e-6);
}
