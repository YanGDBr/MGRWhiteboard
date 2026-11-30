namespace MGR.Core.Geometry;

/// <summary>Escala nos eixos seguida de deslocamento: p' = (p.x · sx + dx, p.y · sy + dy).</summary>
public readonly record struct Transform2D(double ScaleX, double ScaleY, double OffsetX, double OffsetY)
{
    public static Transform2D Identity { get; } = new(1, 1, 0, 0);

    public bool IsIdentity => ScaleX == 1 && ScaleY == 1 && OffsetX == 0 && OffsetY == 0;

    public static Transform2D Translation(double dx, double dy) => new(1, 1, dx, dy);

    /// <summary>Escala mantendo fixo o ponto (<paramref name="anchorX"/>, <paramref name="anchorY"/>).</summary>
    public static Transform2D ScaleAbout(double anchorX, double anchorY, double sx, double sy) =>
        new(sx, sy, anchorX - (anchorX * sx), anchorY - (anchorY * sy));

    public (double X, double Y) Apply(double x, double y) => ((x * ScaleX) + OffsetX, (y * ScaleY) + OffsetY);

    public InkPoint Apply(InkPoint p)
    {
        (double x, double y) = Apply(p.X, p.Y);
        return p with { X = x, Y = y };
    }

    /// <summary>Aplica ao retângulo; escalas negativas (espelhar) mantêm o retângulo normalizado.</summary>
    public Bounds Apply(Bounds b)
    {
        if (b.IsEmpty)
        {
            return b;
        }

        (double x1, double y1) = Apply(b.Left, b.Top);
        (double x2, double y2) = Apply(b.Right, b.Bottom);
        return new Bounds(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
    }
}
