using Avalonia;

namespace MGR.App.Board;

/// <summary>Conversão entre coordenadas da tela e da lousa infinita (deslocamento e zoom).</summary>
public sealed class Viewport
{
    public const double MinScale = 0.1;
    public const double MaxScale = 8;

    /// <summary>Posição da lousa que aparece no canto superior esquerdo da tela.</summary>
    public Point Origin { get; private set; }

    public double Scale { get; private set; } = 1;

    public Matrix Transform => Matrix.CreateTranslation(-Origin.X, -Origin.Y) * Matrix.CreateScale(Scale, Scale);

    public Point ToBoard(Point screen) => new((screen.X / Scale) + Origin.X, (screen.Y / Scale) + Origin.Y);

    public Point ToScreen(Point board) => new((board.X - Origin.X) * Scale, (board.Y - Origin.Y) * Scale);

    public void PanByScreen(Vector delta) => Origin -= delta / Scale;

    /// <summary>Aplica zoom mantendo fixo o ponto da lousa sob o cursor.</summary>
    public void ZoomAt(Point screen, double factor)
    {
        Point anchor = ToBoard(screen);
        Scale = Math.Clamp(Scale * factor, MinScale, MaxScale);
        Origin = new Point(anchor.X - (screen.X / Scale), anchor.Y - (screen.Y / Scale));
    }
}
