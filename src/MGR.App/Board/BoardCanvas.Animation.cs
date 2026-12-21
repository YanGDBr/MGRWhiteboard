using System.Diagnostics;
using System.Runtime.InteropServices;

using Avalonia.Controls;

using MGR.App.Settings;
using MGR.Core.Expressions;

namespace MGR.App.Board;

public sealed partial class BoardCanvas
{
    private ConvertedExpression? _animating;
    private double _progress = 1;
    private bool _writing;

    internal ConversionAnimation Animation { get; set; }

    internal WheelSpeed AnimationSpeed { get; set; }

    // SPI_GETCLIENTAREAANIMATION consulta a opção de acessibilidade do Windows sem alterar o sistema.
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", ExactSpelling = true)]
    private static extern int ReadSystemParameter(uint action, uint parameter, out int enabled, uint flags);

    internal static bool MotionAllowed => !OperatingSystem.IsWindows()
        || ReadSystemParameter(0x1042, 0, out int enabled, 0) == 0 || enabled != 0;

    internal static double ConversionDuration(bool writing, WheelSpeed speed, int count)
    {
        double factor = speed switch { WheelSpeed.Slow => 1.5, WheelSpeed.Fast => 0.6, _ => 1 };
        return Math.Min(1200, factor * (writing ? 240 + (55 * count) : 260));
    }

    internal void StopConversion()
    {
        _animating = null;
        _progress = 1;
        InvalidateVisual();
    }

    private void BeginConversion(object? sender, ConvertedExpression expression)
    {
        StopConversion();
        if (Animation == ConversionAnimation.None || !MotionAllowed || TopLevel.GetTopLevel(this) is not { } host)
        {
            return;
        }

        _animating = expression;
        _writing = Animation == ConversionAnimation.Writing;
        double duration = ConversionDuration(_writing, AnimationSpeed, expression.Strokes.Count);
        long start = Stopwatch.GetTimestamp();
        _progress = 0;
        host.RequestAnimationFrame(Tick);

        void Tick(TimeSpan time)
        {
            if (!ReferenceEquals(_animating, expression))
            {
                return;
            }

            _progress = Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration;
            if (_progress >= 1 || Document?.ExpressionFor(expression.Strokes.First()) != expression)
            {
                StopConversion();
                return;
            }

            InvalidateVisual();
            host.RequestAnimationFrame(Tick);
        }
    }
}
