using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Recognition.Layout;

/// <summary>
/// Dois traços vizinhos são do mesmo símbolo? (R10, agrupamento aprendido.) Mede o par — distância, cruzamento,
/// encontro em T, sobreposição, tamanhos, posição e ordem no tempo — e uma rede pequena, treinada com expressões
/// anotadas (<c>training/pair_model.py</c>), dá a chance de serem do mesmo símbolo. O agrupamento usa essa chance
/// junto com a leitura do classificador: separar traços muito ligados custa, juntar traços de símbolos diferentes
/// também.
/// </summary>
public static partial class StrokePairs
{
    /// <summary>Nomes das medidas, na ordem de <see cref="Features"/> (o treino em Python usa os mesmos).</summary>
    public static readonly string[] FeatureNames =
    [
        "distancia_par", "distancia_tipica", "cruza_pelo_meio", "cruza", "encontro_em_t", "pontas_encostadas",
        "sobreposicao_x", "sobreposicao_y", "razao_tamanhos", "menor_tamanho", "maior_tamanho", "dx", "dy",
        "seguidos", "traços_entre", "menor_proporcao", "maior_proporcao", "dois_planos", "plano_sobre_outro",
    ];

    /// <summary>
    /// Medidas do par. <paramref name="orderGap"/> é quantos traços depois do primeiro o segundo foi feito (1 =
    /// logo em seguida); <paramref name="typical"/> é o tamanho típico de traço da região.
    /// </summary>
    public static double[] Features(Stroke a, Stroke b, int orderGap, double typical)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        Bounds ba = a.Bounds, bb = b.Bounds;
        double sizeA = Math.Max(Math.Max(ba.Width, ba.Height), 1e-6), sizeB = Math.Max(Math.Max(bb.Width, bb.Height), 1e-6);
        double pair = Math.Max(sizeA, sizeB);
        typical = Math.Max(typical, 1e-6);
        double distance = StrokeGrouper.PolylineDistance(a, b, 0);
        double minWidth = Math.Max(Math.Min(ba.Width, bb.Width), 0.05 * typical);
        double minHeight = Math.Max(Math.Min(ba.Height, bb.Height), 0.05 * typical);
        double overlapX = (Math.Min(ba.Right, bb.Right) - Math.Max(ba.Left, bb.Left)) / minWidth;
        double overlapY = (Math.Min(ba.Bottom, bb.Bottom) - Math.Max(ba.Top, bb.Top)) / minHeight;
        double aspectA = Math.Min(ba.Width, ba.Height) / sizeA, aspectB = Math.Min(bb.Width, bb.Height) / sizeB;
        bool flatA = ba.Width >= 3 * Math.Max(ba.Height, 1e-6), flatB = bb.Width >= 3 * Math.Max(bb.Height, 1e-6);
        bool flatOver = (flatA && !flatB && Outside(bb, ba) && overlapX > 0.3) || (flatB && !flatA && Outside(ba, bb) && overlapX > 0.3);
        bool endsTouch = EndsTouch(a, b, 0.1 * pair);
        int gap = Math.Max(1, Math.Abs(orderGap));
        return
        [
            Math.Clamp(distance / pair, 0, 2),
            Math.Clamp(distance / typical, 0, 2),
            StrokeGrouper.CrossThroughMiddle(a, b) ? 1 : 0,
            StrokeGrouper.Cross(a, b) ? 1 : 0,
            StrokeGrouper.TJunction(a, b, 0.1 * pair) ? 1 : 0,
            endsTouch ? 1 : 0,
            Math.Clamp(overlapX, -3, 1),
            Math.Clamp(overlapY, -3, 1),
            Math.Clamp(Math.Abs(Math.Log(sizeA / sizeB)), 0, 3),
            Math.Clamp(Math.Log(Math.Min(sizeA, sizeB) / typical), -3, 2),
            Math.Clamp(Math.Log(Math.Max(sizeA, sizeB) / typical), -3, 2),
            Math.Clamp(Math.Abs(ba.CenterX - bb.CenterX) / typical, 0, 3),
            Math.Clamp(Math.Abs(ba.CenterY - bb.CenterY) / typical, 0, 3),
            gap == 1 ? 1 : 0,
            (Math.Min(gap, 4) - 1) / 3.0,
            Math.Min(aspectA, aspectB),
            Math.Max(aspectA, aspectB),
            flatA && flatB ? 1 : 0,
            flatOver ? 1 : 0,
        ];

        // O centro do outro traço fica fora da faixa vertical do traço plano (em cima ou embaixo dele).
        static bool Outside(Bounds other, Bounds flat) => other.CenterY < flat.Top || other.CenterY > flat.Bottom;
    }

    /// <summary>Os traços se encostam (a mesma folga do agrupamento).</summary>
    public static bool Touching(double[] features)
    {
        ArgumentNullException.ThrowIfNull(features);
        return features[0] <= RecognitionOptions.Default.GroupingTolerance;
    }

    /// <summary>
    /// Quanto as correções de agrupamento da pessoa pesam neste par (em ln(p/(1 − p))): soma dos exemplos parecidos,
    /// positiva para "mesmo símbolo". Só pares de medidas quase iguais contam; os outros ficam com o modelo geral.
    /// </summary>
    internal static double PersonalEvidence(double[] features, IReadOnlyList<Profile.PairExample> examples)
    {
        double evidence = 0;
        foreach (Profile.PairExample example in examples.Where(e => e.Features.Length == features.Length))
        {
            double distance = 0;
            for (int i = 0; i < features.Length; i++)
            {
                double d = (features[i] - example.Features[i]) / Scale[i];
                distance += d * d;
            }

            distance /= features.Length;
            evidence += (example.Same ? 1 : -1) * PersonalWeight * Math.Exp(-distance / (2 * PersonalReach * PersonalReach));
        }

        return evidence;
    }

    private const double PersonalWeight = 3;
    private const double PersonalReach = 0.35;

    /// <summary>Chance (0 a 1) de os dois traços serem do mesmo símbolo.</summary>
    public static double SameSymbol(double[] features)
    {
        ArgumentNullException.ThrowIfNull(features);
        int inputs = FeatureNames.Length;
        Span<double> hidden = stackalloc double[Hidden];
        for (int h = 0; h < Hidden; h++)
        {
            double sum = HiddenBias[h];
            for (int i = 0; i < inputs; i++)
            {
                sum += HiddenWeights[(h * inputs) + i] * ((features[i] - Mean[i]) / Scale[i]);
            }

            hidden[h] = Math.Tanh(sum);
        }

        double logit = OutputBias;
        for (int h = 0; h < Hidden; h++)
        {
            logit += OutputWeights[h] * hidden[h];
        }

        return 1 / (1 + Math.Exp(-logit));
    }

    /// <summary>Alguma ponta de um traço encosta numa ponta do outro (cantos do Δ, do 7 e do L feitos em dois traços).</summary>
    private static bool EndsTouch(Stroke a, Stroke b, double tolerance)
    {
        foreach (InkPoint p in new[] { a.Points[0], a.Points[^1] })
        {
            foreach (InkPoint q in new[] { b.Points[0], b.Points[^1] })
            {
                if (Math.Sqrt(((p.X - q.X) * (p.X - q.X)) + ((p.Y - q.Y) * (p.Y - q.Y))) <= tolerance)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
