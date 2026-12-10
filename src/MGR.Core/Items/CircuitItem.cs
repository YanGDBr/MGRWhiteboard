using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Componentes de circuito elétrico.</summary>
public enum CircuitPart
{
    Resistor,
    Capacitor,
    Battery,
    Lamp,
    Switch,
    Ammeter,
    Voltmeter,
    Ground,
}

/// <summary>Componente no circuito: centro, giro (0, 90, 180 ou 270 graus) e rótulo (R₁, C₁...).</summary>
public sealed record CircuitComponent(CircuitPart Part, double X, double Y, int Rotation, string Label);

/// <summary>Ponta de um fio: presa ao terminal de um componente ou solta num ponto.</summary>
public sealed record WireEnd(int? Component, int Terminal, double X, double Y)
{
    public static WireEnd At(double x, double y) => new(null, 0, x, y);

    public static WireEnd On(int component, int terminal) => new(component, terminal, 0, 0);
}

/// <summary>Fio entre duas pontas, desenhado com cantos retos.</summary>
public sealed record CircuitWire(WireEnd A, WireEnd B);

/// <summary>
/// Circuito elétrico: componentes ligados por fios. Os fios presos a terminais acompanham quando um
/// componente é movido ou girado. Todas as edições devolvem um circuito novo (versão maior).
/// </summary>
public sealed class CircuitItem : BoardItem
{
    /// <summary>Meio comprimento padrão de um componente (do centro até o terminal).</summary>
    public const double DefaultSize = 30;

    public CircuitItem(ItemId id, ImmutableArray<CircuitComponent> components, ImmutableArray<CircuitWire> wires, StrokeStyle style, double size = DefaultSize, int version = 1)
        : base(id, version)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        Components = components.IsDefault ? [] : components;
        Wires = wires.IsDefault ? [] : wires;
        Style = style;
        Size = size;
    }

    public ImmutableArray<CircuitComponent> Components { get; }

    public ImmutableArray<CircuitWire> Wires { get; }

    public StrokeStyle Style { get; }

    public double Size { get; }

    /// <summary>Quantos terminais o componente tem (o terra, um só).</summary>
    public static int TerminalCount(CircuitPart part) => part == CircuitPart.Ground ? 1 : 2;

    /// <summary>Posição de um terminal, já com o giro do componente.</summary>
    public (double X, double Y) TerminalOf(int component, int terminal)
    {
        CircuitComponent c = Components[component];
        (double x, double y) = c.Part == CircuitPart.Ground ? (0.0, -0.6 * Size) : (terminal == 0 ? -Size : Size, 0.0);
        return Turn(c, x, y);
    }

    /// <summary>Ponto local (eixo do componente na horizontal) na lousa, com o giro do componente.</summary>
    public static (double X, double Y) Turn(CircuitComponent c, double x, double y)
    {
        double a = c.Rotation * Math.PI / 180;
        double cos = Math.Round(Math.Cos(a)), sin = Math.Round(Math.Sin(a));
        return (c.X + (x * cos) - (y * sin), c.Y + (x * sin) + (y * cos));
    }

    /// <summary>Onde a ponta do fio está agora.</summary>
    public (double X, double Y) PositionOf(WireEnd end) =>
        end.Component is int c && c < Components.Length ? TerminalOf(c, Math.Min(end.Terminal, TerminalCount(Components[c].Part) - 1)) : (end.X, end.Y);

    /// <summary>Caminho do fio com cantos retos: sai na direção do terminal de origem.</summary>
    public IReadOnlyList<(double X, double Y)> PathOf(CircuitWire wire)
    {
        (double X, double Y) a = PositionOf(wire.A), b = PositionOf(wire.B);
        if (Math.Abs(a.X - b.X) < 1e-6 || Math.Abs(a.Y - b.Y) < 1e-6)
        {
            return [a, b];
        }

        bool verticalFirst = wire.A.Component is int c && Components[c].Rotation % 180 != 0;
        return verticalFirst ? [a, (a.X, b.Y), b] : [a, (b.X, a.Y), b];
    }

    /// <summary>Caixa de um componente (para o clique).</summary>
    public Bounds BoxOf(int component)
    {
        CircuitComponent c = Components[component];
        double half = Size * 0.55;
        return c.Rotation % 180 == 0
            ? new Bounds(c.X - Size, c.Y - half, c.X + Size, c.Y + half)
            : new Bounds(c.X - half, c.Y - Size, c.X + half, c.Y + Size);
    }

    public override Bounds Bounds
    {
        get
        {
            Bounds area = Bounds.Empty;
            for (int i = 0; i < Components.Length; i++)
            {
                area = area.Union(BoxOf(i));
            }

            foreach (CircuitWire wire in Wires)
            {
                foreach ((double x, double y) in PathOf(wire))
                {
                    area = area.Union(new Bounds(x, y, x, y));
                }
            }

            return area.IsEmpty ? area : area.Inflate(Size * 0.6);
        }
    }

    /// <summary>Próximo rótulo livre do tipo: R₁, R₂...; amperímetro, voltímetro e terra não têm.</summary>
    public string NextLabel(CircuitPart part)
    {
        string prefix = part switch
        {
            CircuitPart.Resistor => "R",
            CircuitPart.Capacitor => "C",
            CircuitPart.Battery => "ε",
            CircuitPart.Lamp => "L",
            CircuitPart.Switch => "Ch",
            _ => "",
        };
        if (prefix.Length == 0)
        {
            return "";
        }

        int n = Components.Count(c => c.Part == part) + 1;
        return part == CircuitPart.Battery && n == 1 ? prefix : $"{prefix}_{n}";
    }

    public CircuitItem AddComponent(CircuitPart part, double x, double y, int rotation = 0) =>
        With([.. Components, new CircuitComponent(part, x, y, Normalize(rotation), NextLabel(part))], Wires);

    public CircuitItem MoveComponent(int index, double x, double y) =>
        With(Components.SetItem(index, Components[index] with { X = x, Y = y }), Wires);

    public CircuitItem RotateComponent(int index) =>
        With(Components.SetItem(index, Components[index] with { Rotation = Normalize(Components[index].Rotation + 90) }), Wires);

    public CircuitItem RelabelComponent(int index, string label) =>
        With(Components.SetItem(index, Components[index] with { Label = label }), Wires);

    /// <summary>Tira o componente e os fios presos a ele; os índices dos outros são refeitos.</summary>
    public CircuitItem RemoveComponent(int index)
    {
        WireEnd Shift(WireEnd end) => end.Component is int c && c > index ? end with { Component = c - 1 } : end;
        ImmutableArray<CircuitWire> wires =
        [
            .. Wires.Where(w => w.A.Component != index && w.B.Component != index).Select(w => new CircuitWire(Shift(w.A), Shift(w.B))),
        ];
        return With(Components.RemoveAt(index), wires);
    }

    public CircuitItem AddWire(WireEnd a, WireEnd b) => With(Components, [.. Wires, new CircuitWire(a, b)]);

    public CircuitItem RemoveWire(int index) => With(Components, Wires.RemoveAt(index));

    /// <summary>Junta outro circuito a este (para um fio que liga os dois).</summary>
    public CircuitItem Merge(CircuitItem other)
    {
        ArgumentNullException.ThrowIfNull(other);
        int offset = Components.Length;
        WireEnd Shift(WireEnd end) => end.Component is int c ? end with { Component = c + offset } : end;
        return With([.. Components, .. other.Components], [.. Wires, .. other.Wires.Select(w => new CircuitWire(Shift(w.A), Shift(w.B)))]);
    }

    public CircuitItem Restyle(StrokeStyle style) => new(Id, Components, Wires, style, Size, Version + 1);

    public override BoardItem Transform(Transform2D transform)
    {
        double scale = Math.Sqrt(Math.Abs(transform.ScaleX * transform.ScaleY));
        ImmutableArray<CircuitComponent> components = [.. Components.Select(c =>
        {
            (double x, double y) = transform.Apply(c.X, c.Y);
            return c with { X = x, Y = y };
        })];
        ImmutableArray<CircuitWire> wires = [.. Wires.Select(w => new CircuitWire(Apply(w.A), Apply(w.B)))];
        return new CircuitItem(Id, components, wires, Style, Size * scale, Version + 1);

        WireEnd Apply(WireEnd end)
        {
            if (end.Component is not null)
            {
                return end;
            }

            (double x, double y) = transform.Apply(end.X, end.Y);
            return end with { X = x, Y = y };
        }
    }

    public override BoardItem WithId(ItemId id) => new CircuitItem(id, Components, Wires, Style, Size);

    private CircuitItem With(ImmutableArray<CircuitComponent> components, ImmutableArray<CircuitWire> wires) =>
        new(Id, components, wires, Style, Size, Version + 1);

    private static int Normalize(int rotation) => ((rotation % 360) + 360) % 360 / 90 * 90;
}
