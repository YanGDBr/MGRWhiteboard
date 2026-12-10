using System.Globalization;

using Avalonia;
using Avalonia.Media;

using MGR.Core.Items;
using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>
/// Vetores e marcas de ângulo. O rótulo do vetor sai em itálico com a setinha em cima (e o índice depois
/// de "_" embaixo); a decomposição mostra as componentes tracejadas e o ângulo com a horizontal.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Vetor recém-desenhado (para a janela pedir o rótulo).</summary>
    public event EventHandler<VectorItem>? VectorPlaced;

    private const double LabelSize = 18;

    internal static void DrawVector(DrawingContext context, VectorItem vector, IBrush brush)
    {
        var start = new Point(vector.Start.X, vector.Start.Y);
        var end = new Point(vector.End.X, vector.End.Y);
        var pen = new Pen(brush, vector.Style.Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        double k = vector.Size;
        DrawArrow(context, pen, start, end, k);
        (string main, string sub) = SplitLabel(vector.Label);

        Vector direction = end - start;
        double length = Math.Max(1e-9, Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y)));
        if (vector.ShowComponents)
        {
            var dashed = new Pen(brush, Math.Max(1, vector.Style.Width * 0.7), new DashStyle([4, 3], 0), lineCap: PenLineCap.Round);
            var thin = new Pen(brush, 1, new DashStyle([2, 3], 0));
            var xTip = new Point(end.X, start.Y);
            var yTip = new Point(start.X, end.Y);
            if (Math.Abs(direction.X) > 2)
            {
                DrawArrow(context, dashed, start, xTip, k);
                context.DrawLine(thin, end, xTip);
                DrawLabel(context, main, sub + "x", new Point((start.X + xTip.X) / 2, start.Y + ((direction.Y > 0 ? -22 : 6) * k)), brush, LabelSize * 0.85 * k);
            }

            if (Math.Abs(direction.Y) > 2)
            {
                DrawArrow(context, dashed, start, yTip, k);
                context.DrawLine(thin, end, yTip);
                DrawLabel(context, main, sub + "y", new Point(start.X + ((direction.X > 0 ? -30 : 8) * k), (start.Y + yTip.Y) / 2), brush, LabelSize * 0.85 * k);
            }

            // Ângulo com a horizontal, do lado para onde o vetor aponta.
            double toward = direction.X >= 0 ? 0 : 180;
            double angle = Math.Atan2(-direction.Y, direction.X) * 180 / Math.PI;
            DrawArc(context, new Pen(brush, 1.2 * k), start, Math.Min(30 * k, length * 0.4), toward, angle);
            double sweep = Math.Abs(Math.IEEERemainder(angle - toward, 360));
            DrawAngleLabel(context, start, Math.Min(30 * k, length * 0.4) + (14 * k), toward, angle, $"θ = {sweep.ToString("0", CultureInfo.InvariantCulture)}°", brush, k);
        }

        // Rótulo ao lado do meio da seta, do lado de cima (ou da esquerda, numa seta vertical).
        var normal = new Vector(direction.Y / length, -direction.X / length);
        if (normal.Y > 0 || (Math.Abs(normal.Y) < 1e-6 && normal.X > 0))
        {
            normal = -normal;
        }

        Point middle = start + (direction / 2) + (normal * 20 * k);
        DrawLabel(context, main, sub, new Point(middle.X - (6 * k), middle.Y - (LabelSize * k / 2)), brush, LabelSize * k, arrow: true);
    }

    internal static void DrawAngle(DrawingContext context, AngleItem angle, IBrush brush)
    {
        var vertex = new Point(angle.Vertex.X, angle.Vertex.Y);
        var pen = new Pen(brush, Math.Max(1, angle.Style.Width * 0.6), lineCap: PenLineCap.Round);
        if (Math.Abs(angle.Degrees - 90) < 0.5)
        {
            // Ângulo reto: o quadradinho.
            double side = angle.Radius * 0.45;
            Point a = vertex + (Direction(angle.FromDegrees) * side), b = vertex + (Direction(angle.ToDegrees) * side);
            context.DrawLine(pen, a, a + (b - vertex));
            context.DrawLine(pen, b, a + (b - vertex));
            return;
        }

        DrawArc(context, pen, vertex, angle.Radius, angle.FromDegrees, angle.ToDegrees);
        string degrees = angle.ShowDegrees ? $"{angle.Degrees.ToString("0", CultureInfo.InvariantCulture)}°" : "";
        string text = angle.Label.Length > 0 && degrees.Length > 0 ? $"{angle.Label} = {degrees}" : angle.Label + degrees;
        if (text.Length > 0)
        {
            DrawAngleLabel(context, vertex, angle.Radius + (14 * angle.Size), angle.FromDegrees, angle.ToDegrees, text, brush, angle.Size);
        }
    }

    /// <summary>Direção na tela de um ângulo em graus anti-horários (o y da tela cresce para baixo).</summary>
    private static Vector Direction(double degrees) => new(Math.Cos(degrees * Math.PI / 180), -Math.Sin(degrees * Math.PI / 180));

    /// <summary>Arco do menor ângulo entre as duas direções.</summary>
    private static void DrawArc(DrawingContext context, Pen pen, Point center, double radius, double fromDegrees, double toDegrees)
    {
        double sweep = Math.IEEERemainder(toDegrees - fromDegrees, 360);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            const int Steps = 32;
            for (int i = 0; i <= Steps; i++)
            {
                Point p = center + (Direction(fromDegrees + (sweep * i / Steps)) * radius);
                if (i == 0)
                {
                    g.BeginFigure(p, false);
                }
                else
                {
                    g.LineTo(p);
                }
            }

            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }

    private static void DrawAngleLabel(DrawingContext context, Point center, double distance, double fromDegrees, double toDegrees, string text, IBrush brush, double size = 1)
    {
        double middle = fromDegrees + (Math.IEEERemainder(toDegrees - fromDegrees, 360) / 2);
        Point at = center + (Direction(middle) * distance);
        FormattedText label = AvaloniaGlyphMeasurer.Format(text, 14 * size, GlyphStyle.Upright, brush);
        context.DrawText(label, new Point(at.X - (label.Width / 2), at.Y - (label.Height / 2)));
    }

    private static void DrawArrow(DrawingContext context, Pen pen, Point from, Point to, double size = 1)
    {
        context.DrawLine(pen, from, to);
        Vector direction = to - from;
        double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
        if (length < 1e-6)
        {
            return;
        }

        Vector unit = direction / length;
        double head = Math.Clamp(0.18 * length, 7 * size, 14 * size);
        var normal = new Vector(-unit.Y, unit.X);
        context.DrawLine(pen, to, to - (unit * head) + (normal * head * 0.5));
        context.DrawLine(pen, to, to - (unit * head) - (normal * head * 0.5));
    }

    /// <summary>"F_1" vira ("F", "1"): o resto depois de "_" é o índice.</summary>
    private static (string Main, string Sub) SplitLabel(string label)
    {
        int underscore = label.IndexOf('_', StringComparison.Ordinal);
        return underscore < 0 ? (label, "") : (label[..underscore], label[(underscore + 1)..].Trim('{', '}'));
    }

    /// <summary>Rótulo em itálico, com índice embaixo e, para vetores, a setinha em cima da letra.</summary>
    private static void DrawLabel(DrawingContext context, string main, string sub, Point topLeft, IBrush brush, double size, bool arrow = false)
    {
        if (main.Length == 0)
        {
            return;
        }

        FormattedText letter = AvaloniaGlyphMeasurer.Format(main, size, GlyphStyle.Italic, brush);
        double baseline = topLeft.Y + (size * 0.95);
        context.DrawText(letter, new Point(topLeft.X, baseline - letter.Baseline));
        double right = topLeft.X + letter.WidthIncludingTrailingWhitespace;
        if (sub.Length > 0)
        {
            FormattedText index = AvaloniaGlyphMeasurer.Format(sub, size * 0.62, GlyphStyle.Upright, brush);
            context.DrawText(index, new Point(right, baseline + (size * 0.18) - index.Baseline));
        }

        if (arrow)
        {
            var pen = new Pen(brush, 1.2, lineCap: PenLineCap.Round);
            double y = baseline - (size * 0.82);
            double left = topLeft.X + (size * 0.1), tip = right + (size * 0.08);
            context.DrawLine(pen, new Point(left, y), new Point(tip, y));
            context.DrawLine(pen, new Point(tip, y), new Point(tip - (size * 0.18), y - (size * 0.12)));
            context.DrawLine(pen, new Point(tip, y), new Point(tip - (size * 0.18), y + (size * 0.12)));
        }
    }
}
