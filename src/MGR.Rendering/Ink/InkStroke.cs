using MGR.Core.Geometry;

using Point = (double X, double Y);

namespace MGR.Rendering.Ink;

/// <summary>Calcula a aparência de um traço sem alterar os pontos capturados.</summary>
public static class InkStroke
{
    private static readonly InkShape Empty = new([], [], []);

    /// <summary>Gera as figuras preenchidas da tinta com a interpolação escolhida.</summary>
    public static InkShape Build(IReadOnlyList<InkPoint> points, double width, bool finished, InkLook look, double stabilizer,
        InkCurve curve = InkCurve.Automatic)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0 || !double.IsFinite(width) || width <= 0)
        {
            return Empty;
        }

        double streamline = Math.Clamp(stabilizer, 0, 0.95);
        switch (look)
        {
            case InkLook.SignaturePad:
            case InkLook.Atrament:
            case InkLook.GoogleInk:
            case InkLook.CatmullRom:
                return BuildNewInk(points, width, look, Math.Min(streamline, 0.9), curve);
            case InkLook.Calligraphy:
                IReadOnlyList<CenterlineSample> nibPath = CalligraphyPath(points, width, streamline, curve);
                return nibPath.Count > 1
                    ? new([], SweepNib(nibPath), [])
                    : new(StrokeOutline.Outline(points, DefaultOptions(width, finished, points[0].Pressure.HasValue)), [], []);
            default:
                StrokeOutlineOptions options = LegacyOptions(width, finished, look, streamline, points[0].Pressure.HasValue);
                if (curve == InkCurve.Automatic || look == InkLook.Exact)
                {
                    // O contorno do Exato arredonda as bordas, mas a trajetória tem segmentos retos.
                    return new(StrokeOutline.Outline(points, options), [], []);
                }

                IReadOnlyList<CenterlineSample> path = LegacyPath(points, options with { Last = true });
                return SweepRound(CenterlineCurves.Sample(path, curve, width));
        }
    }

    /// <summary>Calcula os quadriláteros da pena chanfrada com a trajetória padrão.</summary>
    public static IReadOnlyList<InkQuad> CalligraphyQuads(IReadOnlyList<InkPoint> points, double width, double stabilizer) =>
        SweepNib(CalligraphyPath(points, width, stabilizer, InkCurve.Automatic));

    /// <summary>Área com sinal de um polígono fechado.</summary>
    public static double SignedArea(IReadOnlyList<Point> polygon)
    {
        double sum = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            sum += EdgeArea(polygon[i], polygon[(i + 1) % polygon.Count]);
        }

        return sum / 2;
    }

    /// <summary>Opções padrão do contorno liso do perfect-freehand.</summary>
    public static StrokeOutlineOptions DefaultOptions(double width, bool finished, bool pen = false) => new()
    {
        Size = width,
        Thinning = pen ? 0.6 : 0.1,
        Last = finished,
    };

    private static StrokeOutlineOptions LegacyOptions(double width, bool finished, InkLook look, double streamline, bool pen)
    {
        StrokeOutlineOptions options = DefaultOptions(width, finished, pen) with { Streamline = streamline };
        return look switch
        {
            InkLook.Uniform => options with { Thinning = 0, SimulatePressure = false },
            InkLook.Exact => options with { Thinning = 0, SimulatePressure = false, Smoothing = 0, Streamline = 0 },
            InkLook.Brush => options with
            {
                Size = width * 1.3,
                Thinning = 0.65,
                Smoothing = 0.6,
                TaperStart = width * 2.5,
                TaperEnd = width * 3,
            },
            _ => options,
        };
    }

    private static InkShape BuildNewInk(IReadOnlyList<InkPoint> points, double width, InkLook look, double stabilizer, InkCurve curve)
    {
        List<CenterlineSample> input = InkEngines.PointerSamples(points, width);
        if (input.Count == 1)
        {
            return SweepRound(input);
        }

        IReadOnlyList<CenterlineSample> path = look switch
        {
            InkLook.SignaturePad => InkEngines.SignaturePad(input, width, stabilizer),
            InkLook.Atrament => InkEngines.Atrament(input, width, stabilizer),
            InkLook.GoogleInk => InkEngines.GoogleInk(input, width, stabilizer),
            _ => InkEngines.CatmullRom(input, width, stabilizer),
        };
        if (points[0].Pressure.HasValue)
        {
            // Cada motor filtra a posição de uma amostra por vez e pode repetir a ponta no fim.
            // Na mesa, o raio vem da pressão medida antes da interpolação da curva.
            path = [.. path.Select((p, i) => p with { Radius = input[Math.Min(i, input.Count - 1)].Radius })];
        }

        if (curve == InkCurve.Automatic)
        {
            curve = look switch
            {
                InkLook.SignaturePad => InkCurve.CubicBezier,
                InkLook.CatmullRom => InkCurve.CatmullRom,
                _ => InkCurve.Linear,
            };
        }

        return SweepRound(CenterlineCurves.Sample(path, curve, width, signatureWidth: look == InkLook.SignaturePad));
    }

    private static CenterlineSample[] LegacyPath(IReadOnlyList<InkPoint> input, StrokeOutlineOptions options)
    {
        var times = new List<double>(input.Count);
        IReadOnlyList<StrokePoint> path = StrokeOutline.Points(input, options, times);
        var result = new CenterlineSample[path.Count];
        if (path.Count == 1)
        {
            result[0] = new(path[0].X, path[0].Y, times[0], StrokeOutline.DotRadius(input[0], options));
            return result;
        }

        for (int i = 0; i < path.Count; i++)
        {
            StrokePoint point = path[i];
            double radius = StrokeOutline.GetRadius(point, options, path[^1].RunningLength);
            result[i] = new(point.X, point.Y, times[i], radius);
        }

        return result;
    }

    private static IReadOnlyList<CenterlineSample> CalligraphyPath(
        IReadOnlyList<InkPoint> input, double width, double stabilizer, InkCurve curve)
    {
        var options = new StrokeOutlineOptions { Size = width, Streamline = stabilizer, SimulatePressure = false,
            Thinning = input.Count > 0 && input[0].Pressure.HasValue ? 0.6 : 0 };
        return CenterlineCurves.Sample(LegacyPath(input, options), curve, width);
    }

    private static List<InkQuad> SweepNib(IReadOnlyList<CenterlineSample> path)
    {
        // Cada trecho varre a pena chanfrada a 40 graus. Mantém todos os quadriláteros com área positiva.
        double nx = 1.9 * Math.Cos(40 * Math.PI / 180), ny = -1.9 * Math.Sin(40 * Math.PI / 180);
        var quads = new List<InkQuad>(path.Count);
        for (int i = 1; i < path.Count; i++)
        {
            CenterlineSample a = path[i - 1], b = path[i];
            var quad = new InkQuad((a.X + (nx * a.Radius), a.Y + (ny * a.Radius)), (b.X + (nx * b.Radius), b.Y + (ny * b.Radius)),
                (b.X - (nx * b.Radius), b.Y - (ny * b.Radius)), (a.X - (nx * a.Radius), a.Y - (ny * a.Radius)));
            // Usa os vértices emitidos para manter o sentido mesmo quando o avanço é quase paralelo à pena.
            double area = EdgeArea(quad.A, quad.B) + EdgeArea(quad.B, quad.C) + EdgeArea(quad.C, quad.D) + EdgeArea(quad.D, quad.A);
            quads.Add(area < 0 ? new(quad.D, quad.C, quad.B, quad.A) : quad);
        }

        return quads;
    }

    private static double EdgeArea(Point a, Point b) => (a.X * b.Y) - (b.X * a.Y);

    private static InkShape SweepRound(IReadOnlyList<CenterlineSample> path)
    {
        // Trapézios e discos de mesma orientação preservam o preenchimento em voltas e cruzamentos.
        var quads = new List<InkQuad>(path.Count - 1);
        var disks = new InkDisk[path.Count];
        CenterlineSample a = path[0];
        disks[0] = new((a.X, a.Y), a.Radius);
        for (int i = 1; i < path.Count; i++)
        {
            CenterlineSample b = path[i];
            disks[i] = new((b.X, b.Y), b.Radius);
            double length = a.DistanceTo(b);
            if (length > 0)
            {
                double nx = (a.Y - b.Y) / length, ny = (b.X - a.X) / length;
                quads.Add(new(
                    (a.X - (nx * a.Radius), a.Y - (ny * a.Radius)), (b.X - (nx * b.Radius), b.Y - (ny * b.Radius)),
                    (b.X + (nx * b.Radius), b.Y + (ny * b.Radius)), (a.X + (nx * a.Radius), a.Y + (ny * a.Radius))));
            }

            a = b;
        }

        return new([], quads, disks);
    }
}
