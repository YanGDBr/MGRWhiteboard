using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

using MGR.App.Board;
using MGR.Core.Geometry;
using MGR.Rendering.Ink;

namespace MGR.App;

/// <summary>
/// Prévia do estilo do traço nas Preferências: uma escrita cursiva de exemplo, com a caneta mais lenta
/// nas voltas (para mostrar onde o traço engrossa) e um pouco de tremor de mouse (para o estabilizador).
/// </summary>
public sealed class InkPreview : Control
{
    private static readonly IReadOnlyList<InkPoint> Sample = BuildSample();

    private InkLook _look = InkLook.Smooth;
    private double _stabilizer = 0.5;
    private InkCurve _curve = InkCurve.Automatic;

    public InkCurve Curve
    {
        get => _curve;
        set
        {
            _curve = value;
            InvalidateVisual();
        }
    }

    public InkLook Look
    {
        get => _look;
        set
        {
            _look = value;
            InvalidateVisual();
        }
    }

    public double Stabilizer
    {
        get => _stabilizer;
        set
        {
            _stabilizer = value;
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsFinite(availableSize.Width) ? availableSize.Width : 420, double.IsFinite(Height) ? Height : 70);

    public override void Render(DrawingContext context)
    {
        IBrush ink = new SolidColorBrush(ActualThemeVariant == ThemeVariant.Dark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30));
        // O exemplo ocupa 0..330 × 0..70: cabe na largura e na altura, centrado.
        double scale = Math.Min(Math.Min(1.4, Bounds.Width / 330), Bounds.Height / 70);
        double dx = (Bounds.Width - (330 * scale)) / 2, dy = (Bounds.Height - (70 * scale)) / 2;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(dx, dy)))
        {
            context.DrawGeometry(ink, null, InkGeometry.Build(Sample, 3, finished: true, _look, _stabilizer, _curve));
        }
    }

    /// <summary>Laços cursivos da esquerda para a direita, mais lentos no alto e embaixo, com tremor.</summary>
    private static List<InkPoint> BuildSample()
    {
        var points = new List<InkPoint>();
        var random = new Random(7);
        long time = 0;
        for (int i = 0; i <= 260; i++)
        {
            double t = i / 260.0;
            double phase = t * 2 * Math.PI * 4.5;
            double x = 24 + (280 * t) - (20 * Math.Sin(phase));
            double y = 34 - (17 * Math.Cos(phase)) + ((random.NextDouble() - 0.5) * 2.2);
            time += (long)(7 + (4 * Math.Abs(Math.Sin(phase))));
            points.Add(new InkPoint(x, y, time));
        }

        return points;
    }
}
