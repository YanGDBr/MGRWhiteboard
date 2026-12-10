using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.Rendering;

/// <summary>Uma linha do desenho de um sólido; as escondidas atrás dele são desenhadas tracejadas.</summary>
public sealed record SolidPath(ImmutableArray<(double X, double Y)> Points, bool Hidden, bool Closed = false);

/// <summary>
/// Desenho dos sólidos em perspectiva cavaleira, a dos livros de geometria: a face da frente em tamanho
/// real e a profundidade em diagonal (45°, para cima e para a direita). Nos poliedros, uma aresta fica
/// tracejada quando as duas faces dela estão de costas para quem olha; nos sólidos redondos, a metade de
/// trás das bases e do equador fica tracejada. Tudo cabe na área pedida (coordenadas da lousa, y para baixo).
/// </summary>
public static class SolidGeometry
{
    private const int EllipseSegments = 48;

    // Direção de quem olha, nas coordenadas do modelo (x direita, y cima, z para o fundo), na projeção
    // X = x + z, Y = y + z: vê a frente, o topo e o lado direito.
    private static readonly (double X, double Y, double Z) Viewer = (1, 1, -1);

    public static ImmutableArray<SolidPath> Outline(SolidKind kind, Bounds area)
    {
        if (area.IsEmpty || area.Width <= 0 || area.Height <= 0)
        {
            return [];
        }

        return kind switch
        {
            SolidKind.Cube => Cube(area),
            SolidKind.Box => Box(area),
            SolidKind.TriangularPrism => TriangularPrism(area),
            SolidKind.Pyramid => Pyramid(area),
            SolidKind.Cylinder => Cylinder(area),
            SolidKind.Cone => Cone(area),
            _ => Sphere(area),
        };
    }

    private static ImmutableArray<SolidPath> Cube(Bounds area)
    {
        // A profundidade aparece com 35% do lado; o cubo fica centrado na área.
        double side = Math.Min(area.Width, area.Height) / 1.35;
        double depth = 0.35 * side;
        double left = area.CenterX - ((side + depth) / 2), bottom = area.CenterY + ((side + depth) / 2);
        return Prism([(0, 0), (side, 0), (side, side), (0, side)], depth, left, bottom);
    }

    private static ImmutableArray<SolidPath> Box(Bounds area)
    {
        double depth = 0.3 * Math.Min(area.Width, area.Height);
        double width = area.Width - depth, height = area.Height - depth;
        return Prism([(0, 0), (width, 0), (width, height), (0, height)], depth, area.Left, area.Bottom);
    }

    private static ImmutableArray<SolidPath> TriangularPrism(Bounds area)
    {
        double depth = 0.3 * Math.Min(area.Width, area.Height);
        double width = area.Width - depth, height = area.Height - depth;
        return Prism([(0, 0), (width, 0), (width / 2, height)], depth, area.Left, area.Bottom);
    }

    /// <summary>Prisma reto: a face da frente (no plano z = 0) puxada para o fundo.</summary>
    private static ImmutableArray<SolidPath> Prism((double X, double Y)[] front, double depth, double left, double bottom)
    {
        int n = front.Length;
        (double X, double Y, double Z)[] vertices = [.. front.Select(p => (p.X, p.Y, 0.0)), .. front.Select(p => (p.X, p.Y, depth))];
        List<int[]> faces = [[.. Enumerable.Range(0, n)], [.. Enumerable.Range(n, n)]];
        for (int i = 0; i < n; i++)
        {
            faces.Add([i, (i + 1) % n, n + ((i + 1) % n), n + i]);
        }

        return Polyhedron(vertices, faces, left, bottom);
    }

    private static ImmutableArray<SolidPath> Pyramid(Bounds area)
    {
        double depth = 0.3 * Math.Min(area.Width, area.Height);
        double width = area.Width - depth, height = area.Height - (depth / 2);
        (double X, double Y, double Z)[] vertices =
            [(0, 0, 0), (width, 0, 0), (width, 0, depth), (0, 0, depth), (width / 2, height, depth / 2)];
        List<int[]> faces = [[0, 1, 2, 3], [0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4]];
        return Polyhedron(vertices, faces, area.Left, area.Bottom);
    }

    /// <summary>Arestas do poliedro, tracejadas quando as faces dos dois lados estão de costas para quem olha.</summary>
    private static ImmutableArray<SolidPath> Polyhedron((double X, double Y, double Z)[] vertices, List<int[]> faces, double left, double bottom)
    {
        (double X, double Y, double Z) center = (vertices.Average(v => v.X), vertices.Average(v => v.Y), vertices.Average(v => v.Z));
        var visibleEdges = new Dictionary<(int, int), bool>();
        foreach (int[] face in faces)
        {
            (double X, double Y, double Z) normal = Normal(vertices, face);
            (double X, double Y, double Z) faceCenter = (face.Average(i => vertices[i].X), face.Average(i => vertices[i].Y), face.Average(i => vertices[i].Z));
            if (Dot(normal, Sub(faceCenter, center)) < 0)
            {
                normal = (-normal.X, -normal.Y, -normal.Z);
            }

            bool visible = Dot(normal, Viewer) > 1e-9;
            for (int i = 0; i < face.Length; i++)
            {
                int a = face[i], b = face[(i + 1) % face.Length];
                (int, int) edge = a < b ? (a, b) : (b, a);
                visibleEdges[edge] = visibleEdges.GetValueOrDefault(edge) || visible;
            }
        }

        (double X, double Y) Project((double X, double Y, double Z) v) => (left + v.X + v.Z, bottom - (v.Y + v.Z));
        return [.. visibleEdges
            .OrderBy(e => e.Value)
            .Select(e => new SolidPath([Project(vertices[e.Key.Item1]), Project(vertices[e.Key.Item2])], Hidden: !e.Value))];
    }

    private static ImmutableArray<SolidPath> Cylinder(Bounds area)
    {
        double rx = area.Width / 2, ry = Math.Min(0.15 * area.Width, 0.2 * area.Height);
        double cx = area.CenterX, top = area.Top + ry, bottom = area.Bottom - ry;
        return
        [
            Ellipse(cx, top, rx, ry, 0, 2 * Math.PI, hidden: false, closed: true),
            Ellipse(cx, bottom, rx, ry, 0, Math.PI, hidden: false),
            Ellipse(cx, bottom, rx, ry, Math.PI, 2 * Math.PI, hidden: true),
            new SolidPath([(cx - rx, top), (cx - rx, bottom)], Hidden: false),
            new SolidPath([(cx + rx, top), (cx + rx, bottom)], Hidden: false),
        ];
    }

    private static ImmutableArray<SolidPath> Cone(Bounds area)
    {
        double rx = area.Width / 2, ry = Math.Min(0.15 * area.Width, 0.2 * area.Height);
        double cx = area.CenterX, baseY = area.Bottom - ry;
        return
        [
            Ellipse(cx, baseY, rx, ry, 0, Math.PI, hidden: false),
            Ellipse(cx, baseY, rx, ry, Math.PI, 2 * Math.PI, hidden: true),
            new SolidPath([(cx - rx, baseY), (cx, area.Top), (cx + rx, baseY)], Hidden: false),
        ];
    }

    private static ImmutableArray<SolidPath> Sphere(Bounds area)
    {
        double r = Math.Min(area.Width, area.Height) / 2;
        double ry = 0.28 * r;
        return
        [
            Ellipse(area.CenterX, area.CenterY, r, r, 0, 2 * Math.PI, hidden: false, closed: true),
            Ellipse(area.CenterX, area.CenterY, r, ry, 0, Math.PI, hidden: false),
            Ellipse(area.CenterX, area.CenterY, r, ry, Math.PI, 2 * Math.PI, hidden: true),
        ];
    }

    /// <summary>Arco de elipse; com y para baixo, de 0 a π é a metade da frente (de baixo).</summary>
    private static SolidPath Ellipse(double cx, double cy, double rx, double ry, double from, double to, bool hidden, bool closed = false)
    {
        int segments = (int)Math.Ceiling(EllipseSegments * Math.Abs(to - from) / (2 * Math.PI));
        ImmutableArray<(double X, double Y)> points = [.. Enumerable.Range(0, segments + (closed ? 0 : 1)).Select(i =>
        {
            double t = from + ((to - from) * i / segments);
            return (cx + (rx * Math.Cos(t)), cy + (ry * Math.Sin(t)));
        })];
        return new SolidPath(points, hidden, closed);
    }

    private static (double X, double Y, double Z) Normal((double X, double Y, double Z)[] vertices, int[] face)
    {
        (double X, double Y, double Z) a = Sub(vertices[face[1]], vertices[face[0]]), b = Sub(vertices[face[2]], vertices[face[0]]);
        return ((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));
    }

    private static (double X, double Y, double Z) Sub((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
}
