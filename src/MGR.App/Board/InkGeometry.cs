using Avalonia;
using Avalonia.Media;

using MGR.Core.Geometry;
using MGR.Rendering.Ink;

namespace MGR.App.Board;

/// <summary>
/// Desenho do traço à mão: em vez de uma polilinha com caneta de largura fixa (que mostra o tremor do
/// mouse e quinas entre os pontos), o traço vira um contorno liso e preenchido, calculado pelo
/// <see cref="StrokeOutline"/> (algoritmo do perfect-freehand, o mesmo do Excalidraw). Só a aparência
/// muda: os pontos guardados no documento, usados pelo reconhecimento, continuam os originais.
/// </summary>
internal static class InkGeometry
{
    /// <summary>Contorno do traço com a largura da caneta. <paramref name="finished"/> falso enquanto a pessoa desenha.</summary>
    public static StreamGeometry Build(IReadOnlyList<InkPoint> points, double width, bool finished, Matrix? transform = null) =>
        Build(points, Options(width, finished), transform);

    /// <summary>
    /// Contorno no estilo de traço escolhido. <paramref name="stabilizer"/> (0 a 0,95) segura o tremor do
    /// mouse: quanto maior, mais liso o traço (e mais ele atrasa atrás do mouse enquanto se desenha).
    /// </summary>
    public static StreamGeometry Build(IReadOnlyList<InkPoint> points, double width, bool finished, InkLook look, double stabilizer)
    {
        double streamline = Math.Clamp(stabilizer, 0, 0.95);
        return look switch
        {
            InkLook.Uniform => Build(points, Options(width, finished) with { Thinning = 0, SimulatePressure = false, Streamline = streamline }),
            InkLook.Exact => Build(points, Options(width, finished) with { Thinning = 0, SimulatePressure = false, Smoothing = 0, Streamline = 0 }),
            InkLook.Brush => Build(points, Options(width * 1.3, finished) with
            {
                Thinning = 0.65,
                Smoothing = 0.6,
                Streamline = streamline,
                TaperStart = width * 2.5,
                TaperEnd = width * 3,
            }),
            InkLook.Calligraphy when points.Count > 1 => Quads(CalligraphyQuads(points, width, streamline)),
            _ => Build(points, Options(width, finished) with { Streamline = streamline }),
        };
    }

    /// <summary>
    /// Pena chanfrada a 40°: o traço é a área varrida pelo bico, então sai fino andando na direção do bico e
    /// grosso andando de través, como uma caneta de caligrafia. Cada trecho vira um quadrilátero, todos no
    /// mesmo sentido, para as voltas que cruzam o traço não abrirem buracos.
    /// </summary>
    internal static IReadOnlyList<(double X, double Y)[]> CalligraphyQuads(IReadOnlyList<InkPoint> points, double width, double stabilizer)
    {
        IReadOnlyList<StrokePoint> path = StrokeOutline.Points(points, new StrokeOutlineOptions
        {
            Size = width,
            Streamline = stabilizer,
            SimulatePressure = false,
        });
        double half = width * 0.95;
        double nx = half * Math.Cos(40 * Math.PI / 180), ny = -half * Math.Sin(40 * Math.PI / 180);
        var quads = new List<(double X, double Y)[]>(path.Count);
        for (int i = 1; i < path.Count; i++)
        {
            StrokePoint a = path[i - 1], b = path[i];
            (double X, double Y)[] quad = [(a.X + nx, a.Y + ny), (b.X + nx, b.Y + ny), (b.X - nx, b.Y - ny), (a.X - nx, a.Y - ny)];
            if (SignedArea(quad) < 0)
            {
                Array.Reverse(quad);
            }

            quads.Add(quad);
        }

        return quads;
    }

    internal static double SignedArea(IReadOnlyList<(double X, double Y)> polygon)
    {
        double sum = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            (double x1, double y1) = polygon[i];
            (double x2, double y2) = polygon[(i + 1) % polygon.Count];
            sum += (x1 * y2) - (x2 * y1);
        }

        return sum / 2;
    }

    /// <summary>Quadriláteros preenchidos juntos (regra não nula: onde se sobrepõem, continua pintado).</summary>
    private static StreamGeometry Quads(IReadOnlyList<(double X, double Y)[]> quads)
    {
        var geometry = new StreamGeometry();
        using StreamGeometryContext g = geometry.Open();
        g.SetFillRule(FillRule.NonZero);
        foreach ((double X, double Y)[] quad in quads)
        {
            g.BeginFigure(new Point(quad[0].X, quad[0].Y), true);
            for (int i = 1; i < quad.Length; i++)
            {
                g.LineTo(new Point(quad[i].X, quad[i].Y));
            }

            g.EndFigure(true);
        }

        return geometry;
    }

    /// <summary>Contorno com opções próprias (a escrita à mão caprichada usa pontas afinadas e mais variação de pressão).</summary>
    public static StreamGeometry Build(IReadOnlyList<InkPoint> points, StrokeOutlineOptions options, Matrix? transform = null)
    {
        IReadOnlyList<(double X, double Y)> outline = StrokeOutline.Outline(points, options);
        var geometry = new StreamGeometry();
        if (outline.Count < 3)
        {
            return geometry;
        }

        Matrix m = transform ?? Matrix.Identity;
        Point At(int i) => m.Transform(new Point(outline[i % outline.Count].X, outline[i % outline.Count].Y));
        Point Mid(int i) => (At(i) + At(i + 1)) / 2;

        // Curvas quadráticas com os pontos do contorno como controle e os pontos médios como passagem:
        // o contorno fica liso, sem quinas, e fecha onde começou.
        using StreamGeometryContext g = geometry.Open();

        // O contorno se cruza quando o traço passa de novo por onde já passou (ir e voltar sem soltar,
        // fechar um laço). Com a regra par-ímpar, padrão do StreamGeometry, a parte sobreposta vira
        // buraco e parece apagada; com a regra não nula ela continua pintada (como no SVG do Excalidraw).
        g.SetFillRule(FillRule.NonZero);
        g.BeginFigure(Mid(0), true);
        for (int i = 1; i <= outline.Count; i++)
        {
            g.QuadraticBezierTo(At(i), Mid(i));
        }

        g.EndFigure(true);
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

    /// <summary>
    /// Traço de largura quase constante (afinamento leve pela velocidade), trajetória e contorno
    /// suavizados e pontas redondas, parecido com AFFiNE e Excalidraw.
    /// </summary>
    private static StrokeOutlineOptions Options(double width, bool finished) => new()
    {
        Size = width,
        Thinning = 0.1,
        Smoothing = 0.5,
        Streamline = 0.5,
        SimulatePressure = true,
        Last = finished,
    };
}
