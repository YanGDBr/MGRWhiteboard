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
