using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using MGR.Core.Expressions;
using MGR.Rendering;

namespace MGR.App.Board;

/// <summary>Mostra uma fórmula na escrita da transcrição, centrada no controle (o modelo a copiar na calibração).</summary>
public sealed class FormulaView : Control
{
    private readonly FormulaPainter _painter = new(TranscriptionLook.Default);
    private MathLayout? _layout;
    private MathNode? _formula;

    public MathNode? Formula
    {
        get => _formula;
        set
        {
            _formula = value;
            _layout = value is null ? null : _painter.Engine.Layout(value, 34);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_layout is not { } layout)
        {
            return;
        }

        IBrush brush = this.TryFindResource("Text.Primary", ActualThemeVariant, out object? found) && found is IBrush theme ? theme : Brushes.Gray;
        var origin = new Point((Bounds.Width - layout.Width) / 2, ((Bounds.Height - (layout.Ascent + layout.Descent)) / 2) + layout.Ascent);
        _painter.Draw(context, layout, origin, 7, _ => brush);
    }
}
