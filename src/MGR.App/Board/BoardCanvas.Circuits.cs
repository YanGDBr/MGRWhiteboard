using Avalonia;
using Avalonia.Media;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Items;
using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>
/// Ferramenta Circuitos: um clique põe o componente escolhido (perto de um circuito, entra nele); clicar
/// num componente o gira; arrastar o move, e os fios presos acompanham. No modo Fio, arrastar de um
/// terminal a outro liga os dois com cantos retos (e junta dois circuitos, se for o caso). Clique direito
/// num componente ou fio: girar, rótulo, remover.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Distância de encaixe num terminal, em pixels da tela.</summary>
    private const double TerminalReach = 12;

    /// <summary>Componente que a ferramenta põe; nenhum quer dizer o modo Fio.</summary>
    public CircuitPart? CircuitChoice { get; set; } = CircuitPart.Resistor;

    /// <summary>Clique direito num componente (índice) ou num fio (índice) de um circuito.</summary>
    public event EventHandler<(ItemId Circuit, int? Component, int? Wire)>? CircuitContextRequested;

    private (ItemId Circuit, int Component, Point Start, bool Moved)? _circuitDrag;
    private Point _circuitDragNow;
    private (WireEnd End, ItemId? Circuit, Point Position)? _wireStart;
    private Point _wireEnd;

    private static IEnumerable<CircuitItem> Circuits(BoardDocument document) => document.Items.OfType<CircuitItem>().Reverse();

    private (CircuitItem Circuit, int Component)? ComponentAt(BoardDocument document, Point p)
    {
        double tolerance = 4 / _viewport.Scale;
        foreach (CircuitItem circuit in Circuits(document))
        {
            for (int i = circuit.Components.Length - 1; i >= 0; i--)
            {
                if (circuit.BoxOf(i).Inflate(tolerance).Contains(p.X, p.Y))
                {
                    return (circuit, i);
                }
            }
        }

        return null;
    }

    private (CircuitItem Circuit, int Component, int Terminal)? TerminalAt(BoardDocument document, Point p)
    {
        double reach = TerminalReach / _viewport.Scale;
        (CircuitItem, int, int)? best = null;
        double bestDistance = reach;
        foreach (CircuitItem circuit in Circuits(document))
        {
            for (int c = 0; c < circuit.Components.Length; c++)
            {
                for (int t = 0; t < CircuitItem.TerminalCount(circuit.Components[c].Part); t++)
                {
                    (double x, double y) = circuit.TerminalOf(c, t);
                    double distance = Math.Sqrt(Square(x - p.X) + Square(y - p.Y));
                    if (distance <= bestDistance)
                    {
                        best = (circuit, c, t);
                        bestDistance = distance;
                    }
                }
            }
        }

        return best;
    }

    private (CircuitItem Circuit, int Wire)? WireAt(BoardDocument document, Point p)
    {
        double tolerance = PickTolerance / _viewport.Scale;
        foreach (CircuitItem circuit in Circuits(document))
        {
            for (int w = 0; w < circuit.Wires.Length; w++)
            {
                IReadOnlyList<(double X, double Y)> path = circuit.PathOf(circuit.Wires[w]);
                for (int i = 1; i < path.Count; i++)
                {
                    if (SegmentDistance(path[i - 1], path[i], p) <= tolerance)
                    {
                        return (circuit, w);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Circuito perto do ponto (para um componente novo entrar nele).</summary>
    private CircuitItem? CircuitNear(BoardDocument document, Point p) =>
        Circuits(document).FirstOrDefault(c => c.Bounds.Inflate(40 / _viewport.Scale).Contains(p.X, p.Y));

    private static Point SnapCircuit(Point p) => new(Math.Round(p.X / 10) * 10, Math.Round(p.Y / 10) * 10);

    private void PressCircuit(BoardDocument document, Point board)
    {
        if (ComponentAt(document, board) is { } hit && CircuitChoice is not null)
        {
            _circuitDrag = (hit.Circuit.Id, hit.Component, board, false);
            _circuitDragNow = board;
            return;
        }

        if (CircuitChoice is null)
        {
            // Modo Fio: começa num terminal ou num ponto solto.
            if (TerminalAt(document, board) is { } terminal)
            {
                (double x, double y) = terminal.Circuit.TerminalOf(terminal.Component, terminal.Terminal);
                _wireStart = (WireEnd.On(terminal.Component, terminal.Terminal), terminal.Circuit.Id, new Point(x, y));
            }
            else
            {
                Point at = SnapCircuit(board);
                _wireStart = (WireEnd.At(at.X, at.Y), CircuitNear(document, board)?.Id, at);
            }

            _wireEnd = _wireStart.Value.Position;
            return;
        }

        Point center = SnapCircuit(board);
        if (CircuitNear(document, board) is { } near)
        {
            _history!.Execute(DocumentCommands.ReplaceItem(document, near.Id, near.AddComponent(CircuitChoice.Value, center.X, center.Y), "Adicionar componente"));
        }
        else
        {
            var circuit = new CircuitItem(ItemId.New(), [], [], PenStyle with { Width = Math.Min(PenStyle.Width, 2) * Math.Sqrt(DiagramFactor) }, CircuitItem.DefaultSize * DiagramFactor);
            _history!.Execute(DocumentCommands.AddItem(circuit.AddComponent(CircuitChoice.Value, center.X, center.Y)));
        }
    }

    private bool MoveCircuit(Point board)
    {
        if (_circuitDrag is { } drag)
        {
            _circuitDragNow = board;
            if (!drag.Moved && (Math.Abs(board.X - drag.Start.X) + Math.Abs(board.Y - drag.Start.Y)) * _viewport.Scale > 4)
            {
                _circuitDrag = drag with { Moved = true };
            }

            InvalidateVisual();
            return true;
        }

        if (_wireStart is not null)
        {
            _wireEnd = board;
            InvalidateVisual();
            return true;
        }

        return false;
    }

    private bool ReleaseCircuit(BoardDocument document)
    {
        if (_circuitDrag is { } drag)
        {
            _circuitDrag = null;
            if (document.FindItem(drag.Circuit) is CircuitItem circuit)
            {
                CircuitItem changed = drag.Moved ? MovedComponent(circuit, drag) : circuit.RotateComponent(drag.Component);
                _history!.Execute(DocumentCommands.ReplaceItem(document, circuit.Id, changed, drag.Moved ? "Mover componente" : "Girar componente"));
            }

            InvalidateVisual();
            return true;
        }

        if (_wireStart is { } start)
        {
            _wireStart = null;
            FinishWire(document, start, _wireEnd);
            InvalidateVisual();
            return true;
        }

        return false;
    }

    private CircuitItem MovedComponent(CircuitItem circuit, (ItemId Circuit, int Component, Point Start, bool Moved) drag)
    {
        CircuitComponent c = circuit.Components[drag.Component];
        Point to = SnapCircuit(new Point(c.X + (_circuitDragNow.X - drag.Start.X), c.Y + (_circuitDragNow.Y - drag.Start.Y)));
        return circuit.MoveComponent(drag.Component, to.X, to.Y);
    }

    /// <summary>Termina o fio: no terminal mais perto do fim (ou num ponto solto), juntando circuitos se preciso.</summary>
    private void FinishWire(BoardDocument document, (WireEnd End, ItemId? Circuit, Point Position) start, Point endPoint)
    {
        WireEnd end;
        ItemId? endCircuit;
        if (TerminalAt(document, endPoint) is { } terminal)
        {
            end = WireEnd.On(terminal.Component, terminal.Terminal);
            endCircuit = terminal.Circuit.Id;
        }
        else
        {
            Point at = SnapCircuit(endPoint);
            end = WireEnd.At(at.X, at.Y);
            endCircuit = CircuitNear(document, endPoint)?.Id;
        }

        if ((Math.Abs(endPoint.X - start.Position.X) + Math.Abs(endPoint.Y - start.Position.Y)) * _viewport.Scale < 6)
        {
            return;
        }

        CircuitItem? a = start.Circuit is ItemId ia ? document.FindItem(ia) as CircuitItem : null;
        CircuitItem? b = endCircuit is ItemId ib ? document.FindItem(ib) as CircuitItem : null;
        if (a is null && b is null)
        {
            var circuit = new CircuitItem(ItemId.New(), [], [], PenStyle with { Width = Math.Min(PenStyle.Width, 2) * Math.Sqrt(DiagramFactor) }, CircuitItem.DefaultSize * DiagramFactor);
            _history!.Execute(DocumentCommands.AddItem(circuit.AddWire(start.End, end)));
        }
        else if (a is null || b is null || a.Id == b.Id)
        {
            CircuitItem target = (a ?? b)!;
            _history!.Execute(DocumentCommands.ReplaceItem(document, target.Id, target.AddWire(start.End, end), "Ligar fio"));
        }
        else
        {
            // Fio entre dois circuitos: o segundo entra no primeiro (os índices dele andam).
            WireEnd shifted = end.Component is int c ? end with { Component = c + a.Components.Length } : end;
            CircuitItem merged = a.Merge(b).AddWire(start.End, shifted);
            _history!.Execute(DocumentCommands.ReplaceItems(document, [a.Id, b.Id], merged, "Ligar fio"));
        }
    }

    /// <summary>O circuito como deve aparecer agora (com o componente sendo arrastado no lugar novo).</summary>
    private CircuitItem CircuitPreview(CircuitItem circuit) =>
        _circuitDrag is { Moved: true } drag && drag.Circuit == circuit.Id ? MovedComponent(circuit, drag) : circuit;

    private bool RequestCircuitContext(BoardDocument document, Point board)
    {
        if (ComponentAt(document, board) is { } component)
        {
            CircuitContextRequested?.Invoke(this, (component.Circuit.Id, component.Component, null));
            return true;
        }

        if (WireAt(document, board) is { } wire)
        {
            CircuitContextRequested?.Invoke(this, (wire.Circuit.Id, null, wire.Wire));
            return true;
        }

        return false;
    }

    private void DrawCircuitPreview(DrawingContext context, BoardDocument document)
    {
        if (Tool != BoardTool.Circuit)
        {
            return;
        }

        // Terminais visíveis para ligar os fios.
        var hollow = new Pen(AccentBrush, 1.2 / _viewport.Scale);
        foreach (CircuitItem circuit in Circuits(document))
        {
            CircuitItem shown = CircuitPreview(circuit);
            for (int c = 0; c < shown.Components.Length; c++)
            {
                for (int t = 0; t < CircuitItem.TerminalCount(shown.Components[c].Part); t++)
                {
                    (double x, double y) = shown.TerminalOf(c, t);
                    context.DrawEllipse(null, hollow, new Point(x, y), 3 / _viewport.Scale, 3 / _viewport.Scale);
                }
            }
        }

        if (_wireStart is { } start)
        {
            var dashed = new Pen(AccentBrush, 1.5 / _viewport.Scale, new DashStyle([4, 3], 0));
            Point end = TerminalAt(document, _wireEnd) is { } t ? ToPoint(t.Circuit.TerminalOf(t.Component, t.Terminal)) : SnapCircuit(_wireEnd);
            var corner = new Point(end.X, start.Position.Y);
            context.DrawLine(dashed, start.Position, corner);
            context.DrawLine(dashed, corner, end);
        }
    }

    private static Point ToPoint((double X, double Y) p) => new(p.X, p.Y);

    /// <summary>Desenha o circuito: fios, componentes, rótulos e os pontos de junção.</summary>
    internal static void DrawCircuit(DrawingContext context, CircuitItem circuit, IBrush brush)
    {
        var pen = new Pen(brush, circuit.Style.Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var ends = new Dictionary<(long, long), int>();
        void Count((double X, double Y) p)
        {
            (long, long) key = ((long)Math.Round(p.X * 2), (long)Math.Round(p.Y * 2));
            ends[key] = ends.GetValueOrDefault(key) + 1;
        }

        foreach (CircuitWire wire in circuit.Wires)
        {
            IReadOnlyList<(double X, double Y)> path = circuit.PathOf(wire);
            for (int i = 1; i < path.Count; i++)
            {
                context.DrawLine(pen, ToPoint(path[i - 1]), ToPoint(path[i]));
            }

            Count(path[0]);
            Count(path[^1]);
            if (wire.A.Component is not null)
            {
                Count(path[0]);
            }

            if (wire.B.Component is not null)
            {
                Count(path[^1]);
            }
        }

        for (int i = 0; i < circuit.Components.Length; i++)
        {
            DrawComponent(context, circuit, circuit.Components[i], pen, brush);
        }

        // Junção: três ou mais fios (ou fios e um terminal) no mesmo ponto.
        foreach (((long x, long y), int count) in ends)
        {
            int wires = count;
            if (wires >= 3)
            {
                context.DrawEllipse(brush, null, new Point(x / 2.0, y / 2.0), circuit.Style.Width * 1.8, circuit.Style.Width * 1.8);
            }
        }
    }

    private static void DrawComponent(DrawingContext context, CircuitItem circuit, CircuitComponent c, Pen pen, IBrush brush)
    {
        double s = circuit.Size;
        Point P(double x, double y) => ToPoint(CircuitItem.Turn(c, x * s, y * s));
        void Line(double x1, double y1, double x2, double y2) => context.DrawLine(pen, P(x1, y1), P(x2, y2));
        void Circle(double r) => context.DrawEllipse(null, pen, P(0, 0), r * s, r * s);

        switch (c.Part)
        {
            case CircuitPart.Resistor:
                Line(-1, 0, -0.6, 0);
                Line(0.6, 0, 1, 0);
                double[] xs = [-0.6, -0.5, -0.3, -0.1, 0.1, 0.3, 0.5, 0.6];
                for (int i = 1; i < xs.Length; i++)
                {
                    double y1 = i == 1 ? 0 : (i % 2 == 0 ? -0.28 : 0.28), y2 = i == xs.Length - 1 ? 0 : (i % 2 == 1 ? -0.28 : 0.28);
                    Line(xs[i - 1], y1, xs[i], y2);
                }

                break;
            case CircuitPart.Capacitor:
                Line(-1, 0, -0.12, 0);
                Line(0.12, 0, 1, 0);
                Line(-0.12, -0.45, -0.12, 0.45);
                Line(0.12, -0.45, 0.12, 0.45);
                break;
            case CircuitPart.Battery:
                Line(-1, 0, -0.1, 0);
                Line(0.1, 0, 1, 0);
                Line(-0.1, -0.5, -0.1, 0.5);
                context.DrawLine(new Pen(brush, pen.Thickness * 2.2), P(0.1, -0.25), P(0.1, 0.25));
                Line(-0.42, -0.42, -0.26, -0.42);
                Line(-0.34, -0.5, -0.34, -0.34);
                break;
            case CircuitPart.Lamp:
                Line(-1, 0, -0.45, 0);
                Line(0.45, 0, 1, 0);
                Circle(0.45);
                Line(-0.32, -0.32, 0.32, 0.32);
                Line(-0.32, 0.32, 0.32, -0.32);
                break;
            case CircuitPart.Switch:
                Line(-1, 0, -0.45, 0);
                Line(0.45, 0, 1, 0);
                Line(-0.45, 0, 0.4, -0.4);
                context.DrawEllipse(brush, null, P(-0.45, 0), pen.Thickness * 1.3, pen.Thickness * 1.3);
                context.DrawEllipse(brush, null, P(0.45, 0), pen.Thickness * 1.3, pen.Thickness * 1.3);
                break;
            case CircuitPart.Ammeter or CircuitPart.Voltmeter:
                Line(-1, 0, -0.45, 0);
                Line(0.45, 0, 1, 0);
                Circle(0.45);
                FormattedText letter = AvaloniaGlyphMeasurer.Format(c.Part == CircuitPart.Ammeter ? "A" : "V", s * 0.55, GlyphStyle.Upright, brush);
                Point center = P(0, 0);
                context.DrawText(letter, new Point(center.X - (letter.Width / 2), center.Y - (letter.Height / 2)));
                break;
            case CircuitPart.Ground:
                Line(0, -0.6, 0, 0);
                Line(-0.36, 0, 0.36, 0);
                Line(-0.22, 0.16, 0.22, 0.16);
                Line(-0.09, 0.32, 0.09, 0.32);
                break;
        }

        if (c.Label.Length > 0)
        {
            // Rótulo do lado de cima (ou à esquerda, no componente em pé).
            (string main, string sub) = SplitLabel(c.Label);
            double k = s / CircuitItem.DefaultSize;
            Point at = c.Rotation % 180 == 0 ? new Point(c.X - (s * 0.2), c.Y - (s * 0.62) - (16 * k)) : new Point(c.X + (s * 0.55), c.Y - (9 * k));
            DrawLabel(context, main, sub, at, brush, 16 * k);
        }
    }
}
