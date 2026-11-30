namespace MGR.Recognition.Shapes;

/// <summary>
/// Casamento entre duas nuvens normalizadas, conforme o pseudocódigo do $Q:
/// casamento guloso a partir de vários pontos iniciais, nas duas direções, com abandono
/// antecipado e limites inferiores calculados pela tabela de vizinhos.
/// </summary>
internal static class CloudMatcher
{
    /// <summary>Expoente do passo entre pontos iniciais (ε = 0,5 no artigo).</summary>
    private const double Epsilon = 0.5;

    /// <summary>
    /// Distância normalizada entre as nuvens (média ponderada do quadrado da distância
    /// entre pontos casados). Retorna um valor maior ou igual a <paramref name="limit"/>
    /// quando a nuvem não pode ficar abaixo dele.
    /// </summary>
    public static double Distance(PointCloud candidate, PointCloud template, double limit = double.PositiveInfinity)
    {
        int n = candidate.Points.Length;
        double totalWeight = n * (n + 1) / 2.0;
        double minSoFar = limit * totalWeight;
        int step = Math.Max(1, (int)Math.Floor(Math.Pow(n, 1 - Epsilon)));

        double[] lowerBound1 = LowerBounds(candidate, template, step);
        double[] lowerBound2 = LowerBounds(template, candidate, step);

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

        return minSoFar / totalWeight;
    }

    private static double CloudDistance(PointCloud from, PointCloud to, int start, double minSoFar)
    {
        int n = from.Points.Length;
        Span<bool> matched = stackalloc bool[n];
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
            i = (i + 1) % n;
        }
        while (i != start);

        return sum;
    }

    private static double[] LowerBounds(PointCloud from, PointCloud to, int step)
    {
        int n = from.Points.Length;
        double[] bounds = new double[(n / step) + 1];
        double[] summed = new double[n];

        for (int i = 0; i < n; i++)
        {
            CloudPoint p = from.Points[i];
            double d = PointCloud.SquaredDistance(p, to.Points[to.NearestIndex(p)]);
            summed[i] = i == 0 ? d : summed[i - 1] + d;
            bounds[0] += (n - i) * d;
        }

        for (int i = step, j = 1; i < n; i += step, j++)
        {
            bounds[j] = bounds[0] + (i * summed[n - 1]) - (n * summed[i - 1]);
        }

        return bounds;
    }
}
