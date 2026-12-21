using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;

using MGR.Core.Geometry;

namespace MGR.App.Board;

/// <summary>
/// Pequena área de desenho para cadastrar e testar exemplos de caligrafia. Em modo somente
/// leitura, mostra um desenho já salvo ajustado ao tamanho do controle (miniatura).
/// </summary>
public sealed class InkPad : Control
{
    private readonly List<List<InkPoint>> _strokes = [];
    private List<InkPoint>? _current;
    private IPointer? _writer;

    public InkPad()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    /// <summary>Disparado quando um traço termina ou o desenho é limpo.</summary>
    public event EventHandler? StrokesChanged;

    public bool IsReadOnly { get; set; }

    public IReadOnlyList<IReadOnlyList<InkPoint>> Strokes => _strokes;

    public bool IsEmpty => _strokes.Count == 0;

    public void Clear()
    {
        _strokes.Clear();
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetStrokes(IEnumerable<IEnumerable<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        _strokes.Clear();
        _strokes.AddRange(strokes.Select(s => s.ToList()));
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    public override void Render(DrawingContext context)
    {
        bool dark = ActualThemeVariant == ThemeVariant.Dark;
        IBrush background = new SolidColorBrush(dark ? Color.FromRgb(0x22, 0x27, 0x34) : Colors.White);
        IBrush ink = new SolidColorBrush(dark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30));
        IBrush guide = new SolidColorBrush(dark ? Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x30, 0x1F, 0x24, 0x30));
        var rect = new Rect(Bounds.Size);
        context.DrawRectangle(background, new Pen(guide, 1), rect.Deflate(0.5), 6, 6);

        if (!IsReadOnly)
        {
            // Linha de base de referência, como numa folha pautada.
            double baseline = Bounds.Height * 0.72;
            context.DrawLine(new Pen(guide, 1, DashStyle.Dash), new Point(12, baseline), new Point(Bounds.Width - 12, baseline));
        }

        Matrix transform = IsReadOnly ? FitTransform() : Matrix.Identity;
        using (context.PushTransform(transform))
        {
            // Mesmo traço liso da lousa; nas miniaturas a largura compensa a escala.
            double width = IsReadOnly ? 2.5 / Math.Max(transform.M11, 0.01) : 2.5;
            foreach (List<InkPoint> stroke in _strokes)
            {
                context.DrawGeometry(ink, null, InkGeometry.Build(stroke, width, finished: true));
            }

            if (_current is not null)
            {
                context.DrawGeometry(ink, null, InkGeometry.Build(_current, width, finished: false));
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        TabletInput.PrioritizePen(_writer, e.Pointer);
        PointerPoint contact = e.GetCurrentPoint(this);
        if (IsReadOnly || _writer is not null || TabletInput.BlockTouch(this, e.Pointer)
            || (!contact.Properties.IsLeftButtonPressed && e.Pointer.Type != PointerType.Pen)
            || TabletInput.IsEraser(contact) || contact.Properties.IsBarrelButtonPressed || contact.Properties.IsRightButtonPressed)
        {
            return;
        }

        _writer = e.Pointer;
        Point p = contact.Position;
        _current = [new InkPoint(p.X, p.Y, (long)e.Timestamp, TabletInput.Pressure(contact, TabletInput.UsePressure(this, e.Pointer)))];
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_current is null || e.Pointer != _writer)
        {
            return;
        }

        // Mesma captura da lousa: todos os pontos intermediários do evento, para que os exemplos
        // pessoais tenham a mesma densidade de pontos da escrita que eles vão reconhecer.
        foreach (PointerPoint point in e.GetIntermediatePoints(this))
        {
            _current.Add(new InkPoint(point.Position.X, point.Position.Y, (long)e.Timestamp,
                TabletInput.Pressure(point, _current[0].Pressure.HasValue)));
        }

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_current is null || e.Pointer != _writer)
        {
            return;
        }

        if (e.Pointer.Type == PointerType.Pen)
        {
            Point end = e.GetPosition(this);
            InkPoint last = _current[^1];
            if (Math.Abs(end.X - last.X) + Math.Abs(end.Y - last.Y) >= 0.75)
            {
                _current.Add(new InkPoint(end.X, end.Y, Math.Max(last.TimestampMs, (long)e.Timestamp), last.Pressure));
            }
        }

        _writer = null;
        e.Pointer.Capture(null);
        _strokes.Add(_current);
        _current = null;
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_writer == e.Pointer)
        {
            _writer = null;
            _current = null;
            InvalidateVisual();
        }
    }

    private Matrix FitTransform()
    {
        MGR.Core.Geometry.Bounds b = _strokes.Aggregate(MGR.Core.Geometry.Bounds.Empty, (acc, s) => acc.Union(MGR.Core.Geometry.Bounds.FromPoints(s)));
        if (b.IsEmpty)
        {
            return Matrix.Identity;
        }

        const double Margin = 8;
        double scale = Math.Min(
            (Bounds.Width - (2 * Margin)) / Math.Max(b.Width, 1),
            (Bounds.Height - (2 * Margin)) / Math.Max(b.Height, 1));
        double offsetX = ((Bounds.Width - (b.Width * scale)) / 2) - (b.Left * scale);
        double offsetY = ((Bounds.Height - (b.Height * scale)) / 2) - (b.Top * scale);
        return Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY);
    }
}
