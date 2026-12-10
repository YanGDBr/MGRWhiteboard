using Avalonia;
using Avalonia.Media;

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
    private const double DotSpacing = 24;
    private const double GridSpacing = 24;
    private const double LineSpacing = 32;
    private const double GraphMinor = 8;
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
            if (pattern.Dots is { } dots)
            {
                context.DrawGeometry(new SolidColorBrush(dot), null, dots);
            }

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
            case BoardBackground.Dots:
                return new(area, scale, _backgroundPattern, Dots(area, Comfortable(DotSpacing, 14)), null, null);
            case BoardBackground.Grid:
                double grid = Comfortable(GridSpacing, 14);
                return new(area, scale, _backgroundPattern, null, Lines(area, grid, vertical: true, horizontal: true), null);
            case BoardBackground.Lined:
                return new(area, scale, _backgroundPattern, null, null, Lines(area, Comfortable(LineSpacing, 16), vertical: false, horizontal: true));
            default:
                // Milimetrado: as linhas finas somem quando ficariam coladas; as fortes continuam.
                double major = Comfortable(GraphMinor * 5, 20);
                StreamGeometry? minor = GraphMinor * scale >= 6 ? Lines(area, GraphMinor, vertical: true, horizontal: true) : null;
                return new(area, scale, _backgroundPattern, null, minor, Lines(area, major, vertical: true, horizontal: true));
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

    private StreamGeometry Dots(Rect area, double spacing)
    {
        double startX = Math.Floor(area.Left / spacing) * spacing;
        double startY = Math.Floor(area.Top / spacing) * spacing;
        // Contagem limitada: em coordenadas enormes, "x + espaçamento" poderia arredondar para "x".
        int columns = (int)Math.Min(MaxLinesPerAxis, Math.Ceiling((area.Right - startX) / spacing) + 1);
        int rows = (int)Math.Min(MaxLinesPerAxis, Math.Ceiling((area.Bottom - startY) / spacing) + 1);
        double radius = 1.1 / _viewport.Scale;
        var geometry = new StreamGeometry();
        using StreamGeometryContext g = geometry.Open();
        for (int i = 0; i < columns; i++)
        {
            for (int j = 0; j < rows; j++)
            {
                var center = new Point(startX + (i * spacing), startY + (j * spacing));
                g.BeginFigure(new Point(center.X - radius, center.Y), true);
                g.ArcTo(new Point(center.X + radius, center.Y), new Size(radius, radius), 0, false, SweepDirection.Clockwise);
                g.ArcTo(new Point(center.X - radius, center.Y), new Size(radius, radius), 0, false, SweepDirection.Clockwise);
                g.EndFigure(true);
            }
        }

        return geometry;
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

    private sealed record PatternCache(Rect Area, double Scale, BoardBackground Kind, StreamGeometry? Dots, StreamGeometry? Minor, StreamGeometry? Major);
}
