namespace MGR.Core.Geometry;

/// <summary>Segmento de reta da lousa.</summary>
public readonly record struct Segment(double X1, double Y1, double X2, double Y2)
{
    /// <summary>Os dois segmentos se cruzam (encostar a ponta conta).</summary>
    public bool Crosses(Segment other)
    {
        double d1 = Side(other, X1, Y1), d2 = Side(other, X2, Y2);
        double d3 = Side(this, other.X1, other.Y1), d4 = Side(this, other.X2, other.Y2);
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0) || d1 == 0 || d2 == 0)
            && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0) || d3 == 0 || d4 == 0)
            && Math.Min(X1, X2) <= Math.Max(other.X1, other.X2) && Math.Min(other.X1, other.X2) <= Math.Max(X1, X2)
            && Math.Min(Y1, Y2) <= Math.Max(other.Y1, other.Y2) && Math.Min(other.Y1, other.Y2) <= Math.Max(Y1, Y2);
    }

    private static double Side(Segment s, double x, double y) =>
        ((s.X2 - s.X1) * (y - s.Y1)) - ((s.Y2 - s.Y1) * (x - s.X1));
}
