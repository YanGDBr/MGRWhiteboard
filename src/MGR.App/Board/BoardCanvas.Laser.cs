using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace MGR.App.Board;

/// <summary>
/// Ponteiro laser: enquanto o botão está apertado, o mouse deixa um rastro vermelho que some em menos de
/// um segundo. É só da tela: nada entra no documento nem no desfazer.
/// </summary>
public sealed partial class BoardCanvas
{
    /// <summary>Quanto tempo cada ponto do rastro dura, em milissegundos.</summary>
    private const double LaserLifeMs = 900;

    private readonly List<(Point Screen, DateTime At)> _laser = [];
    private DispatcherTimer? _laserTimer;
    private bool _lasering;

    /// <summary>Pontos do rastro ainda visíveis (para os testes).</summary>
    internal int LaserPointCount => _laser.Count;

    private void BeginLaser(Point screen)
    {
        _lasering = true;
        AddLaserPoint(screen);
    }

    private void AddLaserPoint(Point screen)
    {
        _laser.Add((screen, DateTime.UtcNow));
        if (_laserTimer is null)
        {
            _laserTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => FadeLaser());
            _laserTimer.Start();
        }

        InvalidateVisual();
    }

    private void FadeLaser()
    {
        DateTime now = DateTime.UtcNow;
        _laser.RemoveAll(p => (now - p.At).TotalMilliseconds > LaserLifeMs);
        if (_laser.Count == 0 && !_lasering)
        {
            _laserTimer?.Stop();
            _laserTimer = null;
        }

        InvalidateVisual();
    }

    /// <summary>Rastro em coordenadas da tela: mais fino e transparente quanto mais antigo.</summary>
    private void DrawLaser(DrawingContext context)
    {
        if (_laser.Count == 0)
        {
            return;
        }

        DateTime now = DateTime.UtcNow;
        for (int i = 1; i < _laser.Count; i++)
        {
            double life = 1 - Math.Clamp((now - _laser[i].At).TotalMilliseconds / LaserLifeMs, 0, 1);
            if (life <= 0)
            {
                continue;
            }

            var glow = new Pen(Brush(Color.FromArgb((byte)(70 * life), 0xFF, 0x3B, 0x30)), 10 * life, lineCap: PenLineCap.Round);
            var core = new Pen(Brush(Color.FromArgb((byte)(255 * life), 0xFF, 0x2D, 0x20)), 3.5 * life, lineCap: PenLineCap.Round);
            context.DrawLine(glow, _laser[i - 1].Screen, _laser[i].Screen);
            context.DrawLine(core, _laser[i - 1].Screen, _laser[i].Screen);
        }

        (Point tip, DateTime at) = _laser[^1];
        if (_lasering && (now - at).TotalMilliseconds < LaserLifeMs)
        {
            context.DrawEllipse(Brush(Color.FromArgb(0x60, 0xFF, 0x3B, 0x30)), null, tip, 9, 9);
            context.DrawEllipse(Brush(Color.FromRgb(0xFF, 0x2D, 0x20)), null, tip, 4, 4);
        }
    }

    private void EndLaser() => _lasering = false;
}
