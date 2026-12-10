using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.Rendering;

/// <summary>Uma linha do desenho de um sólido; as escondidas atrás dele são desenhadas tracejadas.</summary>
public sealed record SolidPath(ImmutableArray<(double X, double Y)> Points, bool Hidden, bool Closed = false);

/// <summary>
/// Uma região visível do sólido, para o preenchimento. <see cref="Shade"/> vai de −1 (mais escura) a 1
/// (mais clara): a luz vem de cima, da frente e um pouco da esquerda, então o topo clareia e o lado direito escurece.
/// </summary>
public sealed record SolidFace(ImmutableArray<(double X, double Y)> Points, double Shade);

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

    // De onde vem a luz (normalizada na hora do uso): de cima, da frente e um pouco da esquerda.
    private static readonly (double X, double Y, double Z) Light = (-0.35, 1, -0.6);

    /// <summary>Linhas do sólido: arestas e contornos, com as escondidas marcadas.</summary>
    public static ImmutableArray<SolidPath> Outline(SolidKind kind, Bounds area)
    {
        if (!Valid(area))
        {
            return [];
        }

        return kind switch
        {
            SolidKind.Cylinder => CylinderOutline(area),
            SolidKind.Cone => ConeOutline(area),
            SolidKind.Sphere => SphereOutline(area),
            _ => Edges(Polyhedron(kind, area)),
        };
    }

    /// <summary>Regiões visíveis do sólido, com o sombreado de cada uma, para preencher.</summary>
    public static ImmutableArray<SolidFace> Faces(SolidKind kind, Bounds area)
    {
        if (!Valid(area))
        {
            return [];
        }

        return kind switch
        {
            SolidKind.Cylinder => CylinderFaces(area),
            SolidKind.Cone => ConeFaces(area),
            SolidKind.Sphere => [new SolidFace(Ellipse(area.CenterX, area.CenterY, Math.Min(area.Width, area.Height) / 2, Math.Min(area.Width, area.Height) / 2, 0, 2 * Math.PI, closed: true), 0)],
            _ => VisibleFaces(Polyhedron(kind, area)),
        };
    }

    private static bool Valid(Bounds area) => !area.IsEmpty && area.Width > 0 && area.Height > 0;

    /// <summary>Poliedro no espaço, com faces de fora para dentro, e onde ele começa na lousa.</summary>
    private sealed record Model((double X, double Y, double Z)[] Vertices, List<int[]> Faces, double Left, double Bottom)
    {
        public (double X, double Y) Project((double X, double Y, double Z) v) => (Left + v.X + v.Z, Bottom - (v.Y + v.Z));
    }

    private static Model Polyhedron(SolidKind kind, Bounds area)
    {
        double depth = 0.3 * Math.Min(area.Width, area.Height);
        double width = area.Width - depth, height = area.Height - depth;
        switch (kind)
        {
            case SolidKind.Cube:
                // A profundidade aparece com 35% do lado; o cubo fica centrado na área.
                double side = Math.Min(area.Width, area.Height) / 1.35;
                double cubeDepth = 0.35 * side;
                return Prism([(0, 0), (side, 0), (side, side), (0, side)], cubeDepth,
                    area.CenterX - ((side + cubeDepth) / 2), area.CenterY + ((side + cubeDepth) / 2));
            case SolidKind.Box:
                return Prism([(0, 0), (width, 0), (width, height), (0, height)], depth, area.Left, area.Bottom);
            case SolidKind.TriangularPrism:
                return Prism([(0, 0), (width, 0), (width / 2, height)], depth, area.Left, area.Bottom);
            default:
                double pyramidHeight = area.Height - (depth / 2);
                (double X, double Y, double Z)[] vertices =
                    [(0, 0, 0), (width, 0, 0), (width, 0, depth), (0, 0, depth), (width / 2, pyramidHeight, depth / 2)];
                return Oriented(new Model(vertices, [[0, 1, 2, 3], [0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4]], area.Left, area.Bottom));
        }
    }

    /// <summary>Prisma reto: a face da frente (no plano z = 0) puxada para o fundo.</summary>
    private static Model Prism((double X, double Y)[] front, double depth, double left, double bottom)
    {
        int n = front.Length;
        (double X, double Y, double Z)[] vertices = [.. front.Select(p => (p.X, p.Y, 0.0)), .. front.Select(p => (p.X, p.Y, depth))];
        List<int[]> faces = [[.. Enumerable.Range(0, n)], [.. Enumerable.Range(n, n)]];
        for (int i = 0; i < n; i++)
        {
            faces.Add([i, (i + 1) % n, n + ((i + 1) % n), n + i]);
        }

        return Oriented(new Model(vertices, faces, left, bottom));
    }

    /// <summary>Vira as faces para fora (normal apontando para longe do centro do sólido).</summary>
    private static Model Oriented(Model model)
    {
        (double X, double Y, double Z)[] v = model.Vertices;
        (double X, double Y, double Z) center = (v.Average(p => p.X), v.Average(p => p.Y), v.Average(p => p.Z));
        List<int[]> faces = [.. model.Faces.Select(face =>
        {
            (double X, double Y, double Z) faceCenter = (face.Average(i => v[i].X), face.Average(i => v[i].Y), face.Average(i => v[i].Z));
            return Dot(Normal(v, face), Sub(faceCenter, center)) < 0 ? [.. face.Reverse()] : face;
        })];
        return model with { Faces = faces };
    }

    private static bool Visible(Model model, int[] face) => Dot(Normal(model.Vertices, face), Viewer) > 1e-9;

    /// <summary>Arestas do poliedro, tracejadas quando as faces dos dois lados estão de costas para quem olha.</summary>
    private static ImmutableArray<SolidPath> Edges(Model model)
    {
        var visibleEdges = new Dictionary<(int, int), bool>();
        foreach (int[] face in model.Faces)
        {
            bool visible = Visible(model, face);
            for (int i = 0; i < face.Length; i++)
            {
                int a = face[i], b = face[(i + 1) % face.Length];
                (int, int) edge = a < b ? (a, b) : (b, a);
                visibleEdges[edge] = visibleEdges.GetValueOrDefault(edge) || visible;
            }
        }

        return [.. visibleEdges
            .OrderBy(e => e.Value)
            .Select(e => new SolidPath([model.Project(model.Vertices[e.Key.Item1]), model.Project(model.Vertices[e.Key.Item2])], Hidden: !e.Value))];
    }

    /// <summary>Faces de frente para quem olha, cada uma com o sombreado pela direção dela em relação à luz.</summary>
    private static ImmutableArray<SolidFace> VisibleFaces(Model model)
    {
        double lightLength = Math.Sqrt(Dot(Light, Light));
        return [.. model.Faces.Where(face => Visible(model, face)).Select(face =>
        {
            (double X, double Y, double Z) normal = Normal(model.Vertices, face);
            double brightness = Dot(normal, Light) / (Math.Sqrt(Dot(normal, normal)) * lightLength);
            // A face da frente fica com a cor pura; o topo clareia e o lado escurece.
            double shade = Math.Clamp((brightness - 0.5) * 1.4, -1, 1);
            return new SolidFace([.. face.Select(i => model.Project(model.Vertices[i]))], shade);
        })];
    }

    private static (double Rx, double Ry, double Cx) Round(Bounds area) =>
        (area.Width / 2, Math.Min(0.15 * area.Width, 0.2 * area.Height), area.CenterX);

    private static ImmutableArray<SolidPath> CylinderOutline(Bounds area)
    {
        (double rx, double ry, double cx) = Round(area);
        double top = area.Top + ry, bottom = area.Bottom - ry;
        return
        [
            new SolidPath(Ellipse(cx, top, rx, ry, 0, 2 * Math.PI, closed: true), Hidden: false, Closed: true),
            new SolidPath(Ellipse(cx, bottom, rx, ry, 0, Math.PI), Hidden: false),
            new SolidPath(Ellipse(cx, bottom, rx, ry, Math.PI, 2 * Math.PI), Hidden: true),
            new SolidPath([(cx - rx, top), (cx - rx, bottom)], Hidden: false),
            new SolidPath([(cx + rx, top), (cx + rx, bottom)], Hidden: false),
        ];
    }

    /// <summary>Corpo (lateral da frente) e tampa de cima, mais clara.</summary>
    private static ImmutableArray<SolidFace> CylinderFaces(Bounds area)
    {
        (double rx, double ry, double cx) = Round(area);
        double top = area.Top + ry, bottom = area.Bottom - ry;
        ImmutableArray<(double X, double Y)> body = [.. Ellipse(cx, bottom, rx, ry, Math.PI, 0), .. Ellipse(cx, top, rx, ry, 0, Math.PI)];
        return [new SolidFace(body, 0), new SolidFace(Ellipse(cx, top, rx, ry, 0, 2 * Math.PI, closed: true), 0.45)];
    }

    private static ImmutableArray<SolidPath> ConeOutline(Bounds area)
    {
        (double rx, double ry, double cx) = Round(area);
        double baseY = area.Bottom - ry;
        return
        [
            new SolidPath(Ellipse(cx, baseY, rx, ry, 0, Math.PI), Hidden: false),
            new SolidPath(Ellipse(cx, baseY, rx, ry, Math.PI, 2 * Math.PI), Hidden: true),
            new SolidPath([(cx - rx, baseY), (cx, area.Top), (cx + rx, baseY)], Hidden: false),
        ];
    }

    private static ImmutableArray<SolidFace> ConeFaces(Bounds area)
    {
        (double rx, double ry, double cx) = Round(area);
        double baseY = area.Bottom - ry;
        return [new SolidFace([(cx, area.Top), .. Ellipse(cx, baseY, rx, ry, 0, Math.PI)], 0)];
    }

    private static ImmutableArray<SolidPath> SphereOutline(Bounds area)
    {
        double r = Math.Min(area.Width, area.Height) / 2;
        double ry = 0.28 * r;
        return
        [
            new SolidPath(Ellipse(area.CenterX, area.CenterY, r, r, 0, 2 * Math.PI, closed: true), Hidden: false, Closed: true),
            new SolidPath(Ellipse(area.CenterX, area.CenterY, r, ry, 0, Math.PI), Hidden: false),
            new SolidPath(Ellipse(area.CenterX, area.CenterY, r, ry, Math.PI, 2 * Math.PI), Hidden: true),
        ];
    }

    /// <summary>Arco de elipse; com y para baixo, de 0 a π é a metade da frente (de baixo).</summary>
    private static ImmutableArray<(double X, double Y)> Ellipse(double cx, double cy, double rx, double ry, double from, double to, bool closed = false)
    {
        int segments = (int)Math.Ceiling(EllipseSegments * Math.Abs(to - from) / (2 * Math.PI));
        return [.. Enumerable.Range(0, segments + (closed ? 0 : 1)).Select(i =>
        {
            double t = from + ((to - from) * i / segments);
            return (cx + (rx * Math.Cos(t)), cy + (ry * Math.Sin(t)));
        })];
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
