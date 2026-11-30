namespace MGR.Recognition.Geometry;

public static partial class ShapeFitter
{
    private const int EllipseSampleCount = 96;

    private static Candidate? FitClosed(Point[] contour) =>
        BetterFit(FitPolygon(contour), FitEllipse(ResampleLoop(contour)));

    private static Candidate? FitPolygon(Point[] contour)
    {
        int first = FarthestIndex(contour, contour[0]);
        int opposite = FarthestIndex(contour, contour[first]);
        if (first == opposite)
        {
            return null;
        }

        Point[] firstArc = ContourArc(contour, first, opposite);
        Point[] secondArc = ContourArc(contour, opposite, first);
        const double cornerTolerance = 0.032;
        List<int>? firstCorners = Simplify(firstArc, cornerTolerance, 4);
        List<int>? secondCorners = Simplify(secondArc, cornerTolerance, 4);
        if (firstCorners is null || secondCorners is null)
        {
            return null;
        }

        Point[] corners = [.. firstCorners.SkipLast(1).Select(i => firstArc[i]),
            .. secondCorners.SkipLast(1).Select(i => secondArc[i])];
        if (corners.Length is not (3 or 4))
        {
            return null;
        }

        double winding = Math.Sign((corners[1] - corners[0]).Cross(corners[2] - corners[1]));
        for (int i = 0; i < corners.Length; i++)
        {
            Point side = corners[(i + 1) % corners.Length] - corners[i];
            Point nextSide = corners[(i + 2) % corners.Length] - corners[(i + 1) % corners.Length];
            if (side.Length < 0.075 || side.Cross(nextSide) * winding < 0.005)
            {
                return null;
            }

            if (corners.Length == 4 && Math.Abs(side.Dot(nextSide)) > 0.35 * side.Length * nextSide.Length)
            {
                return null;
            }
        }

        Point[] vertices = corners.Length == 4 ? FitRectangle(corners, winding) : corners;
        int[] sides = [.. firstCorners, .. secondCorners.Skip(1).Select(i => i + firstArc.Length - 1)];
        Point[] loop = [.. firstArc, .. secondArc.Skip(1)];
        double sumSquared = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            double sideLength = (loop[sides[i + 1]] - loop[sides[i]]).Length;
            if (PathLength(loop.AsSpan(sides[i], sides[i + 1] - sides[i] + 1), 0.018) > 1.20 * sideLength)
            {
                return null;
            }

            for (int j = sides[i]; j < sides[i + 1]; j++)
            {
                double error = DistanceToSegmentSquared(loop[j], vertices[i], vertices[(i + 1) % vertices.Length]);
                if (error > 0.075 * 0.075)
                {
                    return null;
                }

                sumSquared += error;
            }
        }

        GeometricShapeKind kind = vertices.Length == 4 ? GeometricShapeKind.Rectangle : GeometricShapeKind.Triangle;
        return Accept(kind, vertices, Math.Sqrt(sumSquared / (loop.Length - 1)));
    }

    private static Point[] FitRectangle(Point[] corners, double winding)
    {
        Point horizontal = (corners[1] - corners[0]) + (corners[2] - corners[3]);
        Point vertical = (corners[2] - corners[1]) + (corners[3] - corners[0]);
        Point direction = horizontal - (vertical.Perpendicular * winding);
        Point xAxis = SnapAxis(direction / direction.Length);
        Point yAxis = xAxis.Perpendicular * winding;

        double minX = ((corners[0] + corners[3]) / 2).Dot(xAxis);
        double maxX = ((corners[1] + corners[2]) / 2).Dot(xAxis);
        double minY = ((corners[0] + corners[1]) / 2).Dot(yAxis);
        double maxY = ((corners[2] + corners[3]) / 2).Dot(yAxis);
        return [(xAxis * minX) + (yAxis * minY), (xAxis * maxX) + (yAxis * minY),
            (xAxis * maxX) + (yAxis * maxY), (xAxis * minX) + (yAxis * maxY)];
    }

    private static int FarthestIndex(Point[] points, Point origin)
    {
        int farthest = 0;
        double maxDistance = 0;
        for (int i = 0; i < points.Length; i++)
        {
            Point delta = points[i] - origin;
            double distance = delta.Dot(delta);
            if (distance > maxDistance)
            {
                farthest = i;
                maxDistance = distance;
            }
        }

        return farthest;
    }

    private static Point[] ContourArc(Point[] contour, int start, int end) => start <= end
        ? contour[start..(end + 1)]
        : [.. contour[start..], .. contour[..(end + 1)]];

    private static Point[] ResampleLoop(Point[] contour)
    {
        var cumulative = new double[contour.Length + 1];
        for (int i = 1; i < cumulative.Length; i++)
        {
            cumulative[i] = cumulative[i - 1] + (contour[i % contour.Length] - contour[i - 1]).Length;
        }

        var samples = new Point[EllipseSampleCount];
        int end = 1;
        for (int i = 0; i < samples.Length; i++)
        {
            double distance = (cumulative[^1] / samples.Length) * i;
            while (cumulative[end] <= distance)
            {
                end++;
            }

            double fraction = (distance - cumulative[end - 1]) / (cumulative[end] - cumulative[end - 1]);
            Point start = contour[end - 1];
            samples[i] = start + ((contour[end % contour.Length] - start) * fraction);
        }

        return samples;
    }

    private static Candidate? FitEllipse(Point[] samples)
    {
        var origin = new Point(samples.Average(p => p.X), samples.Average(p => p.Y));
        // Ajuste algébrico de ax² + 2bxy + cy² + dx + ey = 1 em torno do centro dos pontos.
        Span<double> equations = stackalloc double[5 * 6];
        equations.Clear();
        Span<double> terms = stackalloc double[5];
        foreach (Point sample in samples)
        {
            Point p = sample - origin;
            terms[0] = p.X * p.X;
            terms[1] = 2 * p.X * p.Y;
            terms[2] = p.Y * p.Y;
            terms[3] = p.X;
            terms[4] = p.Y;
            for (int row = 0; row < terms.Length; row++)
            {
                for (int col = 0; col < terms.Length; col++)
                {
                    equations[(row * 6) + col] += terms[row] * terms[col];
                }

                equations[(row * 6) + 5] += terms[row];
            }
        }

        if (!SolveEllipseEquations(equations))
        {
            return null;
        }

        double a = equations[5];
        double b = equations[11];
        double c = equations[17];
        double d = equations[23];
        double e = equations[29];
        double determinant = (a * c) - (b * b);
        if (a <= 0 || determinant <= 0)
        {
            return null;
        }

        var offset = new Point(((b * e) - (c * d)) / (2 * determinant), ((b * d) - (a * e)) / (2 * determinant));
        double level = 1 - (new Point(d, e).Dot(offset) / 2);
        double largerEigenvalue = (a + c + double.Hypot(a - c, 2 * b)) / 2;
        double majorRadius = Math.Sqrt(level / (determinant / largerEigenvalue));
        double minorRadius = Math.Sqrt(level / largerEigenvalue);
        if (!(minorRadius >= 0.06 && majorRadius <= 0.85))
        {
            return null;
        }

        double angle = Math.Atan2(-2 * b, c - a) / 2;
        var majorAxis = new Point(Math.Cos(angle), Math.Sin(angle));
        Point center = origin + offset;

        if (minorRadius >= 0.90 * majorRadius)
        {
            majorRadius = minorRadius = (majorRadius + minorRadius) / 2;
            majorAxis = new Point(1, 0);
        }

        Point major = majorAxis * majorRadius;
        Point minor = majorAxis.Perpendicular * minorRadius;
        double error = EllipseError(samples, center, major, minor);
        return Accept(GeometricShapeKind.Ellipse, [center, center + major, center + minor], error);
    }

    // Eliminação de Gauss–Jordan com pivoteamento parcial sobre a matriz aumentada 5 × 6.
    private static bool SolveEllipseEquations(Span<double> equations)
    {
        for (int col = 0; col < 5; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < 5; row++)
            {
                if (Math.Abs(equations[(row * 6) + col]) > Math.Abs(equations[(pivot * 6) + col]))
                {
                    pivot = row;
                }
            }

            double divisor = equations[(pivot * 6) + col];
            if (Math.Abs(divisor) < 1e-10)
            {
                return false;
            }

            for (int i = col; i < 6; i++)
            {
                (equations[(pivot * 6) + i], equations[(col * 6) + i]) =
                    (equations[(col * 6) + i], equations[(pivot * 6) + i]);
                equations[(col * 6) + i] /= divisor;
            }

            for (int row = 0; row < 5; row++)
            {
                if (row == col)
                {
                    continue;
                }

                double factor = equations[(row * 6) + col];
                for (int i = col; i < 6; i++)
                {
                    equations[(row * 6) + i] -= factor * equations[(col * 6) + i];
                }
            }
        }

        return true;
    }

    private static double EllipseError(Point[] samples, Point center, Point major, Point minor)
    {
        double majorSquared = major.Dot(major);
        double minorSquared = minor.Dot(minor);
        var unitLoop = new Point[samples.Length];
        double sumSquared = 0;
        double sumRelativeSquared = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            Point delta = samples[i] - center;
            var unit = new Point(delta.Dot(major) / majorSquared, delta.Dot(minor) / minorSquared);
            double radius = unit.Length;
            double relativeError = radius - 1;
            if (Math.Abs(relativeError) > 0.19)
            {
                return double.PositiveInfinity;
            }

            unitLoop[i] = unit;
            double error = relativeError * delta.Length / radius;
            sumSquared += error * error;
            sumRelativeSquared += relativeError * relativeError;
        }

        if (sumRelativeSquared > samples.Length * 0.073 * 0.073)
        {
            return double.PositiveInfinity;
        }

        // A elipse deve ser percorrida uma vez, sem retornos grandes pelo mesmo caminho.
        double turn = 0;
        double travel = 0;
        for (int i = 0; i < unitLoop.Length; i++)
        {
            Point current = unitLoop[i];
            Point next = unitLoop[(i + 1) % unitLoop.Length];
            double step = Math.Atan2(current.Cross(next), current.Dot(next));
            turn += step;
            travel += Math.Abs(step);

            // No círculo unitário, a mudança de direção entre duas cordas é metade do arco.
            // Compare cordas de vários pontos para detectar quinas sem reagir ao tremor local.
            const int offset = 4;
            Point before = unitLoop[(i + unitLoop.Length - offset) % unitLoop.Length];
            Point after = unitLoop[(i + offset) % unitLoop.Length];
            Point incoming = current - before;
            Point outgoing = after - current;
            double expectedTurn = Math.Abs(Math.Atan2(before.Cross(after), before.Dot(after))) / 2;
            double observedTurn = Math.Abs(Math.Atan2(incoming.Cross(outgoing), incoming.Dot(outgoing)));
            if (observedTurn > expectedTurn + (Math.PI / 6))
            {
                return double.PositiveInfinity;
            }
        }

        return Math.Abs(turn) >= 1.9 * Math.PI && travel <= 2.4 * Math.PI
            ? Math.Sqrt(sumSquared / samples.Length)
            : double.PositiveInfinity;
    }
}