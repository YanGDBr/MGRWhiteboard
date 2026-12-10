using System.Collections.Immutable;

using MGR.Core.Geometry;

namespace MGR.Core.Ink;

/// <summary>
/// Um traço contínuo do ponteiro. É imutável: qualquer alteração gera uma nova instância
/// com o mesmo <see cref="Id"/> e <see cref="Version"/> maior, o que permite ao reconhecimento
/// em segundo plano perceber que o traço mudou durante a análise.
/// </summary>
public sealed class Stroke
{
    public Stroke(StrokeId id, ImmutableArray<InkPoint> points, StrokeStyle style, StrokeKind kind, int version = 1)
    {
        if (points.IsDefaultOrEmpty)
        {
            throw new ArgumentException("Um traço precisa de pelo menos um ponto.", nameof(points));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

        Id = id;
        Points = points;
        Style = style;
        Kind = kind;
        Version = version;
        Bounds = Bounds.FromPoints(points);
    }

    public StrokeId Id { get; }

    public ImmutableArray<InkPoint> Points { get; }

    public StrokeStyle Style { get; }

    public StrokeKind Kind { get; }

    public int Version { get; }

    public Bounds Bounds { get; }

    public long StartTimeMs => Points[0].TimestampMs;

    public long EndTimeMs => Points[^1].TimestampMs;

    public static Stroke Create(IEnumerable<InkPoint> points, StrokeKind kind, StrokeStyle? style = null) =>
        new(StrokeId.New(), [.. points], style ?? StrokeStyle.Default, kind);

    public Stroke Translate(double dx, double dy) =>
        new(Id, [.. Points.Select(p => p with { X = p.X + dx, Y = p.Y + dy })], Style, Kind, Version + 1);

    public Stroke Transform(Transform2D transform) =>
        new(Id, [.. Points.Select(transform.Apply)], Style, Kind, Version + 1);

    public Stroke WithStyle(StrokeStyle style) => new(Id, Points, style, Kind, Version + 1);

    /// <summary>O traço girado em volta do centro (ângulo em radianos, horário na tela).</summary>
    public Stroke Rotate(double centerX, double centerY, double angle) =>
        new(Id, [.. Points.Select(p =>
        {
            (double x, double y) = Transform2D.Rotate(p.X, p.Y, centerX, centerY, angle);
            return p with { X = x, Y = y };
        })], Style, Kind, Version + 1);

    public override string ToString() => $"Stroke {Id} v{Version} ({Points.Length} pts, {Kind})";
}
