using Avalonia;
using Avalonia.Media;

using MGR.Core.Commands;
using MGR.Core.Geometry;

namespace MGR.App.Board;

/// <summary>
/// Girar a seleção (laço): a alça redonda acima da seleção gira em volta do centro dela; com Shift, de 15
/// em 15 graus. Traços e formas giram; textos, imagens, sólidos e fórmulas convertidas andam em volta do
/// centro e continuam de pé.
/// </summary>
public sealed partial class BoardCanvas
{
    private bool _rotating;
    private Point _rotationCenter;
    private double _rotationStart;
    private double _rotationAngle;

    /// <summary>Distância da alça de girar até a seleção, em pixels da tela.</summary>
    private const double RotateHandleGap = 26;

    /// <summary>Alça de girar: um círculo acima do meio da seleção.</summary>
    private Bounds RotateHandle(Bounds selected)
    {
        double radius = 6 / _viewport.Scale;
        Bounds b = selected.Inflate(6 / _viewport.Scale);
        double x = b.CenterX, y = b.Top - (RotateHandleGap / _viewport.Scale);
        return new Bounds(x - radius, y - radius, x + radius, y + radius);
    }

    private void BeginRotation(Bounds selected, Point board)
    {
        _rotating = true;
        _rotationCenter = new Point(selected.CenterX, selected.CenterY);
        _rotationStart = Math.Atan2(board.Y - _rotationCenter.Y, board.X - _rotationCenter.X);
        _rotationAngle = 0;
    }

    private void UpdateRotation(Point board, bool snap)
    {
        double angle = Math.Atan2(board.Y - _rotationCenter.Y, board.X - _rotationCenter.X) - _rotationStart;
        angle = Math.IEEERemainder(angle, 2 * Math.PI);
        double step = Math.PI / 12;
        _rotationAngle = snap ? Math.Round(angle / step) * step : angle;
        InvalidateVisual();
    }

    private void FinishRotation()
    {
        _rotating = false;
        double angle = _rotationAngle;
        _rotationAngle = 0;
        if (_history is not null && Math.Abs(angle) > 1e-6)
        {
            _history.Execute(DocumentCommands.RotateSelection(
                _history.Document, _selection, _selectedItems, _rotationCenter.X, _rotationCenter.Y, angle));
        }

        InvalidateVisual();
    }

    /// <summary>Gira a seleção de um ângulo fixo, em graus (positivo: horário), em volta do centro dela.</summary>
    internal void RotateSelection(double degrees)
    {
        Bounds selected = SelectionBounds();
        if (_history is null || selected.IsEmpty)
        {
            return;
        }

        _history.Execute(DocumentCommands.RotateSelection(
            _history.Document, _selection, _selectedItems, selected.CenterX, selected.CenterY, degrees * Math.PI / 180));
        InvalidateVisual();
    }

    /// <summary>Prévia do giro enquanto a alça é arrastada.</summary>
    private Matrix RotationPreview =>
        Matrix.CreateTranslation(-_rotationCenter.X, -_rotationCenter.Y) *
        Matrix.CreateRotation(_rotationAngle) *
        Matrix.CreateTranslation(_rotationCenter.X, _rotationCenter.Y);

    private void DrawRotateHandle(DrawingContext context, Bounds selected)
    {
        Bounds handle = RotateHandle(selected);
        Bounds box = selected.Inflate(6 / _viewport.Scale);
        var line = new Pen(AccentBrush, 1.2 / _viewport.Scale);
        context.DrawLine(line, new Point(box.CenterX, box.Top), new Point(handle.CenterX, handle.Bottom));
        context.DrawEllipse(Brush(IsDark ? Color.FromRgb(0x1E, 0x22, 0x2A) : Colors.White), line, new Point(handle.CenterX, handle.CenterY), handle.Width / 2, handle.Height / 2);
    }
}
