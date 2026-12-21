using MGR.Core.Geometry;

namespace MGR.Recognition.Geometry;

/// <summary>Ajusta esboços feitos com a ferramenta de formas.</summary>
public static partial class ShapeFitter
{
    private const double SnapAngle = 5 * Math.PI / 180;

    /// <summary>Distância máxima entre o fim de um traço e o começo do seguinte para os dois formarem um contorno.</summary>
    private const double ClosureGap = 0.2;

    /// <summary>
    /// Abertura máxima de uma forma que não fechou (o fim longe do começo) para ainda contar como fechada, desde que
    /// o traço tenha dado quase a volta inteira (<see cref="OpenLoopTurn"/>).
    /// </summary>
    private const double OpenLoopGap = 0.75;

    /// <summary>Quanto o traço aberto precisa ter virado, somando as curvas, para valer como uma volta (225°).</summary>
    private const double OpenLoopTurn = 1.25 * Math.PI;

    /// <summary>Trecho máximo das pontas (no tamanho normalizado) usado para achar a direção do começo e do fim.</summary>
    private const double EndReach = 0.3;

    /// <summary>Distância máxima entre o fim e o começo para a forma contar como fechada (com o mouse, raramente fecha certo).</summary>
    private const double LoopGap = 0.12;
    private const double FitErrorLimit = 0.045;

    /// <summary>Devolve a forma regular mais próxima, ou nulo quando o ajuste é incerto.</summary>
    public static FittedShape? Fit(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);

        IReadOnlyList<InkPoint>[] nonempty = [.. strokes.Where(stroke => stroke.Count > 0)];
        if (nonempty.Length == 0)
        {
            return null;
        }

        Bounds bounds = Bounds.FromPoints(nonempty.SelectMany(stroke => stroke));
        double scale = Math.Max(bounds.Width, bounds.Height);
        if (!(scale > 0) || !double.IsFinite(scale))
        {
            return null;
        }

        // Trabalhar perto da origem deixa os limiares independentes do tamanho do desenho.
        var origin = new Point(bounds.Left, bounds.Top);
        Point[][] paths = [.. nonempty.Select(stroke => stroke
            .Select(p => (new Point(p.X, p.Y) - origin) / scale).ToArray())];
        if (paths.Any(path => path.All(point => point == path[0])))
        {
            return null;
        }

        Candidate? fit = paths.Length == 1
            ? FitShaft(paths[0]) ?? FitContinuousArrow(paths[0])
            : FitLooseArrow(paths);
        if (fit is null)
        {
            fit = TryClose(paths) is { } loop
                ? loop.Contours.Select(contour => FitClosed(contour, loop.Drawn)).Aggregate((Candidate?)null, BetterFit)
                : FitOpen(paths);
        }
        if (fit is null)
        {
            return null;
        }

        ShapeDetail detail = fit.Detail != ShapeDetail.None ? fit.Detail : fit.Kind switch
        {
            GeometricShapeKind.Line => ShapeDetail.Line,
            GeometricShapeKind.Arrow => ShapeDetail.Arrow,
            _ => ShapeDetail.None,
        };
        return new FittedShape(fit.Kind, [.. fit.Points.Select(point => origin + (point * scale))
            .Select(point => (point.X, point.Y))], Math.Clamp(1 - (fit.Error / FitErrorLimit), 0, 1), detail);
    }

    private static Candidate? FitOpen(Point[][] paths)
    {
        var segments = new List<Segment>();
        foreach (Point[] path in paths)
        {
            List<int>? corners = Simplify(path, 0.022, 6 - segments.Count);
            if (corners is null)
            {
                return null;
            }

            for (int i = 1; i < corners.Count; i++)
            {
                int first = corners[i - 1];
                Point[] points = path[first..(corners[i] + 1)];
                segments.Add(new Segment(points));
            }
        }

        if (segments is [Segment line] && line.IsStraight(0.12))
        {
            (Point start, Point end) = SnapLine(line.Start, line.End);
            return Accept(GeometricShapeKind.Line, [start, end], SegmentError(line.Points, start, end));
        }

        return FitArrow(segments);
    }

    private static Candidate? FitArrow(List<Segment> segments)
    {
        if (segments.Count < 3)
        {
            return null;
        }

        Segment shaft = segments.MaxBy(segment => segment.Length)!;
        if (!shaft.IsStraight(0.12))
        {
            return null;
        }

        Candidate? forward = FitArrowAt(segments, shaft, shaft.Start, shaft.End);
        Candidate? backward = FitArrowAt(segments, shaft, shaft.End, shaft.Start);
        return BetterFit(forward, backward);
    }

    private static Candidate? FitArrowAt(List<Segment> segments, Segment shaft, Point start, Point tip)
    {
        Point axis = (tip - start) / shaft.Length;
        double errorSquared = 0;
        bool hasLeftWing = false;
        bool hasRightWing = false;
        foreach (Segment wing in segments)
        {
            if (wing == shaft)
            {
                continue;
            }

            (Point joint, Point end) = (wing.Start - tip).Length < (wing.End - tip).Length
                ? (wing.Start, wing.End)
                : (wing.End, wing.Start);
            Point direction = end - joint;
            double jointGap = (joint - tip).Length;
            double backward = -direction.Dot(axis);
            double sideways = axis.Cross(direction);
            if (jointGap > 0.075 * shaft.Length
                || wing.Length < 0.08 * shaft.Length || wing.Length > 0.55 * shaft.Length
                || backward < 0.30 * wing.Length || Math.Abs(sideways) < 0.30 * wing.Length
                || !wing.IsStraight(0.24))
            {
                return null;
            }

            double error = SegmentError(wing.Points, joint, end);
            errorSquared += (error * error) + (jointGap * jointGap);
            hasLeftWing |= sideways < 0;
            hasRightWing |= sideways > 0;
        }

        if (!hasLeftWing || !hasRightWing)
        {
            return null;
        }

        (start, tip) = SnapLine(start, tip);
        double shaftError = SegmentError(shaft.Points, start, tip);
        double errorRms = Math.Sqrt((errorSquared + (shaftError * shaftError)) / segments.Count);
        return Accept(GeometricShapeKind.Arrow, [start, tip], errorRms);
    }

    /// <summary>
    /// Junta os traços num contorno e o fecha. <c>Drawn</c> é o caminho desenhado quando o fim não chegou ao começo
    /// (os contornos então são as maneiras de completá-lo); nulo quando o contorno fechou de verdade.
    /// </summary>
    private static (Point[][] Contours, Point[]? Drawn)? TryClose(Point[][] paths)
    {
        // Em um contorno aberto com vários traços, o primeiro pode ter sido feito no
        // sentido oposto. Tentar a outra ponta evita perder a conexão mais próxima.
        return JoinContour(paths, false) ?? (paths.Length > 1 ? JoinContour(paths, true) : null);
    }

    private static (Point[][] Contours, Point[]? Drawn)? JoinContour(Point[][] paths, bool reverse)
    {
        var contour = new List<Point>(paths[0]);
        if (reverse)
        {
            contour.Reverse();
        }

        var remaining = paths.Skip(1).ToList();
        while (remaining.Count > 0)
        {
            Point last = contour[^1];
            Point[] next = remaining.MinBy(path => Math.Min((path[0] - last).Length, (path[^1] - last).Length))!;
            double startGap = (next[0] - last).Length;
            double endGap = (next[^1] - last).Length;
            if (Math.Min(startGap, endGap) > ClosureGap)
            {
                return null;
            }

            contour.AddRange(startGap <= endGap ? next : next.Reverse());
            remaining.Remove(next);
        }

        Point[] chain = [.. contour];
        if (CloseLoop(chain) is { } closed)
        {
            return ([closed], null);
        }

        return CompleteOpenLoop(chain) is { Length: > 0 } completed ? (completed, chain) : null;
    }

    /// <summary>
    /// Forma que quase fechou: se o traço deu quase a volta e a abertura é pequena perto do tamanho, completa o
    /// contorno de duas maneiras, e fica o ajuste melhor: a abertura vira um segmento reto (ela ficou no meio de um
    /// lado) ou, quando os trechos do começo e do fim apontam um para o outro em ângulo, ganha o canto que faltou,
    /// no cruzamento deles.
    /// </summary>
    private static Point[][] CompleteOpenLoop(Point[] chain)
    {
        if (chain.Length < 8 || (chain[^1] - chain[0]).Length > OpenLoopGap || Math.Abs(TotalTurn(chain)) < OpenLoopTurn)
        {
            return [];
        }

        // As pontas medidas por comprimento: um lado curto antes da abertura não pode levar junto o canto anterior.
        int head = Reach(chain, fromEnd: false);
        int tail = Reach(chain, fromEnd: true);
        (Point Origin, Point Direction) end = FitLine([.. chain[^tail..]]);
        (Point Origin, Point Direction) start = FitLine([.. chain[..head]]);
        if (Intersect(end, start) is { } corner)
        {
            // O canto tem de ficar à frente do fim (no sentido do traço) e atrás do começo, e não longe da abertura.
            Point forward = chain[^1] - chain[^tail];
            Point backward = chain[0] - chain[head - 1];
            double gap = (chain[^1] - chain[0]).Length;
            if ((corner - chain[^1]).Dot(forward) > 0 && (corner - chain[0]).Dot(backward) > 0
                && (corner - chain[^1]).Length <= 1.2 * gap && (corner - chain[0]).Length <= 1.2 * gap)
            {
                return [chain, [.. chain, corner]];
            }
        }

        return [chain];
    }

    /// <summary>
    /// Quantos pontos da ponta formam o trecho reto dela: até <see cref="EndReach"/> de comprimento, parando antes
    /// do canto anterior (quando a direção desde a ponta se afasta mais de 15° da direção inicial).
    /// </summary>
    private static int Reach(Point[] chain, bool fromEnd)
    {
        Point At(int k) => fromEnd ? chain[^(k + 1)] : chain[k];
        Point tip = At(0);
        Point? initial = null;
        double length = 0;
        int count = 1;
        while (count < chain.Length / 2)
        {
            length += (At(count) - At(count - 1)).Length;
            Point chord = At(count) - tip;
            if (initial is null && length >= 0.05)
            {
                initial = chord / chord.Length;
            }
            else if (initial is { } direction && Math.Abs(Math.Atan2(direction.Cross(chord), direction.Dot(chord))) > 15 * Math.PI / 180)
            {
                break;
            }

            if (length > EndReach)
            {
                break;
            }

            count++;
        }

        return Math.Clamp(count, 3, Math.Max(3, chain.Length / 2));
    }

    /// <summary>Soma das viradas do caminho (positiva num sentido, negativa no outro), medida em pontos espaçados.</summary>
    private static double TotalTurn(Point[] path)
    {
        Point[] samples = ResampleOpen(path, 48);
        double turn = 0;
        for (int i = 2; i < samples.Length; i++)
        {
            Point before = samples[i - 1] - samples[i - 2];
            Point after = samples[i] - samples[i - 1];
            turn += Math.Atan2(before.Cross(after), before.Dot(after));
        }

        return turn;
    }

    /// <summary>Pontos igualmente espaçados ao longo de um caminho aberto (sem ligar o fim ao começo).</summary>
    private static Point[] ResampleOpen(Point[] path, int count)
    {
        var cumulative = new double[path.Length];
        for (int i = 1; i < path.Length; i++)
        {
            cumulative[i] = cumulative[i - 1] + (path[i] - path[i - 1]).Length;
        }

        var samples = new Point[count];
        int segment = 1;
        for (int i = 0; i < count; i++)
        {
            double distance = cumulative[^1] * i / (count - 1);
            while (segment < path.Length - 1 && cumulative[segment] < distance)
            {
                segment++;
            }

            double length = cumulative[segment] - cumulative[segment - 1];
            double fraction = length > 0 ? Math.Clamp((distance - cumulative[segment - 1]) / length, 0, 1) : 0;
            samples[i] = path[segment - 1] + ((path[segment] - path[segment - 1]) * fraction);
        }

        return samples;
    }

    /// <summary>
    /// Fecha o contorno onde o fim chega mais perto do começo: o trecho que passou do ponto de partida (ou
    /// que começou antes do fechamento) é cortado. Nulo se o fim não chega a <see cref="LoopGap"/> do começo.
    /// </summary>
    private static Point[]? CloseLoop(Point[] chain)
    {
        // Limita a busca quadrática e evita que uma pausa perto de uma ponta elimine um lado.
        if (chain.Length > 192)
        {
            chain = ResampleOpen(chain, 192);
        }

        int span = Math.Max(1, chain.Length / 5);
        double best = double.PositiveInfinity;
        (int Start, int End) cut = (0, chain.Length - 1);
        for (int j = 0; j < span; j++)
        {
            for (int i = chain.Length - span; i < chain.Length; i++)
            {
                double distance = (chain[i] - chain[j]).Length;
                if (i > j && distance < best)
                {
                    best = distance;
                    cut = (j, i);
                }
            }
        }

        return best <= LoopGap ? chain[cut.Start..(cut.End + 1)] : null;
    }

    // Douglas–Peucker conserva os índices para medir o erro nos pontos originais de cada lado.
    private static List<int>? Simplify(Point[] path, double tolerance, int maxCorners)
    {
        if (maxCorners < 2)
        {
            return null;
        }

        var corners = new List<int> { 0, path.Length - 1 };
        var spans = new Stack<(int Start, int End)>();
        spans.Push((0, path.Length - 1));
        while (spans.TryPop(out (int Start, int End) span))
        {
            int farthest = -1;
            double maxError = tolerance * tolerance;
            for (int i = span.Start + 1; i < span.End; i++)
            {
                double error = DistanceToSegmentSquared(path[i], path[span.Start], path[span.End]);
                if (error > maxError)
                {
                    farthest = i;
                    maxError = error;
                }
            }

            if (farthest >= 0)
            {
                corners.Add(farthest);
                if (corners.Count > maxCorners)
                {
                    return null;
                }

                spans.Push((span.Start, farthest));
                spans.Push((farthest, span.End));
            }
        }

        corners.Sort();
        return corners;
    }

    private static (Point Start, Point End) SnapLine(Point start, Point end)
    {
        Point delta = end - start;
        Point axis = SnapAxis(delta / delta.Length);
        Point middle = (start + end) / 2;
        Point half = axis * (delta.Dot(axis) / 2);
        return (middle - half, middle + half);
    }

    private static Point SnapAxis(Point unit)
    {
        double sine = Math.Sin(SnapAngle);
        if (Math.Abs(unit.Y) <= sine)
        {
            return new Point(Math.Sign(unit.X), 0);
        }

        return Math.Abs(unit.X) <= sine ? new Point(0, Math.Sign(unit.Y)) : unit;
    }

    private static double SegmentError(Point[] points, Point start, Point end) =>
        Math.Sqrt(points.Average(point => DistanceToSegmentSquared(point, start, end)));

    private static double PathLength(ReadOnlySpan<Point> path, double spacing)
    {
        // Ignora oscilações pequenas sem eliminar retornos ao longo do próprio segmento.
        double length = 0;
        Point previous = path[0];
        foreach (Point point in path[1..^1])
        {
            double distance = (point - previous).Length;
            if (distance >= spacing)
            {
                length += distance;
                previous = point;
            }
        }

        return length + (path[^1] - previous).Length;
    }

    private static double DistanceToSegmentSquared(Point point, Point start, Point end)
    {
        Point edge = end - start;
        double lengthSquared = edge.Dot(edge);
        double t = lengthSquared > 0 ? Math.Clamp((point - start).Dot(edge) / lengthSquared, 0, 1) : 0;
        Point delta = point - (start + (edge * t));
        return delta.Dot(delta);
    }

    private static Candidate? Accept(GeometricShapeKind kind, Point[] points, double error) =>
        error < FitErrorLimit ? new Candidate(kind, points, error) : null;

    private static Candidate? BetterFit(Candidate? first, Candidate? second) =>
        first is null || (second is not null && second.Error < first.Error) ? second : first;

    private sealed record Candidate(GeometricShapeKind Kind, Point[] Points, double Error)
    {
        public ShapeDetail Detail { get; init; }
    }

    private sealed class Segment(Point[] points)
    {
        public Point[] Points { get; } = points;
        public Point Start => Points[0];
        public Point End => Points[^1];
        public double Length { get; } = (points[^1] - points[0]).Length;

        public bool IsStraight(double extraLength) => Length > 0
            && PathLength(Points, Math.Max(0.012, 0.025 * Length)) <= (1 + extraLength) * Length
            && SegmentError(Points, Start, End) <= 0.045 * Length;
    }

    private readonly record struct Point(double X, double Y)
    {
        public double Length => Math.Sqrt(Dot(this));
        public Point Perpendicular => new(-Y, X);
        public double Dot(Point other) => (X * other.X) + (Y * other.Y);
        public double Cross(Point other) => (X * other.Y) - (Y * other.X);
        public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
        public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
        public static Point operator *(Point point, double factor) => new(point.X * factor, point.Y * factor);
        public static Point operator /(Point point, double divisor) => new(point.X / divisor, point.Y / divisor);
    }
}