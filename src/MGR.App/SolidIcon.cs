using Avalonia.Controls;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Miniatura de um sólido para os botões da ferramenta Sólidos 3D, desenhada como na lousa.</summary>
public sealed class SolidIcon : Control
{
    public SolidKind Kind { get; init; }

    public override void Render(DrawingContext context)
    {
        IBrush brush = this.TryFindResource("Text.Primary", ActualThemeVariant, out object? value) && value is IBrush themed ? themed : Brushes.Gray;
        var area = new MGR.Core.Geometry.Bounds(2, 2, Math.Max(3, Bounds.Width - 2), Math.Max(3, Bounds.Height - 2));
        BoardCanvas.DrawSolid(context, Kind, area, 1.3, brush);
    }
}
