using System.Collections.Immutable;

namespace MGR.Core.Items;

/// <summary>Formas que a ferramenta Formas desenha prontas, arrastando, sem depender do reconhecimento.</summary>
public enum ShapePreset
{
    /// <summary>Desenho livre: o app reconhece a forma desenhada.</summary>
    Freehand,

    Line,
    Arrow,
    Rectangle,
    Square,
    Ellipse,
    Circle,

    /// <summary>Triângulo isósceles, com a ponta em cima.</summary>
    Triangle,

    /// <summary>Triângulo retângulo, com o ângulo reto embaixo à esquerda.</summary>
    RightTriangle,

    Rhombus,
    Trapezoid,
    Pentagon,
    Hexagon,

    /// <summary>Tabela: linhas e colunas pelo tamanho da área arrastada (cria uma <see cref="TableItem"/>).</summary>
    Table,

    /// <summary>Vetor com rótulo (cria um <see cref="VectorItem"/>).</summary>
    Vector,

    /// <summary>Marca de ângulo: do vértice (onde começa o arraste) até a direção do arraste, a partir da horizontal.</summary>
    Angle,

    /// <summary>Plano inclinado com bloco e ângulo marcado.</summary>
    InclinedPlane,
}

/// <summary>Monta a forma pronta a partir do arraste (de <c>start</c> a <c>end</c>, nas coordenadas da lousa).</summary>
public static class ShapePresets
{
    /// <summary>Quadrado, círculo, pentágono e hexágono regulares ficam com as proporções certas.</summary>
    public static bool KeepsProportion(ShapePreset preset) =>
        preset is ShapePreset.Square or ShapePreset.Circle or ShapePreset.Pentagon or ShapePreset.Hexagon;

    /// <summary>Tipo e pontos de controle da forma (os mesmos do <see cref="ShapeItem"/>); nulo para o desenho livre.</summary>
    public static (ShapeKind Kind, ImmutableArray<(double X, double Y)> Points)? Build(ShapePreset preset, (double X, double Y) start, (double X, double Y) end)
    {
        if (preset is ShapePreset.Line or ShapePreset.Arrow)
        {
            return (preset == ShapePreset.Line ? ShapeKind.Line : ShapeKind.Arrow, [start, end]);
        }

        double dx = end.X - start.X, dy = end.Y - start.Y;
        if (KeepsProportion(preset))
        {
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            dx = Math.CopySign(side, dx);
            dy = Math.CopySign(side, dy);
        }

        double left = Math.Min(start.X, start.X + dx), right = Math.Max(start.X, start.X + dx);
        double top = Math.Min(start.Y, start.Y + dy), bottom = Math.Max(start.Y, start.Y + dy);
        double cx = (left + right) / 2, cy = (top + bottom) / 2, w = right - left, h = bottom - top;
        return preset switch
        {
            ShapePreset.Rectangle or ShapePreset.Square => (ShapeKind.Rectangle, [(left, top), (right, top), (right, bottom), (left, bottom)]),
            ShapePreset.Ellipse or ShapePreset.Circle => (ShapeKind.Ellipse, [(cx, cy), (right, cy), (cx, bottom)]),
            ShapePreset.Triangle => (ShapeKind.Triangle, [(cx, top), (right, bottom), (left, bottom)]),
            ShapePreset.RightTriangle => (ShapeKind.Triangle, [(left, top), (left, bottom), (right, bottom)]),
            ShapePreset.Rhombus => (ShapeKind.Polygon, [(cx, top), (right, cy), (cx, bottom), (left, cy)]),
            ShapePreset.Trapezoid => (ShapeKind.Polygon, [(left + (0.22 * w), top), (right - (0.22 * w), top), (right, bottom), (left, bottom)]),
            ShapePreset.Pentagon => (ShapeKind.Polygon, Regular(5, cx, cy, w / 2, h / 2, -Math.PI / 2)),
            ShapePreset.Hexagon => (ShapeKind.Polygon, Regular(6, cx, cy, w / 2, h / 2, 0)),
            _ => null,
        };
    }

    /// <summary>Tabela para a área arrastada: células de cerca de 110 × 44, com pelo menos 2 linhas e 2 colunas.</summary>
    public static TableItem BuildTable((double X, double Y) start, (double X, double Y) end, Ink.StrokeStyle style)
    {
        double left = Math.Min(start.X, end.X), top = Math.Min(start.Y, end.Y);
        double width = Math.Max(Math.Abs(end.X - start.X), 220), height = Math.Max(Math.Abs(end.Y - start.Y), 88);
        int columns = Math.Clamp((int)Math.Round(width / 110), 2, 12);
        int rows = Math.Clamp((int)Math.Round(height / 44), 2, 30);
        return new TableItem(ItemId.New(), new Geometry.Bounds(left, top, left + width, top + height), rows, columns, style);
    }

    /// <summary>Polígono regular (lados iguais) do maior tamanho que cabe na caixa, centrado nela.</summary>
    private static ImmutableArray<(double X, double Y)> Regular(int sides, double cx, double cy, double rx, double ry, double start)
    {
        (double X, double Y)[] unit = [.. Enumerable.Range(0, sides).Select(i => (Math.Cos(start + (i * 2 * Math.PI / sides)), Math.Sin(start + (i * 2 * Math.PI / sides))))];
        double minX = unit.Min(p => p.X), maxX = unit.Max(p => p.X), minY = unit.Min(p => p.Y), maxY = unit.Max(p => p.Y);
        double scale = Math.Min(2 * rx / (maxX - minX), 2 * ry / (maxY - minY));
        double midX = (minX + maxX) / 2, midY = (minY + maxY) / 2;
        return [.. unit.Select(p => (cx + ((p.X - midX) * scale), cy + ((p.Y - midY) * scale)))];
    }
}
