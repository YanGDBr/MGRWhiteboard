// Algoritmo adaptado do perfect-freehand de Steve Ruiz, sob licença MIT.
// https://github.com/steveruizok/perfect-freehand

using MGR.Core.Geometry;

using Point = (double X, double Y);

namespace MGR.Rendering.Ink;

/// <summary>Gera uma trajetória suavizada e o contorno preenchível de um traço.</summary>
public static class StrokeOutline
{
    private const double PressureChangeRate = 0.275;
    private const double EndNoiseThreshold = 3;
    private const double MinimumRadius = 0.01;
    private const double ArcPi = Math.PI + 0.0001;
    private const int StartArcSteps = 13;
    private const int EndArcSteps = 29;

    /// <summary>Calcula a trajetória suavizada, a pressão e as distâncias do traço.</summary>
    public static IReadOnlyList<StrokePoint> Points(IReadOnlyList<InkPoint> input, StrokeOutlineOptions options)
        => Points(input, options, timestamps: null);

    internal static IReadOnlyList<StrokePoint> Points(
        IReadOnlyList<InkPoint> input, StrokeOutlineOptions options, List<double>? timestamps)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        List<StrokePoint> points = BuildPoints(input, options, timestamps);
        if (options.SimulatePressure && options.Size > 0 && points.Count > 1 && input[0].Pressure is null)
        {
            SimulatePressures(points, options);
        }

        return points;
    }

    /// <summary>Retorna os vértices em ordem, com fechamento implícito do último ao primeiro.</summary>
    public static IReadOnlyList<(double X, double Y)> Outline(IReadOnlyList<InkPoint> input, StrokeOutlineOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        if (input.Count == 0 || options.Size <= 0)
        {
            return [];
        }

        IReadOnlyList<StrokePoint> points = Points(input, options);
        Point first = (points[0].X, points[0].Y);
        if (points.Count == 1)
        {
            return DrawDot(first, DotRadius(input[0], options));
        }

        // Os dois lados são amostrados separadamente para eliminar variações pequenas do contorno.
        double minDistance = options.Size * options.Smoothing;
        double minDistanceSquared = minDistance * minDistance;
        var left = new List<Point>(points.Count + StartArcSteps + EndArcSteps);
        var right = new List<Point>(points.Count);
        Point previousLeft = first;
        Point previousRight = first;
        Point previousVector = points[0].Vector;
        bool previousCorner = false;
        int lastIndex = points.Count - 1;
        double totalLength = points[lastIndex].RunningLength;
        double radius = options.Size / 2;

        for (int i = 0; i < points.Count; i++)
        {
            StrokePoint sample = points[i];
            bool isLast = i == lastIndex;
            if (!isLast && totalLength - sample.RunningLength < EndNoiseThreshold)
            {
                continue;
            }

            radius = GetRadius(sample, options, totalLength);
            Point point = (sample.X, sample.Y);
            Point nextVector = isLast ? sample.Vector : points[i + 1].Vector;
            double nextDot = isLast ? 1 : Dot(sample.Vector, nextVector);

            // Numa curva fechada, as tangentes se opõem. Dois arcos contornam a virada
            // sem unir os lados em linha reta de uma margem à outra do traço.
            if (IsCorner(sample.Vector, previousVector, nextDot, ref previousCorner))
            {
                Point offset = Scale(Perpendicular(previousVector), radius);
                AppendArc(left, point, Scale(offset, -1), ArcPi, StartArcSteps, includeStart: true);
                AppendArc(right, point, offset, -ArcPi, StartArcSteps, includeStart: true);
                previousLeft = left[^1];
                previousRight = right[^1];
                continue;
            }

            // A normal interpolada mantém contínua a passagem entre segmentos nas curvas suaves.
            Point tangent = Lerp(nextVector, sample.Vector, nextDot);
            Point normal = Scale(Perpendicular(tangent), radius);
            Point leftPoint = Subtract(point, normal);
            Point rightPoint = Add(point, normal);
            if (i <= 1 || isLast || DistanceSquared(previousLeft, leftPoint) > minDistanceSquared)
            {
                left.Add(leftPoint);
                previousLeft = leftPoint;
            }

            if (i <= 1 || isLast || DistanceSquared(previousRight, rightPoint) > minDistanceSquared)
            {
                right.Add(rightPoint);
                previousRight = rightPoint;
            }

            previousVector = sample.Vector;
        }

        // Percorre um lado, a ponta final, o lado oposto em sentido inverso e a ponta inicial.
        StrokePoint last = points[lastIndex];
        Point startLeft = left[0];
        Point startRight = right[0];
        AppendEndCap(left, last, radius, options);
        for (int i = right.Count - 1; i >= 0; i--)
        {
            left.Add(right[i]);
        }

        AppendStartCap(left, first, startLeft, startRight, options);
        return left;
    }

    internal static double DotRadius(InkPoint sample, StrokeOutlineOptions options) =>
        options.Size * (0.5 + (options.Thinning * ((sample.Pressure ?? 0.5) - 0.5)));

    private static List<StrokePoint> BuildPoints(
        IReadOnlyList<InkPoint> input, StrokeOutlineOptions options, List<double>? timestamps)
    {
        var samples = new List<Point>(input.Count);
        List<double>? pressures = input.Count > 0 && input[0].Pressure.HasValue ? new(input.Count) : null;
        List<double>? sampleTimes = timestamps is null ? null : new(input.Count);
        for (int i = 0; i < input.Count; i++)
        {
            InkPoint sample = input[i];
            Point point = (sample.X, sample.Y);
            if (samples.Count == 0 || samples[^1] != point)
            {
                samples.Add(point);
                pressures?.Add(sample.Pressure ?? 0.5);
                sampleTimes?.Add(sample.TimestampMs);
            }
        }

        if (samples.Count == 0)
        {
            return [];
        }

        Point previous = samples[0];
        if (samples.Count == 2)
        {
            // Subdivide o segmento mínimo para que a suavização também atue em traços curtos.
            Point end = samples[1];
            samples.RemoveAt(1);
            double endPressure = pressures?[1] ?? 0.5;
            pressures?.RemoveAt(1);
            for (int i = 1; i <= 4; i++)
            {
                samples.Add(Lerp(previous, end, i / 4.0));
                pressures?.Add(CenterlineSample.Mix(pressures[0], endPressure, i / 4.0));
            }

            if (sampleTimes is not null)
            {
                double endTime = sampleTimes[1];
                sampleTimes.RemoveAt(1);
                for (int i = 1; i <= 4; i++)
                {
                    sampleTimes.Add(CenterlineSample.Mix(sampleTimes[0], endTime, i / 4.0));
                }
            }
        }

        var points = new List<StrokePoint>(samples.Count) { new(previous.X, previous.Y, pressures?[0] ?? 0.25, 0, 0, default) };
        timestamps?.Add(sampleTimes![0]);
        double runningLength = 0;
        bool reachedMinimumLength = false;
        double weight = 0.15 + ((1 - options.Streamline) * 0.85);
        int lastIndex = samples.Count - 1;
        for (int i = 1; i <= lastIndex; i++)
        {
            // O streamline interpola entre o último ponto emitido e a amostra atual.
            Point point = options.Last && i == lastIndex ? samples[i] : Lerp(previous, samples[i], weight);
            Point delta = Subtract(previous, point);
            double distance = double.Hypot(delta.X, delta.Y);
            if (distance == 0)
            {
                continue;
            }

            // A tangente inicial só é estabelecida depois de acumular movimento suficiente.
            runningLength += distance;
            if (i < lastIndex && !reachedMinimumLength)
            {
                if (runningLength < options.Size)
                {
                    continue;
                }

                reachedMinimumLength = true;
            }

            Point vector = (delta.X / distance, delta.Y / distance);
            points.Add(new StrokePoint(point.X, point.Y, pressures?[i] ?? 0.5, distance, runningLength, vector));
            timestamps?.Add(sampleTimes![i]);
            previous = point;
        }

        if (points.Count > 1)
        {
            points[0] = points[0] with { Vector = points[1].Vector };
        }

        return points;
    }

    private static void SimulatePressures(List<StrokePoint> points, StrokeOutlineOptions options)
    {
        // As primeiras amostras dão a estimativa inicial. Deslocamentos maiores por amostra
        // reduzem a pressão, com uma transição gradual a partir do valor anterior.
        double pressure = points[0].Pressure;
        for (int i = 0; i < Math.Min(10, points.Count); i++)
        {
            pressure = (pressure + SimulatePressure(pressure, points[i].Distance, options.Size)) / 2;
        }

        Point previousVector = points[0].Vector;
        bool previousCorner = false;
        int lastIndex = points.Count - 1;
        double totalLength = points[lastIndex].RunningLength;
        for (int i = 0; i < points.Count; i++)
        {
            StrokePoint point = points[i];
            double current = SimulatePressure(pressure, point.Distance, options.Size);
            points[i] = point with { Pressure = current };
            if (i == lastIndex || totalLength - point.RunningLength < EndNoiseThreshold)
            {
                continue;
            }

            // Ruído próximo da ponta e amostras de virada não realimentam a pressão do contorno.
            double nextDot = Dot(point.Vector, points[i + 1].Vector);
            if (!IsCorner(point.Vector, previousVector, nextDot, ref previousCorner))
            {
                pressure = current;
                previousVector = point.Vector;
            }
        }
    }

    private static double SimulatePressure(double pressure, double distance, double size)
    {
        double speed = Math.Min(1, distance / size);
        return Math.Min(1, pressure + (((1 - speed) - pressure) * speed * PressureChangeRate));
    }

    private static bool IsCorner(Point vector, Point previousVector, double nextDot, ref bool previousCorner)
    {
        bool nextCorner = nextDot < 0;
        bool corner = nextCorner || (!previousCorner && Dot(vector, previousVector) < 0);
        previousCorner = nextCorner;
        return corner;
    }

    internal static double GetRadius(StrokePoint point, StrokeOutlineOptions options, double totalLength)
    {
        // A pressão modifica o raio base. O afinamento aplica as curvas originais nas pontas.
        double radius = options.Size * (0.5 - (options.Thinning * (0.5 - point.Pressure)));
        double remaining = totalLength - point.RunningLength;
        double start = 1;
        double end = 1;
        if (point.RunningLength < options.TaperStart)
        {
            double t = point.RunningLength / options.TaperStart;
            start = t * (2 - t);
        }

        if (remaining < options.TaperEnd)
        {
            double t = (remaining / options.TaperEnd) - 1;
            end = 1 + (t * t * t);
        }

        return Math.Max(MinimumRadius, radius * Math.Min(start, end));
    }

    private static Point[] DrawDot(Point center, double radius)
    {
        var points = new Point[StartArcSteps];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = Math.Tau * i / points.Length;
            points[i] = Add(center, Rotate((radius, 0), angle));
        }

        return points;
    }

    private static void AppendStartCap(List<Point> outline, Point center, Point left, Point right, StrokeOutlineOptions options)
    {
        if (options.TaperStart > 0)
        {
            return;
        }

        if (options.CapStart)
        {
            AppendArc(outline, center, Subtract(right, center), ArcPi, StartArcSteps);
            return;
        }

        Point width = Subtract(left, right);
        Point near = Scale(width, 0.5);
        Point far = Scale(width, 0.51);
        outline.Add(Subtract(center, near));
        outline.Add(Subtract(center, far));
        outline.Add(Add(center, far));
        outline.Add(Add(center, near));
    }

    private static void AppendEndCap(List<Point> outline, StrokePoint last, double radius, StrokeOutlineOptions options)
    {
        Point center = (last.X, last.Y);
        if (options.TaperEnd > 0)
        {
            outline.Add(center);
            return;
        }

        Point offset = Scale(Perpendicular(last.Vector), -radius);
        if (options.CapEnd)
        {
            // A volta adicional do arco acompanha a construção da ponta no algoritmo original.
            AppendArc(outline, center, offset, 3 * ArcPi, EndArcSteps);
            return;
        }

        Point inner = Scale(offset, 0.99);
        outline.Add(Add(center, offset));
        outline.Add(Add(center, inner));
        outline.Add(Subtract(center, inner));
        outline.Add(Subtract(center, offset));
    }

    private static void AppendArc(
        List<Point> outline, Point center, Point offset, double sweep, int steps,
        bool includeStart = false)
    {
        int first = includeStart ? 0 : 1;
        for (int i = first; i <= steps; i++)
        {
            outline.Add(Add(center, Rotate(offset, sweep * i / steps)));
        }
    }

    private static Point Rotate(Point point, double angle)
    {
        (double sin, double cos) = Math.SinCos(angle);
        return ((point.X * cos) - (point.Y * sin), (point.X * sin) + (point.Y * cos));
    }

    private static Point Add(Point a, Point b) => (a.X + b.X, a.Y + b.Y);

    private static Point Subtract(Point a, Point b) => (a.X - b.X, a.Y - b.Y);

    private static Point Scale(Point point, double scale) => (point.X * scale, point.Y * scale);

    private static Point Perpendicular(Point point) => (point.Y, -point.X);

    private static Point Lerp(Point a, Point b, double t) => Add(a, Scale(Subtract(b, a), t));

    private static double Dot(Point a, Point b) => (a.X * b.X) + (a.Y * b.Y);

    private static double DistanceSquared(Point a, Point b)
    {
        Point delta = Subtract(a, b);
        return Dot(delta, delta);
    }
}
