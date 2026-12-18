namespace MGR.Rendering.Ink;

internal readonly record struct CenterlineSample(double X, double Y, double TimeMs, double Radius)
{
    internal double DistanceTo(CenterlineSample other) => double.Hypot(other.X - X, other.Y - Y);

    internal static CenterlineSample Lerp(CenterlineSample a, CenterlineSample b, double t) => new(
        Mix(a.X, b.X, t), Mix(a.Y, b.Y, t), Mix(a.TimeMs, b.TimeMs, t), Mix(a.Radius, b.Radius, t));

    internal static double Mix(double a, double b, double t) => a + ((b - a) * t);
}

internal static class CenterlineCurves
{
    // Limita o trabalho por intervalo. O erro nos controles evita subdividir trechos praticamente retos.
    private const int MaxSubdivisions = 16;

    internal static IReadOnlyList<CenterlineSample> Sample(
        IReadOnlyList<CenterlineSample> path, InkCurve curve, double width, bool signatureWidth = false)
    {
        if (path.Count < 2 || curve is InkCurve.Linear or InkCurve.Automatic)
        {
            return path;
        }

        double tolerance = Math.Clamp(width * 0.04, 0.06, 0.3);
        var result = new List<CenterlineSample>(path.Count) { path[0] };
        for (int i = 1; i < path.Count; i++)
        {
            CenterlineSample start = path[i - 1], end = path[i];
            // Os pontos auxiliares prolongam a direção nas pontas. Na B-spline uniforme isso também
            // mantém as duas pontas ancoradas, apesar de a curva aproximar os pontos intermediários.
            CenterlineSample before = i > 1 ? path[i - 2] : CenterlineSample.Lerp(end, start, 2);
            CenterlineSample after = i + 1 < path.Count ? path[i + 1] : CenterlineSample.Lerp(start, end, 2);
            Cubic span = curve switch
            {
                InkCurve.CubicBezier => Bezier(before, start, end, after, signatureWidth),
                InkCurve.CatmullRom => CatmullRom(before, start, end, after),
                InkCurve.BSpline => BSpline(before, start, end, after),
                _ => throw new ArgumentOutOfRangeException(nameof(curve)),
            };

            double error = Math.Max(
                Deviation(span.FirstControl, CenterlineSample.Lerp(span.Start, span.End, 1.0 / 3)),
                Deviation(span.SecondControl, CenterlineSample.Lerp(span.Start, span.End, 2.0 / 3)));
            int steps = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(error / tolerance)), 1, MaxSubdivisions);
            for (int j = 1; j < steps; j++)
            {
                result.Add(span.At((double)j / steps));
            }

            result.Add(i == path.Count - 1 ? end : span.End);
        }

        return result;
    }

    private static Cubic Bezier(
        CenterlineSample before, CenterlineSample start, CenterlineSample end, CenterlineSample after, bool signatureWidth)
    {
        // Na técnica da Signature Pad e da Square, as tangentes seguem os vizinhos e cada alça ocupa
        // uma fração da corda. O raio da Signature Pad progride mais devagar no início do segmento.
        double chord = start.DistanceTo(end);
        double firstWeight = HalfChordFraction(chord, before.DistanceTo(start));
        double secondWeight = -HalfChordFraction(chord, end.DistanceTo(after));
        CenterlineSample first = CenterlineSample.Lerp(start, end, 1.0 / 3);
        CenterlineSample second = CenterlineSample.Lerp(start, end, 2.0 / 3);
        return new(start,
            first with
            {
                X = start.X + ((end.X - before.X) * firstWeight),
                Y = start.Y + ((end.Y - before.Y) * firstWeight),
                Radius = signatureWidth ? start.Radius : first.Radius,
            },
            second with
            {
                X = end.X + ((after.X - start.X) * secondWeight),
                Y = end.Y + ((after.Y - start.Y) * secondWeight),
                Radius = signatureWidth ? start.Radius : second.Radius,
            }, end);
    }

    private static double HalfChordFraction(double chord, double neighbor) => chord == 0 ? 0 : 0.5 * (chord / (chord + neighbor));

    private static Cubic CatmullRom(CenterlineSample before, CenterlineSample start, CenterlineSample end, CenterlineSample after)
    {
        // Na forma de Bézier da Catmull–Rom centrípeta, o intervalo entre nós é a raiz da distância.
        double interval = Math.Sqrt(start.DistanceTo(end));
        CenterlineSample first = CatmullControl(before, start, end, interval);
        CenterlineSample second = CatmullControl(after, end, start, interval);
        return new(start, first, second, end);
    }

    private static CenterlineSample CatmullControl(
        CenterlineSample previous, CenterlineSample point, CenterlineSample next, double interval)
    {
        CenterlineSample linear = CenterlineSample.Lerp(point, next, 1.0 / 3);
        double previousInterval = Math.Sqrt(previous.DistanceTo(point));
        if (interval == 0 || previousInterval == 0)
        {
            return linear;
        }

        double ratio = interval / (interval + previousInterval);
        double fromPrevious = (interval / previousInterval) * ratio / 3;
        double toNext = (1 - ratio) / 3;
        double radius = point.Radius + ((point.Radius - previous.Radius) * fromPrevious) + ((next.Radius - point.Radius) * toNext);
        return new(
            point.X + ((point.X - previous.X) * fromPrevious) + ((next.X - point.X) * toNext),
            point.Y + ((point.Y - previous.Y) * fromPrevious) + ((next.Y - point.Y) * toNext),
            linear.TimeMs,
            Math.Clamp(radius, Math.Min(point.Radius, next.Radius), Math.Max(point.Radius, next.Radius)));
    }

    private static Cubic BSpline(CenterlineSample before, CenterlineSample start, CenterlineSample end, CenterlineSample after)
    {
        // Forma de Bézier de um intervalo da B-spline cúbica uniforme.
        CenterlineSample first = CenterlineSample.Lerp(start, end, 1.0 / 3);
        CenterlineSample second = CenterlineSample.Lerp(end, start, 1.0 / 3);
        return new(
            CenterlineSample.Lerp(first, CenterlineSample.Lerp(start, before, 1.0 / 3), 0.5),
            first, second,
            CenterlineSample.Lerp(second, CenterlineSample.Lerp(end, after, 1.0 / 3), 0.5));
    }

    private static double Deviation(CenterlineSample a, CenterlineSample b) => a.DistanceTo(b) + Math.Abs(a.Radius - b.Radius);

    private readonly record struct Cubic(CenterlineSample Start, CenterlineSample FirstControl, CenterlineSample SecondControl, CenterlineSample End)
    {
        internal CenterlineSample At(double t)
        {
            CenterlineSample a = CenterlineSample.Lerp(Start, FirstControl, t);
            CenterlineSample b = CenterlineSample.Lerp(FirstControl, SecondControl, t);
            CenterlineSample c = CenterlineSample.Lerp(SecondControl, End, t);
            return CenterlineSample.Lerp(CenterlineSample.Lerp(a, b, t), CenterlineSample.Lerp(b, c, t), t);
        }
    }
}
