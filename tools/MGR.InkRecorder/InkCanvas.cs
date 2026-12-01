using System.Diagnostics;
using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

using MGR.Core.Geometry;
using MGR.Recognition.Evaluation;
using MGR.Rendering.Ink;

using InkBounds = MGR.Core.Geometry.Bounds;

namespace MGR.InkRecorder;

public sealed class InkCanvas : Control
{
    private static readonly IBrush InkBrush = new SolidColorBrush(Color.Parse("#192638"));
    private static readonly Pen GuidePen = new(new SolidColorBrush(Color.Parse("#D8E0E9")), 1, DashStyle.Dash);
    private static readonly Pen SelectionPen = new(new SolidColorBrush(Color.Parse("#D5E7FA")), 9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IBrush[] GroupBrushes =
    [
        .. new[] { "#115CAA", "#A43D2A", "#26734D", "#7B4098", "#875500", "#00717D",
            "#A62562", "#525A20", "#5148AC", "#94501F", "#32616E", "#683859" }
            .Select(hex => new SolidColorBrush(Color.Parse(hex))),
    ];

    private readonly Stopwatch _clock = new();
    private readonly List<SampleStroke> _strokes = [];
    private List<InkPoint>? _current;
    private IPointer? _pointer;
    private InkAnnotation? _annotation;
    private IReadOnlySet<int> _selected = new HashSet<int>();

    public InkCanvas()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public event EventHandler? StrokesChanged;

    public event EventHandler<int>? StrokeClicked;

    public IReadOnlyList<SampleStroke> Strokes => _strokes;

    internal void UndoStroke()
    {
        if (_strokes.Count > 0)
        {
            _strokes.RemoveAt(_strokes.Count - 1);
            NotifyStrokesChanged();
        }
    }

    internal void Clear()
    {
        _strokes.Clear();
        _current = null;
        _pointer?.Capture(null);
        _pointer = null;
        _clock.Reset();
        NotifyStrokesChanged();
    }

    internal void CompleteActiveStroke()
    {
        IPointer? pointer = _pointer;
        FinishStroke();
        pointer?.Capture(null);
    }

    internal void ShowAnnotation(InkAnnotation? annotation, IReadOnlySet<int> selected)
    {
        _annotation = annotation;
        _selected = selected;
        Cursor = new Cursor(annotation is null ? StandardCursorType.Cross : StandardCursorType.Hand);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_annotation is null)
        {
            double baseline = Bounds.Height * 0.72;
            context.DrawLine(GuidePen, new Point(14, baseline), new Point(Bounds.Width - 14, baseline));
            Pen pen = InkPen(InkBrush);
            foreach (SampleStroke stroke in _strokes)
            {
                DrawStroke(context, pen, stroke.Points, Matrix.Identity);
            }

            if (_current is not null)
            {
                DrawStroke(context, pen, _current, Matrix.Identity);
            }

            return;
        }

        Matrix view = AnnotationView();
        foreach (int index in _selected)
        {
            DrawStroke(context, SelectionPen, _strokes[index].Points, view);
        }

        var labelPositions = new List<Rect>();
        for (int index = 0; index < _annotation.Groups.Count; index++)
        {
            StrokeGroup group = _annotation.Groups[index];
            IBrush brush = GroupBrushes[index % GroupBrushes.Length];
            Pen pen = InkPen(brush);
            InkBounds groupBounds = InkBounds.Empty;
            foreach (int strokeIndex in group.Indices)
            {
                SampleStroke stroke = _strokes[strokeIndex];
                DrawStroke(context, pen, stroke.Points, view);
                groupBounds = groupBounds.Union(InkBounds.FromPoints(stroke.Points));
            }

            Point anchor = view.Transform(new Point(groupBounds.Right, groupBounds.Top));
            string label = group.Label ?? MainWindow.Text("Annotation.Unlabeled");
            labelPositions.Add(DrawLabel(context, brush, anchor, label, labelPositions));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Pointer.Type != PointerType.Mouse || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _pointer is not null)
        {
            return;
        }

        if (_annotation is not null)
        {
            int index = FindStroke(e.GetPosition(this));
            if (index >= 0)
            {
                StrokeClicked?.Invoke(this, index);
            }

            e.Handled = true;
            return;
        }

        long time = 0;
        if (_strokes.Count == 0)
        {
            _clock.Restart();
        }
        else
        {
            time = _clock.ElapsedMilliseconds;
        }

        _current = [CapturePoint(e.GetPosition(this), time)];
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pointer == e.Pointer && _current is not null)
        {
            // Mesma captura da lousa: todos os pontos intermediários do evento.
            long time = _clock.ElapsedMilliseconds;
            foreach (PointerPoint point in e.GetIntermediatePoints(this))
            {
                _current.Add(CapturePoint(point.Position, time));
            }

            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pointer == e.Pointer && _current is not null && e.InitialPressMouseButton == MouseButton.Left)
        {
            _current.Add(CapturePoint(e.GetPosition(this), _clock.ElapsedMilliseconds));
            CompleteActiveStroke();
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        FinishStroke();
    }

    private InkPoint CapturePoint(Point position, long time) =>
        new(Math.Clamp(position.X, 0, Bounds.Width), Math.Clamp(position.Y, 0, Bounds.Height), time);

    private void FinishStroke()
    {
        if (_current is null)
        {
            return;
        }

        string id = (_strokes.Count + 1).ToString(CultureInfo.InvariantCulture);
        _strokes.Add(new SampleStroke(id, [.. _current]));
        _current = null;
        _pointer = null;
        NotifyStrokesChanged();
    }

    private void NotifyStrokesChanged()
    {
        InvalidateVisual();
        StrokesChanged?.Invoke(this, EventArgs.Empty);
    }

    private Matrix AnnotationView()
    {
        const double Margin = 22;
        InkBounds ink = _strokes.Aggregate(InkBounds.Empty, (area, stroke) => area.Union(InkBounds.FromPoints(stroke.Points)));
        if (ink.IsEmpty)
        {
            return Matrix.Identity;
        }

        double scale = Math.Min(1, Math.Min(
            Math.Max(1, Bounds.Width - (2 * Margin)) / Math.Max(1, ink.Width),
            Math.Max(1, Bounds.Height - (2 * Margin)) / Math.Max(1, ink.Height)));
        double x = Math.Clamp(ink.Left, Margin, Math.Max(Margin, Bounds.Width - Margin - (ink.Width * scale)));
        double y = Math.Clamp(ink.Top, Margin, Math.Max(Margin, Bounds.Height - Margin - (ink.Height * scale)));
        return Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x - (ink.Left * scale), y - (ink.Top * scale));
    }

    private int FindStroke(Point position)
    {
        double nearest = 64;
        int hit = -1;
        Matrix view = AnnotationView();
        for (int index = _strokes.Count - 1; index >= 0; index--)
        {
            Point previous = Position(_strokes[index].Points[0], view);
            foreach (InkPoint point in _strokes[index].Points)
            {
                Point current = Position(point, view);
                Vector segment = current - previous;
                Vector offset = position - previous;
                double length = segment.SquaredLength;
                double fraction = length == 0 ? 0 : Math.Clamp(Vector.Dot(offset, segment) / length, 0, 1);
                double distance = (offset - (segment * fraction)).SquaredLength;
                if (distance < nearest)
                {
                    nearest = distance;
                    hit = index;
                }

                previous = current;
            }
        }

        return hit;
    }

    private Rect DrawLabel(DrawingContext context, IBrush brush, Point anchor, string label, List<Rect> occupied)
    {
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 13, brush)
        {
            MaxTextWidth = 150,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        double width = text.Width + 10;
        double height = text.Height + 4;
        double x = anchor.X + width + 8 < Bounds.Width ? anchor.X + 5 : Math.Max(2, anchor.X - width - 6);
        double y = Math.Clamp(anchor.Y - height - 4, 2, Math.Max(2, Bounds.Height - height - 2));
        var rect = new Rect(x, y, width, height);
        while (rect.Bottom + height + 2 < Bounds.Height && occupied.Any(other => other.Intersects(rect)))
        {
            rect = rect.Translate(new Vector(0, height + 2));
        }

        context.DrawRectangle(Brushes.White, new Pen(brush, 1), rect, 4, 4);
        context.DrawText(text, new Point(rect.X + 5, rect.Y + 2));
        return rect;
    }

    private static Pen InkPen(IBrush brush) => new(brush, 2.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private static Point Position(InkPoint point, Matrix view) => view.Transform(new Point(point.X, point.Y));

    /// <summary>
    /// Mesmo traço liso da lousa (contorno do perfect-freehand), para a escrita gravada ser feita com a
    /// mesma aparência do app. A largura acompanha a escala da visão de anotação.
    /// </summary>
    private static void DrawStroke(DrawingContext context, Pen pen, IReadOnlyList<InkPoint> points, Matrix view)
    {
        double scale = Math.Max(Math.Abs(view.M11), 0.01);
        IReadOnlyList<(double X, double Y)> outline = StrokeOutline.Outline(points, new StrokeOutlineOptions
        {
            Size = pen.Thickness / scale,
            Thinning = 0.1,
            Smoothing = 0.5,
            Streamline = 0.5,
        });
        if (outline.Count < 3)
        {
            return;
        }

        Point At(int i) => view.Transform(new Point(outline[i % outline.Count].X, outline[i % outline.Count].Y));
        Point Mid(int i) => (At(i) + At(i + 1)) / 2;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext path = geometry.Open())
        {
            path.BeginFigure(Mid(0), true);
            for (int i = 1; i <= outline.Count; i++)
            {
                path.QuadraticBezierTo(At(i), Mid(i));
            }

            path.EndFigure(true);
        }

        context.DrawGeometry(pen.Brush, null, geometry);
    }
}