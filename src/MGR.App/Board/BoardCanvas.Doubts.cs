using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.App.Board;

public sealed partial class BoardCanvas
{
    internal Rect CorrectionArea(ConvertedExpression expression)
    {
        var area = DoubtParts(expression).FirstOrDefault()?.Box ?? DrawnBounds(expression);
        return new Rect(_viewport.ToScreen(new Point(area.Left, area.Top)),
            _viewport.ToScreen(new Point(area.Right, area.Bottom)));
    }

    private const double DoubtClickSlop = 4;
    private (IPointer Pointer, Point Start, DoubtTarget Target)? _doubtClick;

    internal sealed record DoubtTarget(SymbolTarget Symbol, SymbolHypothesis Hypothesis, Rect Anchor);

    internal event EventHandler<DoubtTarget>? DoubtPanelRequested;

    private void BeginDoubtClick(PointerPressedEventArgs e, Point screen)
    {
        if (e.Pointer.Type == PointerType.Touch || _replay is not null)
        {
            return;
        }

        Point board = _viewport.ToBoard(screen);
        var probe = new Bounds(board.X, board.Y, board.X, board.Y);
        double radius = DoubtClickSlop / _viewport.Scale;
        var hit = (Document?.Expressions ?? [])
            .SelectMany(DoubtParts)
            .Where(part => part.Box.DistanceTo(probe) <= radius)
            .MinBy(part => part.Box.DistanceTo(probe));
        if (hit is not null)
        {
            var anchor = new Rect(_viewport.ToScreen(new Point(hit.Box.Left, hit.Box.Top)),
                _viewport.ToScreen(new Point(hit.Box.Right, hit.Box.Bottom)));
            _doubtClick = (e.Pointer, screen, new DoubtTarget(hit.Symbol, hit.Hypothesis, anchor));
        }
    }

    private void TrackDoubtClick(PointerEventArgs e, Point screen)
    {
        if (_doubtClick is not { } click || click.Pointer != e.Pointer)
        {
            return;
        }

        Point delta = screen - click.Start;
        if ((delta.X * delta.X) + (delta.Y * delta.Y) > DoubtClickSlop * DoubtClickSlop)
        {
            _doubtClick = null;
        }
    }

    private DoubtTarget? FinishDoubtClick(PointerReleasedEventArgs e)
    {
        TrackDoubtClick(e, e.GetPosition(this));
        var click = _doubtClick;
        _doubtClick = null;
        return click is { } pending && pending.Pointer == e.Pointer
            && e.InitialPressMouseButton == MouseButton.Left && Tool is BoardTool.Lasso or BoardTool.Select or BoardTool.Hand
            ? pending.Target
            : null;
    }

    private void RequestDoubtPanel(DoubtTarget? target)
    {
        if (target is not null && _recognition?.DoubtsFor(target.Symbol.Expression)?.Pending.Contains(target.Hypothesis) == true)
        {
            DoubtPanelRequested?.Invoke(this, target);
        }
    }

    private sealed record DoubtPart(Bounds Box, SymbolTarget Symbol, SymbolHypothesis Hypothesis);

    private IEnumerable<DoubtPart> DoubtParts(ConvertedExpression expression)
    {
        if (_recognition?.DoubtsFor(expression) is not { Pending.Count: > 0 } doubts)
        {
            yield break;
        }

        List<SymbolPart> parts = SymbolParts(expression);
        for (int i = 0; i < parts.Count; i++)
        {
            SymbolPart part = parts[i];
            SymbolHypothesis[] members = [.. part.Strokes
                .Select(id => doubts.Symbols.FirstOrDefault(s => s.Strokes.Any(stroke => stroke.Id == id)))
                .OfType<SymbolHypothesis>().Distinct()];
            for (int j = 0; j < members.Length; j++)
            {
                SymbolHypothesis member = members[j];
                if (!doubts.Pending.Contains(member))
                {
                    continue;
                }

                // Um glifo pode reunir traços de mais de um símbolo (por exemplo, o nome de uma função).
                Bounds box = part.Box;
                string reading = part.Text;
                if (members.Length > 1)
                {
                    double width = box.Width / members.Length;
                    box = box with { Left = box.Left + (j * width), Right = box.Left + ((j + 1) * width) };
                    string label = member.BestShape ?? part.Text;
                    reading = part.Text.Length == members.Length
                        ? part.Text[j].ToString()
                        : ShapeMeanings.For(label) is [var meaning, ..] ? meaning : label;
                }

                yield return new DoubtPart(box, new SymbolTarget(expression, reading, member.StrokeIds,
                    i + 1 < parts.Count ? parts[i + 1].Strokes : null, 0, i > 0 ? parts[i - 1].Strokes : null), member);
            }
        }
    }

    private void DrawDoubts(DrawingContext context, ConvertedExpression expression)
    {
        foreach (DoubtPart part in DoubtParts(expression))
        {
            double scale = _viewport.Scale;
            Color paper = ((ISolidColorBrush)Background).Color;
            Color color = ((0.21 * paper.R) + (0.72 * paper.G) + (0.07 * paper.B)) > 150
                ? Color.FromRgb(0x9F, 0x64, 0x13)
                : DoubtColor;
            var pen = new Pen(new SolidColorBrush(color), 1.5 / scale, dashStyle: DashStyle.Dot, lineCap: PenLineCap.Round);
            double y = part.Box.Bottom + (2 / scale);
            context.DrawLine(pen, new Point(part.Box.Left, y), new Point(Math.Max(part.Box.Left + (4 / scale), part.Box.Right), y));
        }
    }
}
