namespace MGR.Core.Geometry;

/// <summary>Retângulo alinhado aos eixos, em coordenadas da lousa.</summary>
public readonly record struct Bounds(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Retângulo vazio, neutro para <see cref="Union(Bounds)"/>.</summary>
    public static Bounds Empty { get; } = new(
        double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

    public bool IsEmpty => Right < Left || Bottom < Top;

    public double Width => IsEmpty ? 0 : Right - Left;

    public double Height => IsEmpty ? 0 : Bottom - Top;

    public double CenterX => (Left + Right) / 2;

    public double CenterY => (Top + Bottom) / 2;

    public static Bounds FromPoints(IEnumerable<InkPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        Bounds result = Empty;
        foreach (InkPoint point in points)
        {
            result = result.Include(point.X, point.Y);
        }

        return result;
    }

    public Bounds Include(double x, double y) =>
        new(Math.Min(Left, x), Math.Min(Top, y), Math.Max(Right, x), Math.Max(Bottom, y));

    public Bounds Union(Bounds other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return new(
            Math.Min(Left, other.Left),
            Math.Min(Top, other.Top),
            Math.Max(Right, other.Right),
            Math.Max(Bottom, other.Bottom));
    }

    public Bounds Inflate(double amount) =>
        IsEmpty ? this : new(Left - amount, Top - amount, Right + amount, Bottom + amount);

    public Bounds Translate(double dx, double dy) =>
        IsEmpty ? this : new(Left + dx, Top + dy, Right + dx, Bottom + dy);

    public bool Intersects(Bounds other) =>
        !IsEmpty && !other.IsEmpty
        && Left <= other.Right && other.Left <= Right
        && Top <= other.Bottom && other.Top <= Bottom;

    public bool Contains(double x, double y) =>
        !IsEmpty && x >= Left && x <= Right && y >= Top && y <= Bottom;

    /// <summary>Menor distância entre as bordas dos dois retângulos; zero se eles se tocam.</summary>
    public double DistanceTo(Bounds other)
    {
        if (IsEmpty || other.IsEmpty)
        {
            return double.PositiveInfinity;
        }

        double dx = Math.Max(0, Math.Max(other.Left - Right, Left - other.Right));
        double dy = Math.Max(0, Math.Max(other.Top - Bottom, Top - other.Bottom));
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>Quanto as extensões horizontais se sobrepõem, de 0 a 1, relativo ao retângulo mais estreito.</summary>
    public double HorizontalOverlapRatio(Bounds other)
    {
        double overlap = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        double narrowest = Math.Min(Width, other.Width);
        return overlap <= 0 || narrowest <= 0 ? 0 : Math.Min(1, overlap / narrowest);
    }

    /// <summary>Quanto as extensões verticais se sobrepõem, de 0 a 1, relativo ao retângulo mais baixo.</summary>
    public double VerticalOverlapRatio(Bounds other)
    {
        double overlap = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        double shortest = Math.Min(Height, other.Height);
        return overlap <= 0 || shortest <= 0 ? 0 : Math.Min(1, overlap / shortest);
    }
}
