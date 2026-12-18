using MGR.Core.Geometry;

namespace MGR.Recognition.SecondOpinion;

internal static class Ink2LatexFeatures
{
    internal const int Channels = 8;
    internal const int MaxPoints = 1600;
    private const double Step = 0.05;
    private const double MinimumScale = 1e-6;

    public static float[] Create(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        InkPoint[] points = [.. strokes.SelectMany(stroke => stroke)];
        if (points.Length == 0)
        {
            return [];
        }

        if (Array.Exists(points, point => !double.IsFinite(point.X) || !double.IsFinite(point.Y)))
        {
            throw new ArgumentException("As coordenadas dos traços precisam ser finitas.", nameof(strokes));
        }

        double[] x = [.. points.Select(point => point.X)];
        double[] y = [.. points.Select(point => point.Y)];
        Array.Sort(x);
        Array.Sort(y);
        double spanY = Percentile(y, 0.95) - Percentile(y, 0.05);
        double scale = spanY >= MinimumScale ? spanY : Math.Max(Percentile(x, 0.95) - Percentile(x, 0.05), MinimumScale);

        ResampledStroke[] resampled = [.. strokes.Where(stroke => stroke.Count != 0)
            .Select(stroke => new ResampledStroke(stroke, x[0], y[0], scale))];
        long total = resampled.Sum(stroke => stroke.Count);
        int count = (int)Math.Min(MaxPoints, total);
        var features = new float[count * Channels];
        int strokeIndex = 0;
        long offset = 0;
        double stride = total > MaxPoints ? (total - 1) / (double)(MaxPoints - 1) : 1;
        for (int i = 0; i < count; i++)
        {
            long index = i == count - 1 ? total - 1 : (long)Math.Floor((i * stride) + 0.5);
            while (index - offset >= resampled[strokeIndex].Count)
            {
                offset += resampled[strokeIndex++].Count;
            }

            resampled[strokeIndex].Write(index - offset, features.AsSpan(i * Channels, Channels));
        }

        return features;
    }

    private static double Percentile(double[] sorted, double fraction)
    {
        double index = (sorted.Length - 1) * fraction;
        int left = (int)index;
        double weight = index - left;
        double right = sorted[Math.Min(left + 1, sorted.Length - 1)];
        double difference = right - sorted[left];
        return weight < 0.5 ? sorted[left] + (difference * weight) : right - (difference * (1 - weight));
    }

    private readonly record struct PathPoint(double X, double Y, double Distance);

    private sealed class ResampledStroke
    {
        private readonly List<PathPoint> _path;
        private readonly double _meanX;
        private readonly double _meanY;

        public ResampledStroke(IReadOnlyList<InkPoint> stroke, double left, double top, double scale)
        {
            _path = new List<PathPoint>(stroke.Count) { new((stroke[0].X - left) / scale, (stroke[0].Y - top) / scale, 0) };
            for (int i = 1; i < stroke.Count; i++)
            {
                PathPoint last = _path[^1];
                double x = (stroke[i].X - left) / scale;
                double y = (stroke[i].Y - top) / scale;
                double dx = x - last.X;
                double dy = y - last.Y;
                double distance = last.Distance + Math.Sqrt((dx * dx) + (dy * dy));
                if (distance > last.Distance)
                {
                    _path.Add(new PathPoint(x, y, distance));
                }
            }

            if (_path[^1].Distance < Step)
            {
                Count = 1;
                (_meanX, _meanY) = (_path[0].X, _path[0].Y);
                return;
            }

            Count = checked(GridCount(_path[^1].Distance) + 1);
            (_meanX, _meanY) = Mean();
        }

        public long Count { get; }

        public void Write(long index, Span<float> row)
        {
            PathPoint point = At(index);
            bool isLast = index == Count - 1;
            PathPoint next = isLast ? point : At(index + 1);
            row[0] = (float)point.X;
            row[1] = (float)point.Y;
            row[2] = (float)(next.X - point.X);
            row[3] = (float)(next.Y - point.Y);
            row[4] = index == 0 ? 1 : 0;
            row[5] = isLast ? 1 : 0;
            row[6] = (float)(_meanX - point.X);
            row[7] = (float)(_meanY - point.Y);
        }

        private (double X, double Y) Mean()
        {
            // Em cada segmento a interpolação é linear. O ponto médio da grade nesse trecho
            // dá a contribuição à média sem alocar todos os pontos antes de aplicar o limite.
            double x = _path[^1].X / Count;
            double y = _path[^1].Y / Count;
            long first = 0;
            for (int i = 1; i < _path.Count; i++)
            {
                long end = GridCount(_path[i].Distance);
                if (end > first)
                {
                    double midpoint = (first + ((end - first - 1) / 2.0)) * Step;
                    PathPoint middle = Interpolate(_path[i - 1], _path[i], midpoint);
                    double weight = (end - first) / (double)Count;
                    x += middle.X * weight;
                    y += middle.Y * weight;
                }

                first = end;
            }

            return (x, y);
        }

        private PathPoint At(long index)
        {
            if (index == 0)
            {
                return _path[0];
            }

            if (index == Count - 1)
            {
                return _path[^1];
            }

            double distance = index * Step;
            int left = 0;
            int right = _path.Count - 1;
            while (right - left > 1)
            {
                int mid = left + ((right - left) / 2);
                if (_path[mid].Distance <= distance)
                {
                    left = mid;
                }
                else
                {
                    right = mid;
                }
            }

            return Interpolate(_path[left], _path[right], distance);
        }

        private static long GridCount(double distance) => checked((long)Math.Ceiling(distance / Step));

        private static PathPoint Interpolate(PathPoint from, PathPoint to, double distance)
        {
            double t = (distance - from.Distance) / (to.Distance - from.Distance);
            return new PathPoint(from.X + (t * (to.X - from.X)), from.Y + (t * (to.Y - from.Y)), distance);
        }
    }
}