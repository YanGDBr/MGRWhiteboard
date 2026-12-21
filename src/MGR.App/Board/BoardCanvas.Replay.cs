using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.App.Board;

/// <summary>
/// Rever a resolução: os traços escolhidos somem e são reescritos na ordem em que foram feitos, no ritmo
/// original (pausas longas encurtadas), mostrando o manuscrito por baixo das fórmulas convertidas. Só da
/// tela: qualquer mudança na lousa encerra a revisão.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Pausa entre um traço e o seguinte, em milissegundos (no 1×).</summary>
    private const double ReplayGap = 160;

    private ReplayState? _replay;
    private DispatcherTimer? _replayTimer;

    /// <summary>Começou, pausou, mudou de velocidade ou terminou a revisão.</summary>
    public event EventHandler? ReplayChanged;

    internal bool IsReplaying => _replay is not null;

    internal bool ReplayPaused => _replay?.Paused ?? false;

    internal double ReplaySpeed => _replay?.Speed ?? 1;

    /// <summary>Quanto da revisão já passou, de 0 a 1.</summary>
    internal double ReplayProgress => _replay is null ? 0 : Math.Clamp(_replay.Elapsed / _replay.Total, 0, 1);

    /// <summary>Começa a rever os traços dados (ou todos, se nenhum), na ordem em que foram desenhados.</summary>
    internal bool StartReplay(IEnumerable<StrokeId> strokeIds)
    {
        if (Document is not { } document)
        {
            return false;
        }

        var wanted = strokeIds.ToHashSet();
        List<Stroke> strokes = [.. document.Strokes.Where(s => wanted.Count == 0 || wanted.Contains(s.Id))];
        if (strokes.Count == 0)
        {
            return false;
        }

        var timeline = new List<(Stroke Stroke, double Start, double Duration)>();
        double time = 0;
        foreach (Stroke stroke in strokes)
        {
            timeline.Add((stroke, time, DurationOf(stroke)));
            time += DurationOf(stroke) + ReplayGap;
        }

        _replay = new ReplayState(timeline, [.. strokes.Select(s => s.Id)], document.Revision, time + 600);
        _replayTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => TickReplay());
        _replayTimer.Start();
        ReplayChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
        return true;
    }

    internal void StopReplay()
    {
        _replay = null;
        _replayTimer?.Stop();
        ReplayChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    internal void ToggleReplayPause()
    {
        if (_replay is not null)
        {
            _replay.Paused = !_replay.Paused;
            _replay.Last = DateTime.UtcNow;
            ReplayChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Passa para a próxima velocidade: 1×, 2×, 4× e de volta.</summary>
    internal void CycleReplaySpeed()
    {
        if (_replay is not null)
        {
            _replay.Speed = _replay.Speed >= 4 ? 1 : _replay.Speed * 2;
            ReplayChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Avança a revisão (o relógio chama a cada quadro; os testes chamam direto).</summary>
    internal void AdvanceReplay(double milliseconds)
    {
        if (_replay is null)
        {
            return;
        }

        if (Document is not { } document || document.Revision != _replay.Revision)
        {
            StopReplay();
            return;
        }

        _replay.Elapsed += milliseconds * _replay.Speed;
        if (_replay.Elapsed >= _replay.Total)
        {
            StopReplay();
            return;
        }

        InvalidateVisual();
    }

    private void TickReplay()
    {
        if (_replay is null || _replay.Paused)
        {
            if (_replay is not null)
            {
                _replay.Last = DateTime.UtcNow;
            }

            return;
        }

        DateTime now = DateTime.UtcNow;
        double elapsed = Math.Min(100, (now - _replay.Last).TotalMilliseconds);
        _replay.Last = now;
        AdvanceReplay(elapsed);
    }

    /// <summary>Duração do traço: a gravada, entre 120 ms e 1,5 s; sem horários, pelo comprimento.</summary>
    private static double DurationOf(Stroke stroke)
    {
        double recorded = stroke.EndTimeMs - stroke.StartTimeMs;
        if (recorded > 0)
        {
            return Math.Clamp(recorded, 120, 1500);
        }

        double length = 0;
        for (int i = 1; i < stroke.Points.Length; i++)
        {
            length += Math.Sqrt(Math.Pow(stroke.Points[i].X - stroke.Points[i - 1].X, 2) + Math.Pow(stroke.Points[i].Y - stroke.Points[i - 1].Y, 2));
        }

        return Math.Clamp(length / 0.5, 120, 1500);
    }

    /// <summary>O traço está sendo revisto (não é desenhado do jeito normal).</summary>
    private bool HiddenByReplay(StrokeId id) => _replay?.Strokes.Contains(id) ?? false;

    private void DrawReplay(DrawingContext context)
    {
        if (_replay is null)
        {
            return;
        }

        foreach ((Stroke stroke, double start, double duration) in _replay.Timeline)
        {
            if (_replay.Elapsed < start)
            {
                break;
            }

            IBrush brush = BrushFor(stroke.Style);
            double fraction = Math.Clamp((_replay.Elapsed - start) / duration, 0, 1);
            if (fraction >= 1)
            {
                DrawCachedStroke(context, stroke, brush);
                continue;
            }

            int count = Math.Max(1, (int)Math.Ceiling(stroke.Points.Length * fraction));
            List<InkPoint> partial = [.. stroke.Points.Take(count)];
            context.DrawGeometry(brush, null, stroke.Kind == StrokeKind.Highlighter
                ? InkGeometry.Build(partial, InkGeometry.HighlighterOptions(stroke.Style.Width, finished: false))
                : InkGeometry.Build(partial, stroke.Style.Width, finished: false, InkLook, Stabilizer, InkCurve));
        }
    }

    private sealed class ReplayState(List<(Stroke Stroke, double Start, double Duration)> timeline, HashSet<StrokeId> strokes, long revision, double total)
    {
        public List<(Stroke Stroke, double Start, double Duration)> Timeline { get; } = timeline;

        public HashSet<StrokeId> Strokes { get; } = strokes;

        public long Revision { get; } = revision;

        public double Total { get; } = total;

        public double Elapsed { get; set; }

        public double Speed { get; set; } = 1;

        public bool Paused { get; set; }

        public DateTime Last { get; set; } = DateTime.UtcNow;
    }
}
