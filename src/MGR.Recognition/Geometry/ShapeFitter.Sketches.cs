namespace MGR.Recognition.Geometry;

public static partial class ShapeFitter
{
    // Medimos o desvio da reta média antes de encaixá-la nos eixos. Uma única oscilação da mão
    // não deve repartir um traço quase reto em várias retas nem prejudicar uma seta inteira.
    private static Candidate? FitShaft(Point[] path)
    {
        Point delta = path[^1] - path[0];
        if (delta.Length < 0.65 || PathLength(path, 0.045) > delta.Length * 1.16)
        {
            return null;
        }

        Point[] samples = ResampleOpen(path, 40);
        var (origin, axis) = FitLine([.. samples]);
        axis = Toward(axis, delta);
        double residual = 0;
        foreach (Point p in samples)
        {
            double distance = (p - origin).Cross(axis);
            if (Math.Abs(distance) > 0.065 * delta.Length)
            {
                return null;
            }

            residual += distance * distance;
        }

        double rms = Math.Sqrt(residual / samples.Length);
        if (rms > 0.028 * delta.Length)
        {
            return null;
        }

        Point start = origin + (axis * (path[0] - origin).Dot(axis));
        Point end = origin + (axis * (path[^1] - origin).Dot(axis));
        // Em dois pontos não existe ruído para filtrar, e o limite angular deve ser exato.
        (start, end) = path.Length == 2 ? SnapLine(path[0], path[1]) : SnapLine(start, end);
        return new Candidate(GeometricShapeKind.Line, [start, end], rms * 0.78);
    }

    // Seta em um gesto contínuo: a primeira asa é percorrida na ida e na volta.
    // Exigimos que a volta chegue à ponta e refaça a asa antes de separar a cabeça da haste.
    private static Candidate? FitContinuousArrow(Point[] path)
    {
        if (path.Length < 5)
        {
            return null;
        }

        // A mão muitas vezes passa um pouco da quina anterior ao voltar. Procuramos a primeira
        // chegada perto da ponta mais distante, não necessariamente o ponto mais distante.
        Point tip = path[FarthestIndex(path, path[0])];
        int arrival = Array.FindIndex(path, p => (p - tip).Length < 0.075);
        int retreat = Array.FindIndex(path, arrival, p => (p - tip).Length > 0.115);
        if (arrival <= 0 || retreat < 0)
        {
            return null;
        }

        int back = Array.FindIndex(path, retreat, p => (p - tip).Length < 0.095);
        if (back < 0 || back == path.Length - 1)
        {
            return null;
        }

        int wing = arrival + FarthestIndex(path[arrival..back], tip);
        if (wing <= arrival)
        {
            return null;
        }

        int joint = arrival;
        for (int i = arrival + 1; i < wing; i++)
        {
            if ((path[i] - tip).Length < (path[joint] - tip).Length)
            {
                joint = i;
            }
        }

        return SegmentError(path[joint..(wing + 1)], path[joint], path[wing]) <= 0.035
            ? FitLooseArrow([path[..(joint + 1)], path[wing..]])
            : null;
    }

    /// <summary>A haste pode ter sido feita antes ou depois das asas, e em qualquer direção.</summary>
    private static Candidate? FitLooseArrow(Point[][] paths)
    {
        if (paths.Length is not (2 or 3))
        {
            return null;
        }

        Point[] shaft = paths.MaxBy(p => (p[^1] - p[0]).Length)!;
        if (FitShaft(shaft) is not { } line)
        {
            return null;
        }

        Point[][] wings = [.. paths.Where(p => p != shaft)];
        for (int side = 0; side < 2; side++)
        {
            Point tip = side == 0 ? shaft[0] : shaft[^1];
            Point start = side == 0 ? shaft[^1] : shaft[0];
            Point axis = Unit(tip - start);
            double length = (tip - start).Length;
            Point[] left, right;
            if (wings.Length == 1)
            {
                Point[] head = wings[0];
                // A quina pode ser arredondada e não tocar a extremidade da haste.
                int index = FarthestIndexFromChord(head);
                if (index <= 0 || index == head.Length - 1)
                {
                    continue;
                }

                left = head[..(index + 1)];
                right = head[index..];
            }
            else
            {
                left = wings[0];
                right = wings[1];
            }

            bool Wing(Point[] wing, out double offset, out double error)
            {
                Point a = wing[0], b = wing[^1];
                if ((a - tip).Length > (b - tip).Length)
                {
                    (a, b) = (b, a);
                }

                Point arm = b - a;
                double gap = (a - tip).Length;
                double bend = SegmentError(wing, a, b);
                offset = axis.Cross(arm);
                error = bend + (gap * 0.25);
                return arm.Length >= length * 0.065 && arm.Length <= length * 0.56
                    && gap <= Math.Min(length * 0.11, arm.Length * 0.55)
                    && -axis.Dot(arm) > arm.Length * 0.27 && Math.Abs(offset) > arm.Length * 0.23
                    && bend < Math.Min(0.035, arm.Length * 0.14)
                    && PathLength(wing, 0.03) < arm.Length * 1.36;
            }

            if (Wing(left, out double u, out double aError) && Wing(right, out double v, out double bError)
                && u * v < 0 && Math.Abs(u / v) is > 0.27 and < 3.7)
            {
                double error = (line.Error + ((aError + bError) * 0.52)) / 3;
                return new Candidate(GeometricShapeKind.Arrow, [line.Points[1 - side], line.Points[side]], error);
            }
        }

        return null;
    }

    private static int FarthestIndexFromChord(Point[] path)
    {
        double best = 0;
        int index = 0;
        for (int i = 1; i < path.Length - 1; i++)
        {
            double distance = DistanceToSegmentSquared(path[i], path[0], path[^1]);
            if (distance > best)
            {
                index = i;
                best = distance;
            }
        }

        return index;
    }

    // Filtragem por distância percorrida. O mouse envia muito mais pontos quando a mão
    // desacelera nos cantos. As amostras equidistantes dão o mesmo peso a cada parte.
    private static Point[] SmoothContour(Point[] samples, bool closed)
    {
        int n = samples.Length;
        var result = new Point[n];
        for (int i = 0; i < n; i++)
        {
            int radius = closed ? 3 : Math.Min(3, Math.Min(i, n - 1 - i));
            Point sum = default;
            for (int j = -radius; j <= radius; j++)
            {
                sum += samples[(i + j + n) % n] * (radius + 1 - Math.Abs(j));
            }

            result[i] = sum / ((radius + 1) * (radius + 1));
        }

        return result;
    }
}
