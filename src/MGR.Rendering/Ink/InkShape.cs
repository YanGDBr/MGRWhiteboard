using Point = (double X, double Y);

namespace MGR.Rendering.Ink;

/// <summary>Geometria preenchida com regra não nula, em coordenadas da lousa.</summary>
/// <param name="SmoothOutline">Contorno legado que passa pelos pontos médios e usa os vértices como controles quadráticos.</param>
/// <param name="Quads">Trechos preenchidos no mesmo sentido.</param>
/// <param name="Disks">Discos preenchidos no mesmo sentido dos quadriláteros.</param>
public sealed record InkShape(IReadOnlyList<Point> SmoothOutline, IReadOnlyList<InkQuad> Quads, IReadOnlyList<InkDisk> Disks);

/// <summary>Quatro vértices em sequência, com fechamento implícito de D a A.</summary>
public readonly record struct InkQuad(Point A, Point B, Point C, Point D);

/// <summary>Disco no plano da lousa.</summary>
public readonly record struct InkDisk(Point Center, double Radius);
