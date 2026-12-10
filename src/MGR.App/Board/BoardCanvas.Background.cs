using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;

using SkiaSharp;

namespace MGR.App.Board;

/// <summary>Papel da lousa: o desenho de fundo, que não faz parte do documento.</summary>
public enum BoardBackground
{
    /// <summary>Sem nada.</summary>
    Plain,

    /// <summary>Pontos (como no AFFiNE), o padrão.</summary>
    Dots,

    /// <summary>Quadriculado.</summary>
    Grid,

    /// <summary>Pautado, como um caderno.</summary>
    Lined,

    /// <summary>Milimetrado: linhas finas e, a cada cinco, uma mais forte.</summary>
    Graph,
}

/// <summary>Fundo da lousa: pontos, quadriculado, pautado ou milimetrado.</summary>
public sealed partial class BoardCanvas
{
    // Espaçamentos do fundo no tamanho médio; o tamanho escolhido nas Preferências multiplica todos.
    private double DotSpacing => 24 * PatternScale;

    private double GridSpacing => 24 * PatternScale;

    private double LineSpacing => 32 * PatternScale;

    private double GraphMinor => 8 * PatternScale;
    private const int MaxLinesPerAxis = 400;

    private BoardBackground _backgroundPattern = BoardBackground.Dots;

    // O fundo é uma geometria em coordenadas da lousa cobrindo a área visível com folga. Arrastar a lousa só
    // move a geometria; ela é refeita ao sair da folga, ao mudar o zoom ou ao trocar o fundo.
    private PatternCache? _pattern;

    /// <summary>Desenho de fundo da lousa (só aparência; não vai para o arquivo).</summary>
    public BoardBackground BackgroundPattern
    {
        get => _backgroundPattern;
        set
        {
            if (_backgroundPattern != value)
            {
                _backgroundPattern = value;
                _pattern = null;
                InvalidateVisual();
            }
        }
    }

    private void DrawBackgroundPattern(DrawingContext context)
    {
        if (_backgroundPattern == BoardBackground.Plain)
        {
            return;
        }

        if (_backgroundPattern == BoardBackground.Dots)
        {
            DrawDots(context);
            return;
        }

        Point topLeft = _viewport.ToBoard(new Point(0, 0));
        Point bottomRight = _viewport.ToBoard(new Point(Bounds.Width, Bounds.Height));
        var visible = new Rect(topLeft, bottomRight);
        if (_pattern is not { } pattern || pattern.Scale != _viewport.Scale || pattern.Kind != _backgroundPattern || !pattern.Area.Contains(visible))
        {
            pattern = BuildPattern(visible.Inflate(new Thickness(visible.Width / 2, visible.Height / 2)));
            _pattern = pattern;
        }

        Color dot = ThemeColor("Board.DotColor", IsDark ? Color.FromRgb(0x2E, 0x2E, 0x31) : Color.FromRgb(0xD9, 0xD9, 0xDE));
        using (context.PushTransform(_viewport.Transform))
        {
            double thickness = 1 / _viewport.Scale;
            if (pattern.Minor is { } minor)
            {
                Color color = ThemeColor("Board.LineColor", IsDark ? Color.FromRgb(0x24, 0x24, 0x27) : Color.FromRgb(0xE7, 0xE7, 0xEB));
                context.DrawGeometry(null, new Pen(new SolidColorBrush(color), thickness), minor);
            }

            if (pattern.Major is { } major)
            {
                context.DrawGeometry(null, new Pen(new SolidColorBrush(dot), thickness), major);
            }
        }
    }

    private PatternCache BuildPattern(Rect area)
    {
        double scale = _viewport.Scale;
        switch (_backgroundPattern)
        {
            case BoardBackground.Grid:
                double grid = Comfortable(GridSpacing, 14);
                return new(area, scale, _backgroundPattern, Lines(area, grid, vertical: true, horizontal: true), null);
            case BoardBackground.Lined:
                return new(area, scale, _backgroundPattern, null, Lines(area, Comfortable(LineSpacing, 16), vertical: false, horizontal: true));
            default:
                // Milimetrado: as linhas finas somem quando ficariam coladas; as fortes continuam.
                double major = Comfortable(GraphMinor * 5, 20);
                StreamGeometry? minor = GraphMinor * scale >= 6 ? Lines(area, GraphMinor, vertical: true, horizontal: true) : null;
                return new(area, scale, _backgroundPattern, minor, Lines(area, major, vertical: true, horizontal: true));
        }

        // Com zoom pequeno o desenho ficaria colado: o espaçamento dobra até ficar confortável na tela.
        double Comfortable(double spacing, double minimumOnScreen)
        {
            while (spacing * scale < minimumOnScreen)
            {
                spacing *= 2;
            }

            return spacing;
        }
    }

    /// <summary>
    /// Pontos do fundo, desenhados de uma vez pelo Skia na posição da tela. Antes eram uma geometria com
    /// milhares de círculos refeita a cada passo de zoom, o que travava o zoom (40 ms a mais por quadro).
    /// Agora só os pontos visíveis são calculados a cada quadro, sem montar geometria nenhuma.
    /// </summary>
    private void DrawDots(DrawingContext context)
    {
        double scale = _viewport.Scale;
        double spacing = DotSpacing;
        while (spacing * scale < 14)
        {
            spacing *= 2;
        }

        Point topLeft = _viewport.ToBoard(new Point(0, 0));
        double startX = Math.Floor(topLeft.X / spacing) * spacing;
        double startY = Math.Floor(topLeft.Y / spacing) * spacing;
        Point first = _viewport.ToScreen(new Point(startX, startY));
        Color dot = ThemeColor("Board.DotColor", IsDark ? Color.FromRgb(0x2E, 0x2E, 0x31) : Color.FromRgb(0xD9, 0xD9, 0xDE));
        context.Custom(new DotGridOperation(new Rect(Bounds.Size), first, spacing * scale, new SKColor(dot.R, dot.G, dot.B, dot.A)));
    }

    /// <summary>
    /// Desenha a grade de pontos direto no Skia: um ponto num ladrilho do tamanho do espaçamento, repetido
    /// pela tela inteira por um sombreador. O custo é o de pintar um retângulo, qualquer que seja o zoom.
    /// </summary>
    private sealed class DotGridOperation(Rect bounds, Point first, double step, SKColor color) : ICustomDrawOperation
    {
        private const float Radius = 1.1f;

        public Rect Bounds => bounds;

        // O último ladrilho desenhado: parado (ou arrastando a lousa) o espaçamento não muda e o Skia reaproveita o ladrilho.
        private static (double Step, SKColor Color, SKPicture Picture)? s_tile;

        public bool HitTest(Point p) => false;

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        private static SKPicture Tile(double step, SKColor color)
        {
            if (s_tile is { } cached && cached.Step == step && cached.Color == color)
            {
                return cached.Picture;
            }

            using var recorder = new SKPictureRecorder();
            SKCanvas canvas = recorder.BeginRecording(new SKRect(0, 0, (float)step, (float)step));
            using (var dotPaint = new SKPaint { Color = color, IsAntialias = true })
            {
                canvas.DrawCircle((float)(step / 2), (float)(step / 2), Radius, dotPaint);
            }

            SKPicture picture = recorder.EndRecording();
            s_tile?.Picture.Dispose();
            s_tile = (step, color, picture);
            return picture;
        }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
            {
                return;
            }

            using ISkiaSharpApiLease lease = feature.Lease();
            var tile = new SKRect(0, 0, (float)step, (float)step);
            SKPicture picture = Tile(step, color);
            // O centro do ladrilho cai sobre o primeiro ponto da grade.
            var placement = SKMatrix.CreateTranslation((float)(first.X - (step / 2)), (float)(first.Y - (step / 2)));
            using SKShader shader = SKShader.CreatePicture(picture, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, SKFilterMode.Nearest, placement, tile);
            using var paint = new SKPaint { Shader = shader };
            lease.SkCanvas.DrawRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height), paint);
        }
    }

    private static StreamGeometry Lines(Rect area, double spacing, bool vertical, bool horizontal)
    {
        var geometry = new StreamGeometry();
        using StreamGeometryContext g = geometry.Open();
        if (vertical)
        {
            double start = Math.Floor(area.Left / spacing) * spacing;
            int count = (int)Math.Min(MaxLinesPerAxis, Math.Ceiling((area.Right - start) / spacing) + 1);
            for (int i = 0; i < count; i++)
            {
                double x = start + (i * spacing);
                g.BeginFigure(new Point(x, area.Top), false);
                g.LineTo(new Point(x, area.Bottom));
                g.EndFigure(false);
            }
        }

        if (horizontal)
        {
            double start = Math.Floor(area.Top / spacing) * spacing;
            int count = (int)Math.Min(MaxLinesPerAxis, Math.Ceiling((area.Bottom - start) / spacing) + 1);
            for (int i = 0; i < count; i++)
            {
                double y = start + (i * spacing);
                g.BeginFigure(new Point(area.Left, y), false);
                g.LineTo(new Point(area.Right, y));
                g.EndFigure(false);
            }
        }

        return geometry;
    }

    private sealed record PatternCache(Rect Area, double Scale, BoardBackground Kind, StreamGeometry? Minor, StreamGeometry? Major);
}
