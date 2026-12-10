using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>
/// Vetor de física: seta com rótulo (F, P, N, v₀...), desenhado com a setinha em cima. Pode mostrar a
/// decomposição: as componentes x e y tracejadas e o ângulo com a horizontal.
/// </summary>
public sealed class VectorItem : BoardItem
{
    public VectorItem(ItemId id, (double X, double Y) start, (double X, double Y) end, string label, StrokeStyle style, bool showComponents = false, int version = 1, double size = 1)
        : base(id, version)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        Start = start;
        End = end;
        Label = label;
        Style = style;
        ShowComponents = showComponents;
        Size = size;
    }

    /// <summary>Tamanho do rótulo e da ponta da seta (1 é o normal); cresce junto quando o vetor é redimensionado.</summary>
    public double Size { get; }

    public (double X, double Y) Start { get; }

    public (double X, double Y) End { get; }

    /// <summary>Rótulo como digitado: "F", "F_1" (o que vem depois de "_" fica embaixo).</summary>
    public string Label { get; }

    public StrokeStyle Style { get; }

    public bool ShowComponents { get; }

    /// <summary>Ângulo com a horizontal, em graus (de 0 a 360, no sentido anti-horário, como na física).</summary>
    public double AngleDegrees
    {
        get
        {
            double degrees = Math.Atan2(Start.Y - End.Y, End.X - Start.X) * 180 / Math.PI;
            return degrees < 0 ? degrees + 360 : degrees;
        }
    }

    public override Bounds Bounds
    {
        get
        {
            // Com folga para o rótulo e a ponta da seta.
            double pad = (18 * Size) + Style.Width;
            return new Bounds(Math.Min(Start.X, End.X), Math.Min(Start.Y, End.Y), Math.Max(Start.X, End.X), Math.Max(Start.Y, End.Y)).Inflate(pad);
        }
    }

    public VectorItem With(string? label = null, bool? showComponents = null, StrokeStyle? style = null) =>
        new(Id, Start, End, label ?? Label, style ?? Style, showComponents ?? ShowComponents, Version + 1, Size);

    public VectorItem Rotate(double centerX, double centerY, double angle) =>
        new(Id, Transform2D.Rotate(Start.X, Start.Y, centerX, centerY, angle), Transform2D.Rotate(End.X, End.Y, centerX, centerY, angle), Label, Style, ShowComponents, Version + 1, Size);

    public override BoardItem Transform(Transform2D transform) =>
        new VectorItem(Id, transform.Apply(Start.X, Start.Y), transform.Apply(End.X, End.Y), Label, Style, ShowComponents, Version + 1,
            Size * Math.Sqrt(Math.Abs(transform.ScaleX * transform.ScaleY)));

    public override BoardItem WithId(ItemId id) => new VectorItem(id, Start, End, Label, Style, ShowComponents, 1, Size);
}

/// <summary>
/// Marca de ângulo: arco entre dois lados que saem do vértice, com o rótulo (θ, α...) e a medida em graus.
/// Um ângulo reto vira o quadradinho.
/// </summary>
public sealed class AngleItem : BoardItem
{
    public AngleItem(ItemId id, (double X, double Y) vertex, double fromDegrees, double toDegrees, double radius, string label, StrokeStyle style, bool showDegrees = true, int version = 1, double size = 1)
        : base(id, version)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        Size = size;
        ArgumentNullException.ThrowIfNull(label);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        Vertex = vertex;
        FromDegrees = fromDegrees;
        ToDegrees = toDegrees;
        Radius = radius;
        Label = label;
        Style = style;
        ShowDegrees = showDegrees;
    }

    public (double X, double Y) Vertex { get; }

    /// <summary>Direção do primeiro lado, em graus anti-horários a partir da horizontal para a direita.</summary>
    public double FromDegrees { get; }

    /// <summary>Direção do segundo lado.</summary>
    public double ToDegrees { get; }

    public double Radius { get; }

    /// <summary>Tamanho do rótulo (1 é o normal); cresce junto quando o ângulo é redimensionado.</summary>
    public double Size { get; }

    public string Label { get; }

    public StrokeStyle Style { get; }

    public bool ShowDegrees { get; }

    /// <summary>Abertura do ângulo, entre 0 e 180 graus (sempre o menor dos dois lados).</summary>
    public double Degrees
    {
        get
        {
            double sweep = Math.Abs(Math.IEEERemainder(ToDegrees - FromDegrees, 360));
            return sweep;
        }
    }

    public override Bounds Bounds =>
        new Bounds(Vertex.X - Radius, Vertex.Y - Radius, Vertex.X + Radius, Vertex.Y + Radius).Inflate(30 * Size);

    public override BoardItem Transform(Transform2D transform)
    {
        (double x, double y) = transform.Apply(Vertex.X, Vertex.Y);
        double scale = Math.Sqrt(Math.Abs(transform.ScaleX * transform.ScaleY));

        // Espelhar troca o sentido dos ângulos.
        double from = transform.ScaleX < 0 ? 180 - FromDegrees : FromDegrees, to = transform.ScaleX < 0 ? 180 - ToDegrees : ToDegrees;
        if (transform.ScaleY < 0)
        {
            (from, to) = (-from, -to);
        }

        return new AngleItem(Id, (x, y), from, to, Radius * scale, Label, Style, ShowDegrees, Version + 1, Size * scale);
    }

    public AngleItem Rotate(double centerX, double centerY, double angle)
    {
        double turn = -angle * 180 / Math.PI;
        return new AngleItem(Id, Transform2D.Rotate(Vertex.X, Vertex.Y, centerX, centerY, angle), FromDegrees + turn, ToDegrees + turn, Radius, Label, Style, ShowDegrees, Version + 1, Size);
    }

    public AngleItem With(string? label = null, StrokeStyle? style = null) =>
        new(Id, Vertex, FromDegrees, ToDegrees, Radius, label ?? Label, style ?? Style, ShowDegrees, Version + 1, Size);

    public override BoardItem WithId(ItemId id) => new AngleItem(id, Vertex, FromDegrees, ToDegrees, Radius, Label, Style, ShowDegrees, 1, Size);
}

/// <summary>Montagens prontas de física.</summary>
public static class PhysicsPresets
{
    /// <summary>
    /// Plano inclinado na caixa arrastada: o triângulo retângulo (rampa subindo para a direita), um bloco
    /// apoiado no meio da rampa e o ângulo θ marcado na base.
    /// </summary>
    public static List<BoardItem> InclinedPlane((double X, double Y) start, (double X, double Y) end, StrokeStyle style, double size = 1)
    {
        double left = Math.Min(start.X, end.X), right = Math.Max(start.X, end.X);
        double top = Math.Min(start.Y, end.Y), bottom = Math.Max(start.Y, end.Y);
        double width = Math.Max(right - left, 120), height = Math.Max(bottom - top, 60);
        right = left + width;
        top = bottom - height;
        var ramp = new ShapeItem(ItemId.New(), ShapeKind.Triangle, [(left, bottom), (right, bottom), (right, top)], style);

        // Bloco: quadrado apoiado no meio da rampa, girado com ela.
        double slope = Math.Atan2(height, width);
        double side = Math.Min(width, height) * 0.38;
        (double X, double Y) foot = (left + (width * 0.45), bottom - (height * 0.45));
        (double X, double Y) along = (Math.Cos(slope), -Math.Sin(slope));
        (double X, double Y) up = (-Math.Sin(slope), -Math.Cos(slope));
        (double X, double Y) At(double a, double u) =>
            (foot.X + (along.X * a) + (up.X * u), foot.Y + (along.Y * a) + (up.Y * u));
        var block = new ShapeItem(ItemId.New(), ShapeKind.Polygon,
            [At(-side / 2, 0), At(side / 2, 0), At(side / 2, side), At(-side / 2, side)], style, fill: FillStyle.Light);

        var angle = new AngleItem(ItemId.New(), (left, bottom), 0, slope * 180 / Math.PI, Math.Min(width, height) * 0.35, "θ", style, size: size);
        return [ramp, block, angle];
    }
}
