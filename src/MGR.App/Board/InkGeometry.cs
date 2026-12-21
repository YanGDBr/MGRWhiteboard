using Avalonia;
using Avalonia.Media;

using MGR.Core.Geometry;
using MGR.Rendering.Ink;

namespace MGR.App.Board;

/// <summary>Converte o desenho do traço em geometria preenchida do Avalonia.</summary>
internal static class InkGeometry
{
    /// <summary>Contorno do traço com a largura da caneta. <paramref name="finished"/> falso enquanto a pessoa desenha.</summary>
    public static StreamGeometry Build(IReadOnlyList<InkPoint> points, double width, bool finished, Matrix? transform = null) =>
        Build(points, InkStroke.DefaultOptions(width, finished, points.Count > 0 && points[0].Pressure.HasValue), transform);

    /// <summary>Contorno com a tinta, o estabilizador e a técnica de curva escolhidos.</summary>
    public static StreamGeometry Build(IReadOnlyList<InkPoint> points, double width, bool finished, InkLook look, double stabilizer,
        InkCurve curve = InkCurve.Automatic)
    {
        InkShape shape = InkStroke.Build(points, width, finished, look, stabilizer, curve);
        var geometry = new StreamGeometry();
        if (shape.SmoothOutline.Count < 3 && shape.Quads.Count == 0 && shape.Disks.Count == 0)
        {
            return geometry;
        }

        using StreamGeometryContext g = geometry.Open();
        g.SetFillRule(FillRule.NonZero);
        if (shape.SmoothOutline.Count >= 3)
        {
            AddOutline(g, shape.SmoothOutline, Matrix.Identity);
        }

        foreach (InkQuad quad in shape.Quads)
        {
            g.BeginFigure(new Point(quad.A.X, quad.A.Y), true);
            g.LineTo(new Point(quad.B.X, quad.B.Y));
            g.LineTo(new Point(quad.C.X, quad.C.Y));
            g.LineTo(new Point(quad.D.X, quad.D.Y));
            g.EndFigure(true);
        }

        foreach (InkDisk disk in shape.Disks)
        {
            var size = new Size(disk.Radius, disk.Radius);
            var right = new Point(disk.Center.X + disk.Radius, disk.Center.Y);
            var left = new Point(disk.Center.X - disk.Radius, disk.Center.Y);
            g.BeginFigure(right, true);
            g.ArcTo(left, size, 0, false, SweepDirection.Clockwise);
            g.ArcTo(right, size, 0, false, SweepDirection.Clockwise);
            g.EndFigure(true);
        }

        return geometry;
    }

    internal static IReadOnlyList<(double X, double Y)[]> CalligraphyQuads(IReadOnlyList<InkPoint> points, double width, double stabilizer) =>
        InkStroke.CalligraphyQuads(points, width, stabilizer).Select(quad => new[] { quad.A, quad.B, quad.C, quad.D }).ToArray();

    internal static double SignedArea(IReadOnlyList<(double X, double Y)> polygon) => InkStroke.SignedArea(polygon);

    /// <summary>Contorno com opções próprias (a escrita à mão caprichada usa pontas afinadas e mais variação de pressão).</summary>
    public static StreamGeometry Build(IReadOnlyList<InkPoint> points, StrokeOutlineOptions options, Matrix? transform = null)
    {
        IReadOnlyList<(double X, double Y)> outline = StrokeOutline.Outline(points, options);
        var geometry = new StreamGeometry();
        if (outline.Count < 3)
        {
            return geometry;
        }

        using StreamGeometryContext g = geometry.Open();

        // A parte sobreposta fica preenchida quando o contorno se cruza.
        g.SetFillRule(FillRule.NonZero);
        AddOutline(g, outline, transform ?? Matrix.Identity);
        return geometry;
    }

    /// <summary>Marca-texto: largura constante (sem pressão) e pontas redondas.</summary>
    public static StrokeOutlineOptions HighlighterOptions(double width, bool finished) => new()
    {
        Size = width,
        Thinning = 0,
        Smoothing = 0.5,
        Streamline = 0.5,
        SimulatePressure = false,
        Last = finished,
    };

    private static void AddOutline(StreamGeometryContext g, IReadOnlyList<(double X, double Y)> outline, Matrix transform)
    {
        Point At(int i) => transform.Transform(new Point(outline[i % outline.Count].X, outline[i % outline.Count].Y));
        Point Mid(int i) => (At(i) + At(i + 1)) / 2;

        // Curvas quadráticas com os vértices no controle e os pontos médios na passagem.
        g.BeginFigure(Mid(0), true);
        for (int i = 1; i <= outline.Count; i++)
        {
            g.QuadraticBezierTo(At(i), Mid(i));
        }

        g.EndFigure(true);
    }
}
