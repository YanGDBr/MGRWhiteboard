using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

using MGR.App.Board;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App;

/// <summary>
/// Prévia das Preferências: fórmulas de exemplo desenhadas pelo mesmo pintor da lousa, no estilo de
/// transcrição escolhido. As fórmulas vão lado a lado e quebram para a linha de baixo quando não cabem.
/// </summary>
public sealed class FormulaPreview : Control
{
    private const double Gap = 34;
    private const double LineGap = 14;

    // Álgebra, física e química, como no roteiro de teste.
    private static readonly string[] Samples = ["x^2 + 2x = 3", "v = Δs/Δt", "N_2 + 3H_2 <=> 2NH_3"];

    private FormulaPainter _painter = new(TranscriptionLook.Default);
    private string[] _formulas = Samples;
    private double _formulaSize = 30;

    /// <summary>Fórmulas mostradas (as três de exemplo, se não for definido). Valem a partir do próximo <see cref="Show"/>.</summary>
    public string[] Formulas
    {
        get => _formulas;
        set => _formulas = value is { Length: > 0 } ? value : Samples;
    }

    /// <summary>Tamanho da letra das fórmulas. Vale a partir do próximo <see cref="Show"/>.</summary>
    public double FormulaSize
    {
        get => _formulaSize;
        set => _formulaSize = value > 0 ? value : 30;
    }
    private IReadOnlyList<MathLayout> _layouts = [];

    public FormulaPreview() => Show(TranscriptionLook.Default);

    /// <summary>Estilo mostrado agora (para os testes).</summary>
    internal TranscriptionStyle Style => _painter.Style;

    /// <summary>Aparência mostrada agora (para os testes).</summary>
    internal TranscriptionLook Look => _painter.Look;

    public void Show(TranscriptionLook look)
    {
        _painter = new FormulaPainter(look);
        _layouts = [.. _formulas.Select(sample => _painter.Layout(sample, _formulaSize))];
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 480;
        return new Size(width, Arrange(width).Height);
    }

    public override void Render(DrawingContext context)
    {
        IBrush ink = new SolidColorBrush(ActualThemeVariant == ThemeVariant.Dark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30));
        (List<(MathLayout Layout, Point Origin)> placed, _) = Arrange(Bounds.Width);
        for (int i = 0; i < placed.Count; i++)
        {
            _painter.Draw(context, placed[i].Layout, placed[i].Origin, 17 + i, _ => ink);
        }
    }

    /// <summary>Posição de cada fórmula (origem na linha de base) e a altura total.</summary>
    private (List<(MathLayout Layout, Point Origin)> Placed, double Height) Arrange(double width)
    {
        var placed = new List<(MathLayout, Point)>();
        var line = new List<MathLayout>();
        double top = 0;

        void Flush()
        {
            if (line.Count == 0)
            {
                return;
            }

            double ascent = line.Max(l => l.Ascent);
            double x = 0;
            foreach (MathLayout layout in line)
            {
                placed.Add((layout, new Point(x, top + ascent)));
                x += layout.Width + Gap;
            }

            top += ascent + line.Max(l => l.Descent) + LineGap;
            line.Clear();
        }

        double used = 0;
        foreach (MathLayout layout in _layouts)
        {
            if (line.Count > 0 && used + Gap + layout.Width > width)
            {
                Flush();
                used = 0;
            }

            used += (line.Count > 0 ? Gap : 0) + layout.Width;
            line.Add(layout);
        }

        Flush();
        return (placed, Math.Max(0, top - LineGap));
    }
}
