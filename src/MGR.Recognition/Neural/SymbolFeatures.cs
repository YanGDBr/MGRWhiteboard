using MGR.Core.Geometry;

namespace MGR.Recognition.Neural;

/// <summary>Pré-processamento de símbolos com o mesmo contrato de training/preprocess.py.</summary>
public static class SymbolFeatures
{
    public const int ImageSize = 48;
    public const int TrajectoryPoints = 64;
    public const int TrajectoryChannels = 5;
    public const int ExtraCount = 3;

    private const double ImageMargin = 4.0;
    private const double PenRadius = 1.25;
    private const double StampStep = 0.25;

    public static float[] Image(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        var output = new float[ImageSize * ImageSize];
        var (cleaned, bounds) = Prepare(strokes);
        WriteImage(cleaned, bounds, output);
        return output;
    }

    public static float[] Trajectory(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        var output = new float[TrajectoryPoints * TrajectoryChannels];
        var (cleaned, bounds) = Prepare(strokes);
        WriteTrajectory(cleaned, bounds, output);
        return output;
    }

    public static float[] Extras(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        var output = new float[ExtraCount];
        var (cleaned, bounds) = Prepare(strokes);
        WriteExtras(cleaned, bounds, output);
        return output;
    }

    // Cada destino é uma fatia ainda zerada do tensor do lote.
    internal static void Write(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, Span<float> image,
        Span<float> trajectory, Span<float> extras)
    {
        var (cleaned, bounds) = Prepare(strokes);
        WriteImage(cleaned, bounds, image);
        WriteTrajectory(cleaned, bounds, trajectory);
        WriteExtras(cleaned, bounds, extras);
    }

    private static (List<List<Point>> Strokes, SymbolBounds Bounds) Prepare(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        var cleaned = new List<List<Point>>(strokes.Count);
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;

        foreach (IReadOnlyList<InkPoint> stroke in strokes)
        {
            if (stroke.Count == 0)
            {
                continue;
            }

            var points = new List<Point>(stroke.Count);
            foreach (InkPoint point in stroke)
            {
                if (points.Count > 0 && points[^1].X == point.X && points[^1].Y == point.Y)
                {
                    continue;
                }

                points.Add(new Point(point.X, point.Y));
                // Em caso de empate, min/max do Python conservam o primeiro valor.
                left = point.X < left ? point.X : left;
                top = point.Y < top ? point.Y : top;
                right = point.X > right ? point.X : right;
                bottom = point.Y > bottom ? point.Y : bottom;
            }
            cleaned.Add(points);
        }

        return (cleaned, new SymbolBounds(left, top, right, bottom));
    }

    private static void WriteImage(List<List<Point>> strokes, SymbolBounds bounds, Span<float> image)
    {
        if (strokes.Count == 0)
        {
            return;
        }

        double extent = bounds.Extent;
        double scale = extent > 0 ? (ImageSize - (2 * ImageMargin)) / extent : 1.0;
        double ox = ((ImageSize - (bounds.Width * scale)) / 2.0) - (bounds.Left * scale);
        double oy = ((ImageSize - (bounds.Height * scale)) / 2.0) - (bounds.Top * scale);

        foreach (List<Point> stroke in strokes)
        {
            Point previous = new((stroke[0].X * scale) + ox, (stroke[0].Y * scale) + oy);
            Stamp(previous.X, previous.Y, image);
            for (int i = 1; i < stroke.Count; i++)
            {
                Point next = new((stroke[i].X * scale) + ox, (stroke[i].Y * scale) + oy);
                double length = Distance(previous, next);
                int steps = Math.Max(1, (int)Math.Ceiling(length / StampStep));
                for (int k = 1; k <= steps; k++)
                {
                    double t = (double)k / steps;
                    Stamp(previous.X + ((next.X - previous.X) * t), previous.Y + ((next.Y - previous.Y) * t), image);
                }
                previous = next;
            }
        }
    }

    private static void Stamp(double cx, double cy, Span<float> image)
    {
        int x0 = Math.Max(0, (int)Math.Floor(cx - PenRadius));
        int x1 = Math.Min(ImageSize - 1, (int)Math.Ceiling(cx + PenRadius));
        int y0 = Math.Max(0, (int)Math.Floor(cy - PenRadius));
        int y1 = Math.Min(ImageSize - 1, (int)Math.Ceiling(cy + PenRadius));
        for (int py = y0; py <= y1; py++)
        {
            for (int px = x0; px <= x1; px++)
            {
                double dx = (px + 0.5) - cx;
                double dy = (py + 0.5) - cy;
                if ((dx * dx) + (dy * dy) <= PenRadius * PenRadius)
                {
                    image[(py * ImageSize) + px] = 1.0f;
                }
            }
        }
    }

    private static void WriteTrajectory(List<List<Point>> strokes, SymbolBounds bounds, Span<float> trajectory)
    {
        if (strokes.Count == 0)
        {
            return;
        }

        double extent = bounds.Extent > 0 ? bounds.Extent : 1.0;
        double cx = (bounds.Left + bounds.Right) / 2.0;
        double cy = (bounds.Top + bounds.Bottom) / 2.0;

        // A caixa considera todos os traços, mesmo quando apenas os 64 primeiros cabem na trajetória.
        int count = Math.Min(strokes.Count, TrajectoryPoints);
        var lengths = new double[count];
        var totalLength = new CompensatedSum();
        for (int i = 0; i < count; i++)
        {
            var length = new CompensatedSum();
            AddSegments(strokes[i], ref length);
            lengths[i] = length.Value;
            totalLength.Add(lengths[i]);
        }

        double total = totalLength.Value;
        int remaining = TrajectoryPoints - count;
        var allocations = new int[count];
        int leftover = TrajectoryPoints;
        for (int i = 0; i < count; i++)
        {
            allocations[i] = 1 + (total > 0 ? (int)Math.Floor((remaining * lengths[i]) / total) : 0);
            leftover -= allocations[i];
        }

        if (leftover > 0)
        {
            int[] order = [.. Enumerable.Range(0, count).OrderByDescending(i => lengths[i]).ThenBy(i => i)];
            for (int k = 0; k < leftover; k++)
            {
                allocations[order[k % count]]++;
            }
        }

        int offset = 0;
        Point previous = default;
        for (int i = 0; i < count; i++)
        {
            int samples = allocations[i];
            for (int k = 0; k < samples; k++)
            {
                double target = samples > 1 ? (lengths[i] * k) / (samples - 1) : 0.0;
                Point point = PointAt(strokes[i], target);
                double nx = (point.X - cx) / extent;
                double ny = (point.Y - cy) / extent;
                trajectory[offset] = (float)nx;
                trajectory[offset + 1] = (float)ny;
                trajectory[offset + 2] = offset == 0 ? 0.0f : (float)(nx - previous.X);
                trajectory[offset + 3] = offset == 0 ? 0.0f : (float)(ny - previous.Y);
                trajectory[offset + 4] = k == 0 ? 1.0f : 0.0f;
                previous = new Point(nx, ny);
                offset += TrajectoryChannels;
            }
        }
    }

    private static Point PointAt(List<Point> stroke, double distance)
    {
        if (stroke.Count == 1 || distance <= 0)
        {
            return stroke[0];
        }

        double walked = 0.0;
        for (int i = 1; i < stroke.Count; i++)
        {
            Point a = stroke[i - 1];
            Point b = stroke[i];
            double segment = Distance(a, b);
            if (segment > 0 && walked + segment >= distance)
            {
                double t = (distance - walked) / segment;
                return new Point(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
            }
            walked += segment;
        }
        return stroke[^1];
    }

    private static void WriteExtras(List<List<Point>> strokes, SymbolBounds bounds, Span<float> extras)
    {
        if (strokes.Count == 0)
        {
            return;
        }

        double extent = bounds.Extent > 0 ? bounds.Extent : 1.0;
        var length = new CompensatedSum();
        foreach (List<Point> stroke in strokes)
        {
            AddSegments(stroke, ref length);
        }

        double sides = bounds.Width + bounds.Height;
        double aspect = sides > 0 ? bounds.Height / sides : 0.5;
        extras[0] = (float)aspect;
        extras[1] = (float)Math.Min(1.0, strokes.Count / 4.0);
        extras[2] = (float)Math.Min(1.0, length.Value / extent / 10.0);
    }

    private static void AddSegments(List<Point> stroke, ref CompensatedSum total)
    {
        for (int i = 1; i < stroke.Count; i++)
        {
            total.Add(Distance(stroke[i - 1], stroke[i]));
        }
    }

    private static double Distance(Point a, Point b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private readonly record struct Point(double X, double Y);

    private readonly record struct SymbolBounds(double Left, double Top, double Right, double Bottom)
    {
        public double Width => Right - Left;
        public double Height => Bottom - Top;
        public double Extent => Math.Max(Width, Height);
    }

    // sum() do CPython 3.12+ usa a soma compensada de Neumaier para floats.
    private struct CompensatedSum
    {
        private double _sum;
        private double _correction;

        public readonly double Value => _correction != 0 && double.IsFinite(_correction) ? _sum + _correction : _sum;

        public void Add(double value)
        {
            double next = _sum + value;
            _correction += Math.Abs(_sum) >= Math.Abs(value) ? (_sum - next) + value : (value - next) + _sum;
            _sum = next;
        }
    }
}