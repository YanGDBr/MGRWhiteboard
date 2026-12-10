using MGR.Core.Geometry;

namespace MGR.Recognition.Geometry;

/// <summary>Ajusta esboços feitos com a ferramenta de formas.</summary>
public static partial class ShapeFitter
{
    private const double SnapAngle = 5 * Math.PI / 180;
    private const double ClosureGap = 0.08;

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

        Candidate? fit = TryClose(paths) is { } contour
            ? FitClosed(contour)
            : FitOpen(paths);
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

    private static Point[]? TryClose(Point[][] paths)
    {
        var contour = new List<Point>(paths[0]);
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

        return CloseLoop([.. contour]);
    }

    /// <summary>
    /// Fecha o contorno onde o fim chega mais perto do começo: o trecho que passou do ponto de partida (ou
    /// que começou antes do fechamento) é cortado. Nulo se o fim não chega a <see cref="LoopGap"/> do começo.
    /// </summary>
    private static Point[]? CloseLoop(Point[] chain)
    {
        int span = Math.Max(2, chain.Length / 5);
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