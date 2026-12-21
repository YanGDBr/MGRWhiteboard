using System.Diagnostics;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App;

/// <summary>Demonstra a conversão nas boas-vindas e nas preferências sem escrever no documento.</summary>
public sealed class GuidePreview : Control
{
    private const string Sample = "x^2 + 2x = 3";
    private readonly FormulaPainter _rough = new(TranscriptionLook.Default with { Pen = HandwritingPen.Quick });
    private FormulaPainter _clean = new(TranscriptionLook.Default);
    private readonly MathLayout _before;
    private MathLayout _after;
    private double _progress = 1;
    private bool _writing = true;
    private int _generation;

    public GuidePreview()
    {
        FlowDirection = FlowDirection.LeftToRight;
        _before = _rough.Layout(Sample, 42);
        _after = _clean.Layout(Sample, 28);
        AttachedToVisualTree += (_, _) =>
        {
            if (Welcome)
            {
                _after = _clean.Layout(Sample, 42);
                Animate(2400);
            }
        };
    }

    internal bool Welcome { get; init; }

    internal void SetLook(TranscriptionLook look)
    {
        if (_clean.Look != look)
        {
            _clean = new FormulaPainter(look);
            _after = _clean.Layout(Sample, 28);
            InvalidateVisual();
        }
    }

    internal void Play(AppSettings settings)
    {
        _writing = settings.Animation == ConversionAnimation.Writing;
        Animate(settings.Animation == ConversionAnimation.None ? 0 :
            BoardCanvas.ConversionDuration(_writing, settings.AnimationSpeed, 10));
    }

    private void Animate(double duration)
    {
        int generation = ++_generation;
        _progress = 1;
        InvalidateVisual();
        if (duration == 0 || !BoardCanvas.MotionAllowed || TopLevel.GetTopLevel(this) is not { } host)
        {
            return;
        }

        long start = Stopwatch.GetTimestamp();
        _progress = 0;
        host.RequestAnimationFrame(Tick);
        void Tick(TimeSpan time)
        {
            if (generation != _generation || TopLevel.GetTopLevel(this) != host)
            {
                return;
            }

            _progress = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration);
            InvalidateVisual();
            if (_progress < 1)
            {
                host.RequestAnimationFrame(Tick);
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        IBrush ink = ActualThemeVariant == ThemeVariant.Dark ? Brushes.WhiteSmoke : Brushes.MidnightBlue;
        Point Center(MathLayout layout) => new((Bounds.Width - layout.Width) / 2,
            (Bounds.Height + layout.Ascent - layout.Descent) / 2);
        if (Welcome && _progress < 0.65)
        {
            using var fade = context.PushOpacity(Math.Clamp((0.65 - _progress) * 5, 0, 1));
            _rough.Draw(context, _before, Center(_before), 3, _ => ink, Math.Min(1, _progress * 2.6), true);
        }

        double reveal = Welcome ? (_progress - 0.5) * 2 : _progress;
        if (reveal > 0)
        {
            _clean.Draw(context, _after, Center(_after), 11, _ => ink, reveal, _writing);
        }
    }
}
