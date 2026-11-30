using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>
/// "Escreve" expressões sintéticas para os testes: posiciona formas-base com variações
/// (semente diferente da usada nos exemplos padrão) em caixas na lousa, com horários crescentes.
/// </summary>
internal sealed class Handwriting(int seed = 4321)
{
    private readonly Random _random = new(seed);
    private readonly List<Stroke> _strokes = [];
    private long _clock;

    public IReadOnlyList<Stroke> Strokes => _strokes;

    /// <summary>Anotação de cada símbolo escrito: índices dos traços e significado.</summary>
    public List<(int[] StrokeIndexes, string Label)> Symbols { get; } = [];

    /// <summary>Escreve uma forma com o canto superior esquerdo em (left, top) e tamanho aproximado <paramref name="size"/>.</summary>
    public Handwriting Write(string shapeClass, double left, double top, double size, int variant = 0, string? label = null)
    {
        int first = _strokes.Count;
        List<List<List<(double X, double Y)>>> shapes = [.. DefaultTemplates.BaseShapes().Where(b => b.ShapeClass == shapeClass).Select(b => b.Shape)];
        List<List<(double X, double Y)>> varied = DefaultTemplates.Vary(shapes[variant % shapes.Count], _random);
        foreach (List<(double X, double Y)> stroke in varied)
        {
            _strokes.Add(MakeStroke(stroke, left, top, size));
        }

        Symbols.Add(([.. Enumerable.Range(first, _strokes.Count - first)], label ?? shapeClass));
        return this;
    }

    /// <summary>Escreve só um dos traços de uma forma (para simular completar o símbolo depois).</summary>
    public Handwriting WriteStroke(string shapeClass, int strokeIndex, double left, double top, double size)
    {
        List<(double X, double Y)> stroke = DefaultTemplates.BaseShapes().First(b => b.ShapeClass == shapeClass).Shape[strokeIndex];
        _strokes.Add(MakeStroke(DefaultTemplates.Vary([stroke], _random)[0], left, top, size));
        return this;
    }

    /// <summary>Ponto pequeno (multiplicação "·"), com o tremor de um clique de mouse.</summary>
    public Handwriting Dot(double centerX, double centerY)
    {
        _clock += 300;
        double jx = (_random.NextDouble() - 0.5) * 2;
        double jy = (_random.NextDouble() - 0.5) * 2;
        _strokes.Add(Stroke.Create(
            [new InkPoint(centerX - 1 + jx, centerY + jy, _clock), new InkPoint(centerX + 1 + jx, centerY + 1 + jy, _clock + 8), new InkPoint(centerX + jx, centerY + 2 + jy, _clock + 16)],
            StrokeKind.Formula));
        Symbols.Add(([_strokes.Count - 1], "·"));
        return this;
    }

    /// <summary>Rabisco em zigue-zague, fora do repertório.</summary>
    public Handwriting Scribble(double left, double top, double size)
    {
        var points = new List<(double X, double Y)>();
        for (int i = 0; i < 12; i++)
        {
            points.Add((_random.NextDouble() - 0.5, _random.NextDouble() - 0.5));
        }

        _strokes.Add(MakeStroke(points, left, top, size));
        Symbols.Add(([_strokes.Count - 1], "?"));
        return this;
    }

    private Stroke MakeStroke(List<(double X, double Y)> stroke, double left, double top, double size)
    {
        var points = new List<InkPoint>();
        for (int i = 0; i < stroke.Count; i++)
        {
            (double x, double y) = stroke[i];
            if (i > 0)
            {
                // Interpola para o traço parecer capturado pelo mouse.
                (double px, double py) = stroke[i - 1];
                for (int s = 1; s < 6; s++)
                {
                    double t = s / 6.0;
                    points.Add(Point(px + ((x - px) * t), py + ((y - py) * t)));
                }
            }

            points.Add(Point(x, y));
        }

        _clock += 300;
        return Stroke.Create(points, StrokeKind.Formula);

        InkPoint Point(double u, double v) => new(left + ((u + 0.5) * size), top + ((v + 0.5) * size), _clock += 8);
    }
}
