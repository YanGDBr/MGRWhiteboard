namespace MGR.Recognition.Shapes;

/// <summary>
/// Casamento entre duas nuvens normalizadas, conforme o pseudocódigo do $Q:
/// casamento guloso a partir de vários pontos iniciais, nas duas direções, com abandono
/// antecipado e limites inferiores calculados pela tabela de distâncias por célula.
/// </summary>
internal static class CloudMatcher
{
    /// <summary>Expoente do passo entre pontos iniciais (ε = 0,5 no artigo).</summary>
    private const double Epsilon = 0.5;

    /// <summary>
    /// Distância normalizada entre as nuvens (média ponderada do quadrado da distância
    /// entre pontos casados), multiplicada por <paramref name="weight"/>. Retorna um valor
    /// maior ou igual a <paramref name="limit"/> quando a nuvem não pode ficar abaixo dele.
    /// </summary>
    public static double Distance(PointCloud candidate, PointCloud template, double limit = double.PositiveInfinity, double weight = 1)
    {
        if (limit <= 0)
        {
            return double.PositiveInfinity;
        }

        int n = candidate.Points.Length;
        double totalWeight = n * (n + 1) / 2.0;
        // Desfaz a ponderação e a normalização arredondando para cima em cada etapa.
        // Assim, o corte na soma bruta nunca exclui uma distância ponderada menor que o limite.
        double cutoff = Math.BitIncrement(Math.BitIncrement(limit / weight) * totalWeight);
        double minSoFar = cutoff;
        int step = Math.Max(1, (int)Math.Floor(Math.Pow(n, 1 - Epsilon)));
        int starts = ((n - 1) / step) + 1;

        Span<double> lowerBound1 = stackalloc double[starts];
        Span<double> lowerBound2 = stackalloc double[starts];
        LowerBounds(candidate, template, step, lowerBound1);
        LowerBounds(template, candidate, step, lowerBound2);

        for (int i = 0, j = 0; i < n; i += step, j++)
        {
            if (lowerBound1[j] < minSoFar)
            {
                minSoFar = Math.Min(minSoFar, CloudDistance(candidate, template, i, minSoFar));
            }

            if (lowerBound2[j] < minSoFar)
            {
                minSoFar = Math.Min(minSoFar, CloudDistance(template, candidate, i, minSoFar));
            }
        }

        return minSoFar == cutoff ? double.PositiveInfinity : minSoFar / totalWeight * weight;
    }

    private static double CloudDistance(PointCloud from, PointCloud to, int start, double minSoFar)
    {
        int n = from.Points.Length;
        Span<bool> matched = stackalloc bool[n];
        matched.Clear();
        CloudPoint[] targets = to.Points;
        int i = start;
        int weight = n;
        double sum = 0;
        do
        {
            int bestIndex = -1;
            double best = double.PositiveInfinity;
            CloudPoint p = from.Points[i];
            for (int k = 0; k < n; k++)
            {
                if (matched[k])
                {
                    continue;
                }

                double dx = p.X - targets[k].X;
                double dy = p.Y - targets[k].Y;
                double d = (dx * dx) + (dy * dy);
                if (d < best)
                {
                    best = d;
                    bestIndex = k;
                }
            }

            matched[bestIndex] = true;
            sum += weight * best;
            if (sum >= minSoFar)
            {
                return sum;
            }

            weight--;
            i = i + 1 == n ? 0 : i + 1;
        }
        while (i != start);

        return sum;
    }

    private static void LowerBounds(PointCloud from, PointCloud to, int step, Span<double> bounds)
    {
        int n = from.Points.Length;
        Span<double> distances = stackalloc double[n];
        for (int i = 0; i < n; i++)
        {
            distances[i] = to.LowerBoundSquared(from.Points[i]);
        }

        // Soma os termos na mesma ordem da comparação, sem subtração de somas parciais.
        for (int start = 0, j = 0; start < n; start += step, j++)
        {
            double sum = 0;
            int weight = n;
            for (int i = start; i < n; i++)
            {
                sum += weight-- * distances[i];
            }

            for (int i = 0; i < start; i++)
            {
                sum += weight-- * distances[i];
            }

            bounds[j] = sum;
        }
    }
}
