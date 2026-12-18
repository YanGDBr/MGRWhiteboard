using System.Reflection;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using Microsoft.ML.OnnxRuntime;

namespace MGR.Recognition.Layout;

/// <summary>
/// Modelo de grupo: diz se um conjunto de traços é um símbolo completo, só um pedaço, ou tem traços de mais de um
/// símbolo. Vê o desenho do grupo e o que há em volta (três imagens pequenas: os traços do grupo, os outros, e os
/// feitos logo antes e logo depois) e medidas proporcionais ao tamanho da escrita, então não depende do zoom.
/// Treinado em <c>training/group_model.py</c>; as medidas aqui e lá precisam ser idênticas.
/// </summary>
public sealed class GroupModel : IDisposable
{
    internal const int Size = 32;
    internal const int Channels = 3;
    internal const int Scalars = 9;
    private const int MaxBatch = 512;
    private const string Resource = "MGR.Recognition.group-model.onnx";

    private static readonly Lazy<GroupModel?> s_bundled = new(LoadBundled);
    private readonly InferenceSession _session;

    public GroupModel(byte[] model)
    {
        ArgumentNullException.ThrowIfNull(model);
        using var options = new SessionOptions { IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount, 1, 4) };
        _session = new InferenceSession(model, options);
    }

    /// <summary>O modelo que acompanha o app, ou nulo se o recurso não existir.</summary>
    public static GroupModel? Default => s_bundled.Value;

    public void Dispose() => _session.Dispose();

    /// <summary>Para cada grupo, −log da chance de ser um símbolo completo.</summary>
    internal double[] Costs(GroupRegion region, IReadOnlyList<int[]> groups)
    {
        var costs = new double[groups.Count];
        for (int start = 0; start < groups.Count; start += MaxBatch)
        {
            int count = Math.Min(MaxBatch, groups.Count - start);
            var images = new float[count * Channels * Size * Size];
            var scalars = new float[count * Scalars];
            int offset = start;
            Parallel.For(0, count, i => region.Write(groups[offset + i],
                images.AsSpan(i * Channels * Size * Size, Channels * Size * Size), scalars.AsSpan(i * Scalars, Scalars)));
            var logits = new float[count * 3];
            using OrtValue image = OrtValue.CreateTensorValueFromMemory(images, [count, Channels, Size, Size]);
            using OrtValue scalar = OrtValue.CreateTensorValueFromMemory(scalars, [count, Scalars]);
            using OrtValue output = OrtValue.CreateTensorValueFromMemory(logits, [count, 3]);
            using var run = new RunOptions();
            _session.Run(run, ["image", "scalars"], [image, scalar], ["logits"], [output]);
            for (int i = 0; i < count; i++)
            {
                double a = logits[3 * i], b = logits[(3 * i) + 1], c = logits[(3 * i) + 2];
                double max = Math.Max(a, Math.Max(b, c));
                costs[start + i] = max + Math.Log(Math.Exp(a - max) + Math.Exp(b - max) + Math.Exp(c - max)) - a;
            }
        }

        return costs;
    }

    private static GroupModel? LoadBundled()
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource);
        if (stream is null)
        {
            return null;
        }

        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return new GroupModel(bytes.ToArray());
    }
}

/// <summary>Traços de uma região com as medidas que o <see cref="GroupModel"/> usa.</summary>
internal sealed class GroupRegion
{
    private const double Reach = 0.6;
    private const int Nearest = 6;

    private readonly Bounds[] _box;
    private readonly double[] _size;
    private readonly (double X, double Y)[][] _ink;
    private readonly int[] _rank;
    private readonly int[] _order;
    private readonly double[,] _gap;
    private readonly double _unit;

    public GroupRegion(IReadOnlyList<Stroke> strokes)
    {
        int n = strokes.Count;
        _box = [.. strokes.Select(s => s.Bounds)];
        _size = [.. _box.Select(b => Math.Max(Math.Max(b.Width, b.Height), 1e-6))];
        _unit = Math.Max(Median(_size), 1e-6);
        _ink = [.. strokes.Select(s => Resample(s, _unit / 24))];
        _order = [.. Enumerable.Range(0, n).OrderBy(i => strokes[i].StartTimeMs)];
        _rank = new int[n];
        for (int i = 0; i < n; i++)
        {
            _rank[_order[i]] = i;
        }

        (double X, double Y)[][] coarse = [.. _ink.Select(p => p.Length > 4 ? p.Where((_, i) => i % 2 == 0).ToArray() : p)];
        _gap = new double[n, n];
        for (int a = 0; a < n; a++)
        {
            _gap[a, a] = double.PositiveInfinity;
            for (int b = a + 1; b < n; b++)
            {
                double far = _box[a].DistanceTo(_box[b]);
                if (far <= 1.2 * Math.Max(Math.Max(_size[a], _size[b]), _unit))
                {
                    far = Distance(coarse[a], coarse[b]);
                }

                _gap[a, b] = _gap[b, a] = far;
            }
        }

        Neighbors = [.. Enumerable.Range(0, n).Select(_ => new HashSet<int>())];
        for (int a = 0; a < n; a++)
        {
            foreach (int b in Enumerable.Range(0, n).Where(b => b != a && _gap[a, b] <= Reach * Math.Max(Math.Max(_size[a], _size[b]), _unit))
                .OrderBy(b => _gap[a, b]).Take(Nearest))
            {
                Neighbors[a].Add(b);
                Neighbors[b].Add(a);
            }
        }
    }

    /// <summary>Traços que podem ser do mesmo símbolo de cada um.</summary>
    public HashSet<int>[] Neighbors { get; }

    public void Write(int[] group, Span<float> image, Span<float> scalars)
    {
        Bounds box = group.Aggregate(Bounds.Empty, (b, i) => b.Union(_box[i]));
        double size = Math.Max(Math.Max(box.Width, box.Height), 1e-6);
        double side = (1.3 * Math.Max(size, 0.5 * _unit)) + (0.6 * _unit);
        double left = box.CenterX - (side / 2), top = box.CenterY - (side / 2);
        int firstRank = group.Min(i => _rank[i]), lastRank = group.Max(i => _rank[i]);
        int before = firstRank > 0 ? _order[firstRank - 1] : -1, after = lastRank + 1 < _order.Length ? _order[lastRank + 1] : -1;
        const int area = GroupModel.Size * GroupModel.Size;
        double outer = double.PositiveInfinity;
        for (int i = 0; i < _box.Length; i++)
        {
            bool inside = Array.IndexOf(group, i) >= 0;
            if (!inside)
            {
                foreach (int g in group)
                {
                    outer = Math.Min(outer, _gap[g, i]);
                }
            }

            Bounds b = _box[i];
            if (b.Left > left + side || b.Right < left || b.Top > top + side || b.Bottom < top)
            {
                continue;
            }

            Splat(_ink[i], left, top, GroupModel.Size / side, image.Slice(inside ? 0 : area, area));
            if (i == before || i == after)
            {
                Splat(_ink[i], left, top, GroupModel.Size / side, image.Slice(2 * area, area));
            }
        }

        outer = double.IsPositiveInfinity(outer) ? 4 * _unit : outer;
        double inner = group.Length < 2 ? 0 : group.Max(a => group.Where(b => b != a).Min(b => _gap[a, b]));
        double middle = group.Average(i => _rank[i]);
        double local = Median([.. Enumerable.Range(0, _rank.Length).OrderBy(i => Math.Abs(_rank[i] - middle)).Take(7).Select(i => _size[i])]);
        ReadOnlySpan<double> values =
        [
            group.Length / 4.0, Math.Log(size / _unit), Math.Log(size / local), Math.Min(box.Width / size, 1), Math.Min(box.Height / size, 1),
            Math.Min(inner / _unit, 2), Math.Min(outer / _unit, 2), Math.Min(inner / (inner + outer + (0.02 * _unit)), 1),
            Math.Min(lastRank - firstRank + 1 - group.Length, 4) / 4.0,
        ];
        for (int i = 0; i < values.Length; i++)
        {
            scalars[i] = (float)Math.Clamp(values[i], -3, 3);
        }
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values.Order()];
        int half = sorted.Length / 2;
        return sorted.Length == 0 ? 0 : sorted.Length % 2 == 1 ? sorted[half] : (sorted[half - 1] + sorted[half]) / 2;
    }

    /// <summary>Pontos igualmente espaçados ao longo do traço.</summary>
    private static (double X, double Y)[] Resample(Stroke stroke, double step)
    {
        var p = stroke.Points;
        var along = new double[p.Length];
        for (int i = 1; i < p.Length; i++)
        {
            along[i] = along[i - 1] + Math.Sqrt(((p[i].X - p[i - 1].X) * (p[i].X - p[i - 1].X)) + ((p[i].Y - p[i - 1].Y) * (p[i].Y - p[i - 1].Y)));
        }

        if (along[^1] <= 0)
        {
            return [(p[0].X, p[0].Y)];
        }

        int count = Math.Max(2, (int)Math.Ceiling(along[^1] / step) + 1);
        var points = new (double X, double Y)[count];
        int at = 1;
        for (int k = 0; k < count; k++)
        {
            double t = along[^1] * k / (count - 1);
            while (at < p.Length - 1 && along[at] < t)
            {
                at++;
            }

            double length = along[at] - along[at - 1], f = length <= 0 ? 0 : Math.Clamp((t - along[at - 1]) / length, 0, 1);
            points[k] = (p[at - 1].X + (f * (p[at].X - p[at - 1].X)), p[at - 1].Y + (f * (p[at].Y - p[at - 1].Y)));
        }

        return points;
    }

    /// <summary>Desenha os pontos com interpolação bilinear; cada pixel guarda a tinta mais forte.</summary>
    private static void Splat((double X, double Y)[] ink, double left, double top, double scale, Span<float> image)
    {
        foreach ((double px, double py) in ink)
        {
            double x = ((px - left) * scale) - 0.5, y = ((py - top) * scale) - 0.5;
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            double fx = x - ix, fy = y - iy;
            Put(image, ix, iy, (1 - fx) * (1 - fy));
            Put(image, ix + 1, iy, fx * (1 - fy));
            Put(image, ix, iy + 1, (1 - fx) * fy);
            Put(image, ix + 1, iy + 1, fx * fy);
        }

        static void Put(Span<float> image, int x, int y, double value)
        {
            if (x is >= 0 and < GroupModel.Size && y is >= 0 and < GroupModel.Size)
            {
                ref float pixel = ref image[(y * GroupModel.Size) + x];
                pixel = Math.Max(pixel, (float)value);
            }
        }
    }

    private static double Distance((double X, double Y)[] p, (double X, double Y)[] q)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < Math.Max(1, p.Length - 1); i++)
        {
            var a = p[i];
            var b = p[Math.Min(i + 1, p.Length - 1)];
            for (int j = 0; j < Math.Max(1, q.Length - 1); j++)
            {
                var c = q[j];
                var d = q[Math.Min(j + 1, q.Length - 1)];
                if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0)
                {
                    return 0;
                }

                best = Math.Min(best, Math.Min(Math.Min(ToSegment(a, c, d), ToSegment(b, c, d)), Math.Min(ToSegment(c, a, b), ToSegment(d, a, b))));
            }
        }

        return Math.Sqrt(best);

        static double Side((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) =>
            ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));

        static double ToSegment((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, length = (dx * dx) + (dy * dy);
            double t = length <= 1e-12 ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length, 0, 1);
            double x = p.X - a.X - (t * dx), y = p.Y - a.Y - (t * dy);
            return (x * x) + (y * y);
        }
    }
}
