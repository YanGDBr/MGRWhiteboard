using Avalonia;
using Avalonia.Media;

using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>
/// Ferramenta Sólidos 3D: arrastar desenha o sólido escolhido na área do arraste (cubo e esfera ficam com
/// as proporções certas); um clique sem arrastar põe um sólido de tamanho padrão. Arestas escondidas saem
/// tracejadas, como nos livros.
/// </summary>
public sealed partial class BoardCanvas
{
    private const double DefaultSolidSize = 120;

    private bool _placingSolid;
    private Point _solidStart;
    private Point _solidEnd;

    /// <summary>Sólido que a ferramenta desenha.</summary>
    public SolidKind SolidKind { get; set; } = SolidKind.Cube;

    private void BeginSolid(Point board)
    {
        _placingSolid = true;
        _solidStart = board;
        _solidEnd = board;
        InvalidateVisual();
    }

    private void FinishSolid(CommandHistory history)
    {
        _placingSolid = false;
        Bounds area = SolidArea();
        history.Execute(DocumentCommands.AddItem(new SolidItem(ItemId.New(), SolidKind, area, PenStyle, fill: ShapeFill)));
    }

    /// <summary>Área do sólido sendo desenhado: o retângulo do arraste, ou um tamanho padrão num clique.</summary>
    private Bounds SolidArea()
    {
        double dx = _solidEnd.X - _solidStart.X, dy = _solidEnd.Y - _solidStart.Y;
        double minimum = 12 / _viewport.Scale;
        if (Math.Abs(dx) < minimum && Math.Abs(dy) < minimum)
        {
            double size = DefaultSolidSize / _viewport.Scale;
            return new Bounds(_solidStart.X - (size / 2), _solidStart.Y - (size / 2), _solidStart.X + (size / 2), _solidStart.Y + (size / 2));
        }

        // Cubo e esfera: quadrado, no sentido do arraste.
        if (SolidKind is SolidKind.Cube or SolidKind.Sphere)
        {
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            dx = Math.CopySign(side, dx);
            dy = Math.CopySign(side, dy);
        }

        return new Bounds(Math.Min(_solidStart.X, _solidStart.X + dx), Math.Min(_solidStart.Y, _solidStart.Y + dy),
            Math.Max(_solidStart.X, _solidStart.X + dx), Math.Max(_solidStart.Y, _solidStart.Y + dy));
    }

    private void DrawSolidPreview(DrawingContext context)
    {
        if (_placingSolid)
        {
            DrawSolid(context, SolidKind, SolidArea(), PenStyle.Width, AccentBrush, ShapeFill);
        }
    }

    /// <summary>
    /// Desenha um sólido: faces preenchidas (se houver preenchimento), sombreadas pela luz; linhas visíveis
    /// cheias; escondidas tracejadas e mais claras (somem com o preenchimento cheio, que esconde o fundo).
    /// </summary>
    internal static void DrawSolid(DrawingContext context, SolidKind kind, Bounds area, double width, IBrush brush, FillStyle fill = FillStyle.None)
    {
        if (fill != FillStyle.None)
        {
            foreach (SolidFace face in SolidGeometry.Faces(kind, area))
            {
                var region = new StreamGeometry();
                using (StreamGeometryContext g = region.Open())
                {
                    g.BeginFigure(new Point(face.Points[0].X, face.Points[0].Y), true);
                    foreach ((double x, double y) in face.Points.Skip(1))
                    {
                        g.LineTo(new Point(x, y));
                    }

                    g.EndFigure(true);
                }

                double strength = fill == FillStyle.Light ? LightFillOpacity : 1;
                using (context.PushOpacity(strength))
                {
                    context.DrawGeometry(brush, null, region);
                }

                // Sombreado: branco clareia o topo, preto escurece o lado.
                if (Math.Abs(face.Shade) > 0.01)
                {
                    using (context.PushOpacity(0.4 * Math.Abs(face.Shade) * strength))
                    {
                        context.DrawGeometry(face.Shade > 0 ? Brushes.White : Brushes.Black, null, region);
                    }
                }
            }
        }

        var visible = new Pen(brush, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var hidden = new Pen(brush, width * 0.8, dashStyle: new DashStyle([3, 3], 0), lineCap: PenLineCap.Round) { Brush = brush };
        foreach (SolidPath path in SolidGeometry.Outline(kind, area).Where(p => fill != FillStyle.Solid || !p.Hidden))
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                g.BeginFigure(new Point(path.Points[0].X, path.Points[0].Y), false);
                foreach ((double x, double y) in path.Points.Skip(1))
                {
                    g.LineTo(new Point(x, y));
                }

                g.EndFigure(path.Closed);
            }

            using (context.PushOpacity(path.Hidden ? 0.6 : 1))
            {
                context.DrawGeometry(null, path.Hidden ? hidden : visible, geometry);
            }
        }
    }
}
